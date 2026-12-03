using System;

namespace PMR
{
    /// <summary>Stable operation handle; async completion updates the same result for UI and AI callers.</summary>
    public sealed class CliExecutionResult
    {
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string Code { get; internal set; } = "RUNNING";
        public string Message { get; internal set; } = string.Empty;
        public bool Completed { get; internal set; }
        public bool Succeeded => Completed && (Code == "SUCCEEDED" || Code == "INVOKED");
        public bool HasBusinessResult { get; internal set; }
        public bool BusinessSucceeded { get; internal set; }
    }
}
