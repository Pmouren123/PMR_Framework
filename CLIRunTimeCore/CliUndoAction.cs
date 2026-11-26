using System;

namespace PMR
{
    /// <summary>One execution's reversal. A successful Undo or eviction releases the captured business state.</summary>
    public sealed class CliUndoAction : IDisposable
    {
        private Func<bool> undo;
        private bool executing;
        public CliUndoAction(Func<bool> undo) => this.undo = undo ?? throw new ArgumentNullException(nameof(undo));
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

    /// <summary>Transfers a receipt for the most recent execution into the caller's bounded history.</summary>
    public interface ICliUndoSource
    {
        CliUndoAction TakeUndo();
    }
}
