namespace PMR_Command
{
    /// <summary>
    /// Public contract for an executable and reversible PMR command.
    /// Instances may be executed directly or hosted by a <see cref="PMR_BaseSystem"/>.
    /// </summary>
    public interface ICommand
    {
        void Execute();
        void Undo();
    }
}
