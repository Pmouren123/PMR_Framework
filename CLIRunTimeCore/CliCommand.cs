using System;
using PMR_Command;

namespace PMR
{
    /// <summary>Typed business command with automatic CLI result reporting. Undo remains a business decision.</summary>
    public abstract class CliCommand<TSystem, TParameter> : PMR_BaseCommand<TParameter>, ICliCommandStatus, ICliUndoSource
        where TSystem : PMR_BaseSystem
    {
        public bool LastSucceeded { get; private set; }
        private CliUndoAction undo;
        private int registrationVersion;
        private bool executing;

        public CliUndoAction TakeUndo() { var receipt = undo; undo = null; return receipt; }
        protected void RegisterUndo(Func<TSystem, bool> reverse)
        {
            undo?.Dispose();
            var host = CliCommandHost.Require<TSystem>(this);
            int version = registrationVersion;
            undo = new CliUndoAction(() => version == registrationVersion &&
                ReferenceEquals(CliCommandHost.Require<TSystem>(this), host) && reverse(host));
        }

        public sealed override void Execute(TParameter parameter) => ExecuteWith(system => OnExecute(system, parameter));

        // Custom argument adapters use the same guarded execution and result path.
        protected void ExecuteWith(Func<TSystem, bool> operation)
        {
            if (executing) throw new CliCommandBusyException();
            executing = true;
            LastSucceeded = false;
            undo?.Dispose(); undo = null;
            try { LastSucceeded = operation(CliCommandHost.Require<TSystem>(this)); }
            finally { if (!LastSucceeded) { undo?.Dispose(); undo = null; } executing = false; }
        }

        public sealed override void Undo()
        {
            LastSucceeded = false;
            LastSucceeded = OnUndo(CliCommandHost.Require<TSystem>(this));
        }

        protected abstract bool OnExecute(TSystem system, TParameter parameter);
        protected virtual bool OnUndo(TSystem system) => undo != null && undo.TryUndo();
        protected override void OnUnRegisterCommand(PMR_BaseSystem system)
        {
            registrationVersion++;
            undo?.Dispose(); undo = null;
            base.OnUnRegisterCommand(system);
        }
    }

    internal static class CliCommandHost
    {
        internal static TSystem Require<TSystem>(BaseCommand command) where TSystem : PMR_BaseSystem
        {
            var system = command.Owner as TSystem;
            var framework = PMR_Framework.Instance;
            if (system == null || !system.IsInitialized || !system.HasCommand(command) || framework == null ||
                !framework.IsInitialized || framework.SystemMgr == null || !framework.SystemMgr.IsRegistered(system))
                throw new CliHostUnavailableException("命令宿主未初始化、类型不匹配或已注销：" + typeof(TSystem).Name);
            return system;
        }
    }

    internal sealed class CliHostUnavailableException : InvalidOperationException
    {
        internal CliHostUnavailableException(string message) : base(message) { }
    }

    internal sealed class CliCommandBusyException : InvalidOperationException
    {
        internal CliCommandBusyException() : base("此命令仍在执行。请等待完成后重试。") { }
    }
}
