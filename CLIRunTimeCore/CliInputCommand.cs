using PMR_Command;

namespace PMR
{
    /// <summary>Session-local console operation; business Commands stay on their System.</summary>
    public abstract class CliInputCommand : PMR_BaseCommand<CliContext>
    {
        public virtual bool CanUndo => true;
    }
}

