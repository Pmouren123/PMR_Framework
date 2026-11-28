using System;

namespace PMR_Command
{
    /// <summary>Reusable executable operation. Execute through the System or CommandExecutor for history.</summary>
    public abstract class BaseCommand : ICommand
    {
        public PMR_BaseSystem Owner { get; private set; }
        public virtual bool IsReadOnly => false;
        internal int RegistrationVersion { get; private set; }
        private CommandUndoAction undo;
        private bool executing;
        private bool undoing;

        public abstract void Execute();

        /// <summary>Capture this execution's exact target and delta in locals. A second call replaces the first.</summary>
        protected void RegisterUndo(Func<bool> reverse)
        {
            if (!executing)
                throw new InvalidOperationException("Execute Commands through their System, CLI or CommandExecutor before registering Undo.");
            if (IsReadOnly)
                throw new InvalidOperationException("A read-only Command cannot register Undo.");
            if (reverse == null) throw new ArgumentNullException(nameof(reverse));
            var host = Owner;
            int version = RegistrationVersion;
            undo?.Dispose();
            undo = new CommandUndoAction(() =>
            {
                if (executing || undoing || version != RegistrationVersion ||
                    (!ReferenceEquals(host, null) && (host == null || !host.IsInitialized ||
                        !ReferenceEquals(Owner, host) || !host.HasCommand(this)))) return false;
                undoing = true;
                try { return reverse(); }
                finally { undoing = false; }
            });
        }

        internal void BeginExecution()
        {
            if (executing || undoing) throw new CommandBusyException();
            executing = true;
            undo?.Dispose();
            undo = null;
        }

        internal CommandUndoAction EndExecution(bool succeeded)
        {
            var receipt = undo;
            undo = null;
            executing = false;
            if (succeeded) return receipt;
            receipt?.Dispose();
            return null;
        }

        public void RegisterCommand(PMR_BaseSystem system)
        {
            if (system != null) system.RegisterCommand(this);
        }
        public void UnRegisterCommand() => Owner?.UnRegisterCommand(this);
        internal void NotifyRegistered(PMR_BaseSystem system)
        {
            Owner = system;
            OnRegisterCommand(system);
        }
        internal void NotifyUnRegistered()
        {
            RegistrationVersion++;
            undo?.Dispose(); undo = null;
            var system = Owner;
            Owner = null;
            if (system != null) OnUnRegisterCommand(system);
        }
        protected virtual void OnRegisterCommand(PMR_BaseSystem system) { }
        protected virtual void OnUnRegisterCommand(PMR_BaseSystem system) { }
    }

    public abstract class BaseCommand<T> : BaseCommand, ICommand<T>
    {
        public abstract void Execute(T parameter);
        public sealed override void Execute() => throw new InvalidOperationException(
            $"Command '{GetType().Name}' requires a parameter. Use Execute(T parameter) instead.");
    }

    public abstract class PMR_BaseCommand : BaseCommand { }
    public abstract class PMR_BaseCommand<T> : BaseCommand<T> { }
}
