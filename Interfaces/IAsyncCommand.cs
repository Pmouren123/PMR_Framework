using System.Threading.Tasks;

namespace PMR_Command
{
    public interface IAsyncCommand
    {
        Task Completion { get; }
    }
}
