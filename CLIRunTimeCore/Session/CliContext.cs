namespace PMR
{
    public sealed class CliContext
    {
        public PMR_CliSession Session { get; }
        public string Arguments { get; }

        public CliContext(PMR_CliSession session, string arguments)
        {
            Session = session;
            Arguments = arguments;
        }

        public void Reply(string message, CliLogLevel level = CliLogLevel.Info) => Session.Write(message, level);
    }
}

