using System;
using PMR_Command;

namespace PMR
{
    /// <summary>Typed host and business-result convenience. Uses the same receipts as ordinary Commands.</summary>
    public abstract class CliCommand<TSystem, TParameter> : PMR_BaseCommand<TParameter>, ICommandStatus
        where TSystem : PMR_BaseSystem
    {
        public bool LastSucceeded { get; private set; }
        private bool executing;
        protected void RegisterUndo(Func<TSystem, bool> reverse)
        {
            if (reverse == null) throw new ArgumentNullException(nameof(reverse));
            var host = CliCommandHost.Require<TSystem>(this);
            base.RegisterUndo(() => reverse(host));
        }
        public sealed override void Execute(TParameter parameter) => ExecuteWith(system => OnExecute(system, parameter));
        protected void ExecuteWith(Func<TSystem, bool> operation)
        {
            if (executing) throw new CommandBusyException();
            executing = true;
            LastSucceeded = false;
            try { LastSucceeded = operation(CliCommandHost.Require<TSystem>(this)); }
            finally { executing = false; }
        }
        protected abstract bool OnExecute(TSystem system, TParameter parameter);
    }

    internal static class CliCommandHost
    {
        internal static TSystem Require<TSystem>(BaseCommand command) where TSystem : PMR_BaseSystem
        {
            var system = command.Owner as TSystem;
            var framework = PMR_Framework.Instance;
            if (system == null || !system.IsInitialized || !system.HasCommand(command) || framework == null ||
                !framework.IsInitialized || framework.SystemMgr == null || !framework.SystemMgr.IsRegistered(system))
                throw new CommandHostUnavailableException("命令宿主未初始化、类型不匹配或已注销：" + typeof(TSystem).Name);
            return system;
        }
    }
}
