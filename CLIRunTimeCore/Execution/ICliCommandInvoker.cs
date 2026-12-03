namespace PMR
{
    /// <summary>Replace text parsing/invocation without changing session, catalog, or UI code.</summary>
    public interface ICliCommandInvoker
    {
        void Execute(CliCommandInfo command, string arguments);
    }
}
