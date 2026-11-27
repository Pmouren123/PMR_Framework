using System;

namespace PMR_Command
{
    /// <summary>
    /// Minimal base implementation for reusable, pure C# commands.
    /// </summary>
    public abstract class BaseCommand : ICommand
    {
        public PMR_BaseSystem Owner { get; private set; }
        internal int RegistrationVersion { get; private set; }

        // Preserve this execution's scalar fields without reflecting over core types.
        // Referenced objects remain shared; Commands own any deeper state capture.
        internal BaseCommand CaptureUndoState() => (BaseCommand)MemberwiseClone();

        public abstract void Execute();
        public abstract void Undo();

        public void RegisterCommand(PMR_BaseSystem system)
        {
            if (system == null)
                return;

            system.RegisterCommand(this);
        }

        public void UnRegisterCommand()
        {
            Owner?.UnRegisterCommand(this);
        }

        internal void NotifyRegistered(PMR_BaseSystem system)
        {
            Owner = system;
            OnRegisterCommand(system);
        }

        internal void NotifyUnRegistered()
        {
            RegistrationVersion++;
            PMR_BaseSystem system = Owner;
            Owner = null;
            if (system != null)
                OnUnRegisterCommand(system);
        }

        protected virtual void OnRegisterCommand(PMR_BaseSystem system) { }
        protected virtual void OnUnRegisterCommand(PMR_BaseSystem system) { }
    }

    public abstract class BaseCommand<T> : BaseCommand, ICommand<T>
    {
        public abstract void Execute(T parameter);

        public sealed override void Execute()
        {
            throw new InvalidOperationException(
                $"Command '{GetType().Name}' requires a parameter. Use Execute(T parameter) instead.");
        }
    }

    /// <summary>
    /// PMR-prefixed alias for projects that follow the framework type naming convention.
    /// </summary>
    public abstract class PMR_BaseCommand : BaseCommand
    {
    }

    public abstract class PMR_BaseCommand<T> : BaseCommand<T>
    {
    }
}
