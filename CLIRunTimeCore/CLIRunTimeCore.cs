using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PMR
{
    /// <summary>Framework-owned CLI service. Created and disposed by PMR_Framework.</summary>
    public sealed class CLIRunTimeCore : IDisposable
    {
        private readonly PMR_Framework framework;
        private readonly ICliCommandInvoker defaultInvoker = new CliCommandInvoker();
        private readonly HashSet<PMR_CliSession> sessions = new HashSet<PMR_CliSession>();
        private bool disposed;
        private PMR_CliSession runtimeInput;
        public bool IsDisposed => disposed;
        public Func<bool> RuntimeAuthority { get; set; } = () => Debug.isDebugBuild;
        public event Action<string> Output;
        public event Action<CliLogEntry> Logged;
        public event Action Changed;
        public Func<string[]> ClearExternalHistory { get; set; }
        public Action<string[]> RestoreExternalHistory { get; set; }
        public bool AuthorityEnabled => runtimeInput != null && runtimeInput.AuthorityEnabled;
        public int UndoCount => runtimeInput?.UndoCount ?? 0;
        public string NextUndo => runtimeInput?.NextUndo ?? string.Empty;
        public CliExecutionResult Undo() => disposed
            ? new CliExecutionResult { Code = "RUNTIME_UNAVAILABLE", Message = "CLI 核心已释放。", Completed = true }
            : RuntimeInput.Undo();
        public System.Threading.Tasks.Task Pending => runtimeInput?.Pending ?? System.Threading.Tasks.Task.CompletedTask;

        private PMR_CliSession RuntimeInput
        {
            get
            {
                if (runtimeInput != null) return runtimeInput;
                runtimeInput = CreateSession(isAuthority: () => RuntimeAuthority?.Invoke() ?? false);
                runtimeInput.ClearExternalHistory = () => ClearExternalHistory?.Invoke();
                runtimeInput.RestoreExternalHistory = snapshot => RestoreExternalHistory?.Invoke(snapshot);
                runtimeInput.Output += ForwardOutput;
                runtimeInput.Logged += ForwardLog;
                runtimeInput.Changed += ForwardChanged;
                return runtimeInput;
            }
        }

        /// <summary>Default local runtime input. UI components need no session knowledge.</summary>
        public CliExecutionResult Dispatch(string input) => disposed
            ? new CliExecutionResult { Code = "RUNTIME_UNAVAILABLE", Message = "CLI 核心已释放。", Completed = true }
            : RuntimeInput.Dispatch(input);

        public string[] Suggestions(string input) => disposed || string.IsNullOrEmpty(input) || !input.StartsWith("/")
            ? Array.Empty<string>() : RuntimeInput.Suggestions(input);

        public void ResetRuntimeInput() => runtimeInput?.Reset();
        private void ForwardOutput(string message) => Output?.Invoke(message);
        private void ForwardLog(CliLogEntry entry) => Logged?.Invoke(entry);
        private void ForwardChanged() => Changed?.Invoke();

        internal CLIRunTimeCore(PMR_Framework framework)
        {
            this.framework = framework ?? throw new ArgumentNullException(nameof(framework));
        }

        public PMR_CliSession CreateSession(Func<IEnumerable<PMR_BaseSystem>> systems = null, Func<bool> isAuthority = null,
            ICliCommandInvoker invoker = null)
        {
            if (disposed) throw new ObjectDisposedException(nameof(CLIRunTimeCore));
            var session = new PMR_CliSession(systems ?? CurrentSystems, isAuthority, IsHostAvailable, invoker ?? defaultInvoker);
            sessions.Add(session);
            session.Disposed += Release;
            return session;
        }

        private bool IsHostAvailable(PMR_BaseSystem host) => !disposed && framework != null &&
            framework.IsInitialized && framework.SystemMgr != null && host != null &&
            host.IsInitialized && framework.SystemMgr.IsRegistered(host);

        public IEnumerable<PMR_BaseSystem> CurrentSystems()
        {
            if (disposed || framework == null || framework.SystemMgr == null) yield break;
            string scene = SceneManager.GetActiveScene().name;
            foreach (var system in framework.SystemMgr.Systems.OfType<PMR_BaseSystem>())
            {
                if (system == null || !system.IsInitialized) continue;
                var registration = framework.SystemMgr.GetRegistration(system);
                if (registration.Scope == PMR_RegistrationScope.Scene && registration.SceneName != scene) continue;
                yield return system;
            }
        }

        private void Release(PMR_CliSession session)
        {
            session.Disposed -= Release;
            sessions.Remove(session);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (runtimeInput != null)
            {
                runtimeInput.Output -= ForwardOutput;
                runtimeInput.Logged -= ForwardLog;
                runtimeInput.Changed -= ForwardChanged;
            }
            Output = null;
            Logged = null;
            Changed = null;
            ClearExternalHistory = null;
            RestoreExternalHistory = null;
            foreach (var session in sessions.ToArray()) session.Dispose();
            sessions.Clear();
            runtimeInput = null;
        }
    }
}
