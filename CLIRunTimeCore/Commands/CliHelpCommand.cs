namespace PMR
{
    public sealed class CliHelpCommand : CliInputCommand, ICliCommandStatus
    {
        public const string Hint = "[页码] 或 [Tag] [页码]";
        public bool LastSucceeded { get; private set; }
        public override bool CanUndo => false;
        public override void Execute(CliContext context)
        {
            LastSucceeded = false;
            string[] parts = (context.Arguments ?? string.Empty).Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
            string tag = null;
            int page = 1;
            if (parts.Length == 1)
            {
                if (!int.TryParse(parts[0], out page)) { tag = parts[0]; page = 1; }
            }
            else if (parts.Length == 2)
            {
                tag = parts[0];
                if (!int.TryParse(parts[1], out page))
                    throw new System.ArgumentException("页码必须是正整数。用法：/help [Tag] [页码] 或 /Tag Help [页码]");
            }
            else if (parts.Length > 2)
                throw new System.ArgumentException("用法：/help [Tag] [页码] 或 /Tag Help [页码]");
            context.Reply(context.Session.GetHelp(page, tag));
            LastSucceeded = true;
        }
        public override void Undo() { } // Read-only query.
    }
}

