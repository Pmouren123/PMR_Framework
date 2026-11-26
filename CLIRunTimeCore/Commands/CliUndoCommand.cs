namespace PMR
{
    public sealed class CliUndoCommand : CliInputCommand
    {
        public override bool CanUndo => false;
        public override void Execute(CliContext context) => context.Session.Undo(context.Arguments);
        public override void Undo() { } // Redo belongs to the original command.
    }
}

