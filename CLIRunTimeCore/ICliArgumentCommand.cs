namespace PMR
{
    /// <summary>Override text argument parsing for a command with a custom syntax.</summary>
    public interface ICliArgumentCommand
    {
        void ExecuteCli(string arguments);
    }
}

