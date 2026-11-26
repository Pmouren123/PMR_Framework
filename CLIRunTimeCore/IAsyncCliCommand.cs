using System.Threading.Tasks;

namespace PMR
{
    public interface IAsyncCliCommand
    {
        Task Completion { get; }
    }
}

