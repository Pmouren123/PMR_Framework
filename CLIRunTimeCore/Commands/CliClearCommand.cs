namespace PMR
{
    public sealed class CliClearCommand : CliInputCommand, ICliCommandStatus, ICliUndoSource
    {
        public bool LastSucceeded { get; private set; }
        private PMR_CliSession session;
        private CliUndoAction undo;
        public CliUndoAction TakeUndo() { var value = undo; undo = null; return value; }
        public override void Execute(CliContext context)
        {
            LastSucceeded = false;
            if (!string.IsNullOrWhiteSpace(context.Arguments)) { context.Reply("用法：/clear", CliLogLevel.Warning); return; }
            session = context.Session;
            var snapshot = session.ClearHistory();
            var owner = session;
            undo = new CliUndoAction(() => { owner.RestoreHistory(snapshot); return true; });
            LastSucceeded = true;
        }
        public override void Undo()
        {
            LastSucceeded = undo != null && undo.TryUndo();
        }
    }
}

