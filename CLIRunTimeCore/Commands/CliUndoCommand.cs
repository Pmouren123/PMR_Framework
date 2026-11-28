namespace PMR
{
    public sealed class CliUndoCommand : CliInputCommand
    {
        public override bool IsReadOnly => true;
        public override void Execute(CliContext context) => context.Session.Undo(context.Arguments);
    }
}
