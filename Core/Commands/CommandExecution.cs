using System;

namespace PMR_Command
{
    /// <summary>One completed invocation. Its receipt is transferred once to the originating history.</summary>
    public sealed class CommandExecution : IDisposable
    {
        public ICommand Command { get; }
        public bool HasBusinessResult { get; }
        public bool BusinessSucceeded { get; }
        public bool Succeeded => !HasBusinessResult || BusinessSucceeded;
        private bool transferred;
        private bool disposed;
        internal CommandUndoAction Undo { get; private set; }
        internal CommandExecution(ICommand command, bool hasBusinessResult, bool businessSucceeded, CommandUndoAction undo)
        {
            Command = command;
            HasBusinessResult = hasBusinessResult;
            BusinessSucceeded = businessSucceeded;
            Undo = undo;
        }
        internal CommandUndoAction TakeUndo()
        {
            if (disposed) throw new ObjectDisposedException(nameof(CommandExecution));
            if (transferred) throw new InvalidOperationException("An execution can only enter one history once.");
            transferred = true;
            var receipt = Undo; Undo = null; return receipt;
        }
        public void Dispose() { disposed = true; Undo?.Dispose(); Undo = null; }
    }

    public sealed class CommandBusyException : InvalidOperationException
    {
        public CommandBusyException() : base("此命令仍在执行或撤销，请等待完成后重试。") { }
    }

    public sealed class CommandHostUnavailableException : InvalidOperationException
    {
        public CommandHostUnavailableException(string message) : base(message) { }
    }
}
