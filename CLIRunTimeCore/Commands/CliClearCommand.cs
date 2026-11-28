using PMR_Command;

namespace PMR
{
    public sealed class CliClearCommand : CliInputCommand, ICommandStatus
    {
        public bool LastSucceeded { get; private set; }
        private PMR_CliSession session;
        public override void Execute(CliContext context)
        {
            LastSucceeded = false;
            if (!string.IsNullOrWhiteSpace(context.Arguments)) { context.Reply("用法：/clear", CliLogLevel.Warning); return; }
            session = context.Session;
            var snapshot = session.ClearHistory();
            var owner = session;
            RegisterUndo(() => { owner.RestoreHistory(snapshot); return true; });
            LastSucceeded = true;
        }
    }
}
