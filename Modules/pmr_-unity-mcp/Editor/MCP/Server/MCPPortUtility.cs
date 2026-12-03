// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Net;
using System.Net.Sockets;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal static class MCPPortUtility
    {
        public static bool IsLoopbackPortOccupied(int port)
        {
            if (port <= 0 || port > 65535)
                return false;

            TcpListener listener = null;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                return false;
            }
            catch (SocketException)
            {
                return true;
            }
            catch
            {
                return true;
            }
            finally
            {
                try { listener?.Stop(); }
                catch { }
            }
        }

        public static bool IsLoopbackAccepting(int port)
        {
            if (port <= 0 || port > 65535)
                return false;

            try
            {
                using (var client = new TcpClient())
                {
                    var result = client.BeginConnect(IPAddress.Loopback, port, null, null);
                    if (!result.AsyncWaitHandle.WaitOne(250))
                        return false;

                    client.EndConnect(result);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool LooksLikePortOccupied(string message)
        {
            if (string.IsNullOrEmpty(message))
                return false;

            return message.IndexOf("already in use", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   message.IndexOf("Only one usage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   message.IndexOf("Address already in use", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   message.IndexOf("已被占用", StringComparison.Ordinal) >= 0;
        }

        public static string BuildOccupiedWarning(int port)
        {
            return $"Port {port} is already in use. Another process is listening on http://127.0.0.1:{port}/. " +
                   "Stop that process or change the MCP server port in " + MCPEditorMenu.ServerBreadcrumb + ".";
        }

        public static string BuildOccupiedWarningZh(int port)
        {
            return $"端口 {port} 已被占用（http://127.0.0.1:{port}/）。请关闭占用该端口的进程，或在 MCP 服务器窗口更换端口。";
        }
    }
}
