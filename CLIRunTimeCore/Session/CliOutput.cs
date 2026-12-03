using System;
using System.Threading;

namespace PMR
{
    /// <summary>Routes business feedback to the CLI invocation that produced it, including awaited work.</summary>
    public static class CliOutput
    {
        private static readonly AsyncLocal<Action<string, CliLogLevel>> current = new AsyncLocal<Action<string, CliLogLevel>>();

        /// <summary>Returns true when CLI owns this feedback, even if its invocation has since expired.</summary>
        public static bool TryWrite(string message, CliLogLevel level = CliLogLevel.Info)
        {
            var sink = current.Value;
            if (sink == null) return false;
            sink(message, level);
            return true;
        }

        internal static IDisposable Begin(Action<string, CliLogLevel> sink) => new Scope(sink);

        private sealed class Scope : IDisposable
        {
            private readonly Action<string, CliLogLevel> previous;
            public Scope(Action<string, CliLogLevel> sink)
            {
                previous = current.Value;
                current.Value = sink;
            }
            public void Dispose() => current.Value = previous;
        }
    }
}
