namespace PMR_Command
{
    /// <summary>An executable operation. Reversal belongs to each execution, not the reusable command.</summary>
    public interface ICommand
    {
        bool IsReadOnly { get; }
        void Execute();
    }

    public interface ICommand<T> : ICommand
    {
        void Execute(T parameter);
    }
}
