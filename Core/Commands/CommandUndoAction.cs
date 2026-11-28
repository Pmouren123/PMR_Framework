using System;

namespace PMR_Command
{
    /// <summary>A single execution's reversal. Rejected or throwing reversals remain retryable.</summary>
    public sealed class CommandUndoAction : IDisposable
    {
        private Func<bool> undo;
        private bool executing;
        public CommandUndoAction(Func<bool> undo) => this.undo = undo ?? throw new ArgumentNullException(nameof(undo));
        public bool TryUndo()
        {
            if (undo == null || executing) return false;
            executing = true;
            try
            {
                if (!undo()) return false;
                Dispose();
                return true;
            }
            finally { executing = false; }
        }
        public void Dispose() => undo = null;
    }
}
