namespace PMR_Command
{
    /// <summary>
    /// Minimal base implementation for reusable, pure C# commands.
    /// </summary>
    public abstract class BaseCommand : ICommand
    {
        public abstract void Execute();
        public abstract void Undo();
    }

    /// <summary>
    /// PMR-prefixed alias for projects that follow the framework type naming convention.
    /// </summary>
    public abstract class PMR_BaseCommand : BaseCommand
    {
    }
}
