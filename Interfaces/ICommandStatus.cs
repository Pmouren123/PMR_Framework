namespace PMR_Command
{
    /// <summary>Optional business success reporting; otherwise a normal return means invoked.</summary>
    public interface ICommandStatus
    {
        bool LastSucceeded { get; }
    }
}
