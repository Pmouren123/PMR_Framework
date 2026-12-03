using System;

namespace PMR
{
    public enum CliLogLevel { Info, Warning, Error }

    [Serializable]
    public sealed class CliLogEntry
    {
        public string Message { get; }
        public CliLogLevel Level { get; }
        public CliLogEntry(string message, CliLogLevel level = CliLogLevel.Info) { Message = message; Level = level; }

        public static CliLogLevel LevelForCode(string code)
        {
            switch (code)
            {
                case "INVOCATION_FAILED": case "DISPATCH_FAILED": case "UNDO_FAILED": return CliLogLevel.Error;
                case "SUCCEEDED": case "INVOKED": case "RUNNING": return CliLogLevel.Info;
                default: return CliLogLevel.Warning;
            }
        }
    }
}
