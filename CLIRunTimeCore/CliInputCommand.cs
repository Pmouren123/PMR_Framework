using PMR_Command;

namespace PMR
{
    /// <summary>Session-local console operation using the ordinary Command execution and receipt contract.</summary>
    public abstract class CliInputCommand : PMR_BaseCommand<CliContext> { }
}
