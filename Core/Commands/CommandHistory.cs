using System;
using System.Collections.Generic;

namespace PMR_Command
{
    public enum CommandUndoResult { Succeeded, Empty, Unsupported, Rejected }

    /// <summary>A bounded originating-channel history of successful executions with Undo receipts.</summary>
    public sealed class CommandHistory<TContext> : IDisposable
    {
        public const int DefaultLimit = 5;
        public sealed class Entry
        {
            public ICommand Command { get; internal set; }
            public TContext Context { get; internal set; }
            internal CommandUndoAction Undo;
            public bool SupportsUndo => Undo != null;
        }
        private readonly List<Entry> entries = new List<Entry>();
        private readonly int limit;
        private bool undoing;
        public int Count => entries.Count;
        public Entry Latest => Count == 0 ? null : entries[Count - 1];
        public bool IsUndoing => undoing;
        public int Version { get; private set; }
        public CommandHistory(int limit = DefaultLimit)
        {
            if (limit < 1) throw new ArgumentOutOfRangeException(nameof(limit));
            this.limit = limit;
        }
        public void Record(CommandExecution execution, TContext context)
        {
            if (execution == null) throw new ArgumentNullException(nameof(execution));
            if (undoing) throw new CommandBusyException();
            var receipt = execution.TakeUndo();
            if (!execution.Succeeded || execution.Command.IsReadOnly || receipt == null) { receipt?.Dispose(); return; }
            entries.Add(new Entry { Command = execution.Command, Context = context, Undo = receipt });
            if (Count > limit) { entries[0].Undo?.Dispose(); entries.RemoveAt(0); }
        }
        public CommandUndoResult TryUndo()
        {
            if (undoing) throw new CommandBusyException();
            var entry = Latest;
            if (entry == null) return CommandUndoResult.Empty;
            if (entry.Undo == null) return CommandUndoResult.Unsupported;
            undoing = true;
            try
            {
                if (!entry.Undo.TryUndo()) return CommandUndoResult.Rejected;
                // Undo callbacks may clear a channel; never remove a replacement entry.
                if (ReferenceEquals(Latest, entry)) entries.RemoveAt(Count - 1);
                return CommandUndoResult.Succeeded;
            }
            finally { undoing = false; }
        }
        public void Clear()
        {
            Version++;
            foreach (var entry in entries) entry.Undo?.Dispose();
            entries.Clear();
        }
        public void Dispose() => Clear();
    }
}
