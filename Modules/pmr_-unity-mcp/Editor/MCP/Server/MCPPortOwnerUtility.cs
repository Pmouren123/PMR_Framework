// Copyright (C) PMR. Licensed under MIT.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal sealed class MCPPortOwner
    {
        public int Port { get; }
        public int ProcessId { get; }
        public string ProcessName { get; }
        public long StartTimeUtcTicks { get; }
        public string BlockReason { get; }
        public bool IsCurrentProcess { get; }
        public bool CanTerminate => !IsCurrentProcess && string.IsNullOrEmpty(BlockReason) && StartTimeUtcTicks != 0;
        internal MCPPortOwner(int port, int pid, string name, long started, string reason, bool current)
        { Port = port; ProcessId = pid; ProcessName = name; StartTimeUtcTicks = started; BlockReason = reason; IsCurrentProcess = current; }
    }

    /// <summary>Explicit port repair only. Never selects or terminates a process without a confirmed identity snapshot.</summary>
    internal static class MCPPortOwnerUtility
    {
        private const uint Query = 0x1000, Terminate = 0x0001, Synchronize = 0x100000;
        public static Task<IReadOnlyList<MCPPortOwner>> DiagnoseAsync(int port, CancellationToken token) =>
            Task.Run<IReadOnlyList<MCPPortOwner>>(() => Diagnose(port, token), token);

        private static List<MCPPortOwner> Diagnose(int port, CancellationToken token)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                throw new PlatformNotSupportedException("端口进程诊断目前仅支持 Windows。请使用系统工具手动释放端口。");
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            var pids = new HashSet<int>();
            ReadListeners(port, 2, pids, token);
            ReadListeners(port, 23, pids, token);
            var result = new List<MCPPortOwner>();
            foreach (var pid in pids)
            {
                token.ThrowIfCancellationRequested();
                result.Add(Describe(port, pid));
            }
            result.Sort((a, b) => a.ProcessId.CompareTo(b.ProcessId));
            return result;
        }

        private static MCPPortOwner Describe(int port, int pid)
        {
            var current = pid == Process.GetCurrentProcess().Id;
            var name = "未知进程";
            var started = 0L;
            var reason = pid <= 4 ? "Windows 系统监听（可能为 HTTP.sys）；禁止终止系统进程。" : null;
            var handle = OpenProcess(Query, false, pid);
            if (handle != IntPtr.Zero)
            {
                try
                {
                    var path = new StringBuilder(32768);
                    var length = path.Capacity;
                    if (QueryFullProcessImageName(handle, 0, path, ref length)) name = Path.GetFileName(path.ToString());
                    else reason = "无法读取进程名称，禁止终止：" + new Win32Exception(Marshal.GetLastWin32Error()).Message;
                    started = ReadStartTime(handle);
                    if (!IsProcessCritical(handle, out var critical)) reason = "无法核实进程是否为系统关键进程，禁止终止。";
                    else if (critical) reason = "系统关键进程，禁止终止。";
                    if (IsProtectedName(name)) reason = "Windows 受保护进程，禁止终止。";
                }
                catch (Exception ex) { reason = "无法核实进程身份：" + ex.Message; }
                finally { CloseHandle(handle); }
            }
            else reason = "无法读取进程身份（可能权限不足）：" + new Win32Exception(Marshal.GetLastWin32Error()).Message;
            if (current) reason = "当前 Unity 进程；仅允许停止并重建本 MCP 的监听，不能终止 Unity。";
            return new MCPPortOwner(port, pid, name, started, reason, current);
        }

        public static Task ReleaseAsync(MCPPortOwner confirmedOwner, CancellationToken token) => Task.Run(async () =>
        {
            if (confirmedOwner == null || !confirmedOwner.CanTerminate)
                throw new InvalidOperationException(confirmedOwner?.BlockReason ?? "缺少已确认的进程身份。");
            token.ThrowIfCancellationRequested();
            var owners = Diagnose(confirmedOwner.Port, token);
            if (!owners.Exists(x => SameIdentity(x, confirmedOwner) && x.CanTerminate))
                throw new InvalidOperationException("端口占用者或进程身份已变化；请重新诊断并确认。");
            var handle = OpenProcess(Query | Terminate | Synchronize, false, confirmedOwner.ProcessId);
            if (handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "无法终止占用进程（可能权限不足）。");
            try
            {
                // The handle binds termination to this process instance, even if Windows reuses its PID.
                if (ReadStartTime(handle) != confirmedOwner.StartTimeUtcTicks ||
                    !IsProcessCritical(handle, out var critical) || critical || IsProtectedName(confirmedOwner.ProcessName))
                    throw new InvalidOperationException("进程身份已变化或为受保护进程；未执行终止。");
                var listeners = new HashSet<int>();
                ReadListeners(confirmedOwner.Port, 2, listeners, token);
                ReadListeners(confirmedOwner.Port, 23, listeners, token);
                if (!listeners.Contains(confirmedOwner.ProcessId))
                    throw new InvalidOperationException("该进程已不再占用此端口；未执行终止。");
                token.ThrowIfCancellationRequested();
                if (!TerminateProcess(handle, 1)) throw new Win32Exception(Marshal.GetLastWin32Error());
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (WaitForSingleObject(handle, 0) == 258)
                {
                    token.ThrowIfCancellationRequested();
                    if (DateTime.UtcNow >= deadline) throw new TimeoutException("已发送终止请求，但进程未在 5 秒内退出。请重新诊断端口。");
                    await Task.Delay(50, token).ConfigureAwait(false);
                }
            }
            finally { CloseHandle(handle); }
        }, token);

        internal static bool SameIdentity(MCPPortOwner a, MCPPortOwner b) =>
            a.Port == b.Port && a.ProcessId == b.ProcessId && a.StartTimeUtcTicks != 0 && a.StartTimeUtcTicks == b.StartTimeUtcTicks;
        private static bool IsProtectedName(string name)
        {
            switch (Path.GetFileNameWithoutExtension(name).ToLowerInvariant())
            {
                case "system": case "registry": case "smss": case "csrss": case "wininit":
                case "services": case "lsass": case "winlogon": case "svchost": return true;
                default: return false;
            }
        }
        private static long ReadStartTime(IntPtr handle)
        {
            if (!GetProcessTimes(handle, out var creation, out _, out _, out _)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return DateTime.FromFileTimeUtc(((long)creation.High << 32) | creation.Low).Ticks;
        }
        private static void ReadListeners(int port, int family, HashSet<int> pids, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var size = 0;
            var error = GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, 3, 0);
            if (error != 122 && error != 0) throw new Win32Exception((int)error);
            if (size == 0) return;
            // Tables may grow between size and data reads; retry a bounded number of times.
            for (var attempt = 0; attempt < 3; attempt++)
            {
                token.ThrowIfCancellationRequested();
                var buffer = Marshal.AllocHGlobal(size);
                try
                {
                    error = GetExtendedTcpTable(buffer, ref size, false, family, 3, 0);
                    if (error == 122) continue;
                    if (error != 0) throw new Win32Exception((int)error);
                    var count = Marshal.ReadInt32(buffer);
                    var rowSize = family == 2 ? 24 : 56;
                    for (var i = 0; i < count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        var row = IntPtr.Add(buffer, 4 + i * rowSize);
                        var portOffset = family == 2 ? 8 : 20;
                        var localPort = (Marshal.ReadByte(row, portOffset) << 8) | Marshal.ReadByte(row, portOffset + 1);
                        if (localPort != port) continue;
                        var bytes = new byte[family == 2 ? 4 : 16];
                        Marshal.Copy(IntPtr.Add(row, family == 2 ? 4 : 0), bytes, 0, bytes.Length);
                        var address = new IPAddress(bytes);
                        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
                            pids.Add(Marshal.ReadInt32(row, family == 2 ? 20 : 52));
                    }
                    return;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            throw new InvalidOperationException("监听表持续变化；请稍后重新诊断。");
        }
        [StructLayout(LayoutKind.Sequential)] private struct FileTime { public uint Low; public uint High; }
        [DllImport("iphlpapi.dll")] private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int tableClass, uint reserved);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(IntPtr handle, out FileTime created, out FileTime exited, out FileTime kernel, out FileTime user);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr handle, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool IsProcessCritical(IntPtr handle, out bool critical);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr handle, uint exitCode);
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    }
}
