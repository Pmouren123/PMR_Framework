using System;
using System.Threading.Tasks;
using PMR_Command;

namespace PMR
{
    /// <summary>Typed async business operation; the common executor waits for Completion before recording history.</summary>
    public abstract class AsyncCliCommand<TSystem, TParameter> : PMR_BaseCommand<TParameter>, ICommandStatus, IAsyncCommand
        where TSystem : PMR_BaseSystem
    {
        public Task<bool> LastExecution { get; private set; }
        public Task Completion => LastExecution ?? Task.CompletedTask;
        public bool IsRunning => LastExecution != null && !LastExecution.IsCompleted;
        public bool LastSucceeded { get; private set; }
        protected void RegisterUndo(Func<TSystem, bool> reverse)
        {
            if (reverse == null) throw new ArgumentNullException(nameof(reverse));
            var host = CliCommandHost.Require<TSystem>(this);
            base.RegisterUndo(() => reverse(host));
        }
        public sealed override void Execute(TParameter parameter)
        {
            if (IsRunning) throw new CommandBusyException();
            LastSucceeded = false;
            var system = CliCommandHost.Require<TSystem>(this);
            var completion = new TaskCompletionSource<bool>();
            LastExecution = completion.Task;
            _ = Run(system, parameter, RegistrationVersion, completion);
        }
        private async Task Run(TSystem system, TParameter parameter, int version, TaskCompletionSource<bool> completion)
        {
            try
            {
                bool succeeded = await OnExecuteAsync(system, parameter);
                if (version != RegistrationVersion || !ReferenceEquals(CliCommandHost.Require<TSystem>(this), system))
                    throw new CommandHostUnavailableException("异步命令的宿主已注销或更换，完成结果已失效。");
                LastSucceeded = succeeded;
                completion.TrySetResult(succeeded);
            }
            catch (OperationCanceledException) { LastSucceeded = false; completion.TrySetCanceled(); }
            catch (Exception error) { LastSucceeded = false; completion.TrySetException(error); }
        }
        protected override void OnUnRegisterCommand(PMR_BaseSystem system)
        {
            LastSucceeded = false;
            base.OnUnRegisterCommand(system);
        }
        protected abstract Task<bool> OnExecuteAsync(TSystem system, TParameter parameter);
    }
}
