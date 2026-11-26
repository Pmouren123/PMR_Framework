using System;
using System.Threading.Tasks;
using PMR_Command;
using UnityEngine;

namespace PMR
{
    /// <summary>Tracks the entire business operation without async void. Shared command instances reject concurrent execution.</summary>
    public abstract class AsyncCliCommand<TSystem, TParameter> : PMR_BaseCommand<TParameter>, ICliCommandStatus, IAsyncCliCommand, ICliUndoSource
        where TSystem : PMR_BaseSystem
    {
        private int registrationVersion;
        private CliUndoAction undo;
        public CliUndoAction TakeUndo() { var receipt = undo; undo = null; return receipt; }
        protected void RegisterUndo(Func<TSystem, bool> reverse)
        {
            undo?.Dispose();
            var host = CliCommandHost.Require<TSystem>(this);
            int version = registrationVersion;
            undo = new CliUndoAction(() => version == registrationVersion &&
                ReferenceEquals(CliCommandHost.Require<TSystem>(this), host) && reverse(host));
        }
        public Task<bool> LastExecution { get; private set; }
        public Task Completion => LastExecution ?? Task.CompletedTask;
        public bool IsRunning => LastExecution != null && !LastExecution.IsCompleted;
        public bool LastSucceeded { get; private set; }

        public sealed override void Execute(TParameter parameter)
        {
            // Runtime callers can await ExecuteAsync. The ICommand adapter observes failures for fire-and-forget callers.
            _ = ObserveFailure(ExecuteAsync(parameter));
        }

        public Task<bool> ExecuteAsync(TParameter parameter)
        {
            if (IsRunning) throw new CliCommandBusyException();
            LastSucceeded = false;
            undo?.Dispose(); undo = null;
            var system = CliCommandHost.Require<TSystem>(this);
            var completion = new TaskCompletionSource<bool>();
            // Publish before invoking business code, including operations that complete or reenter synchronously.
            LastExecution = completion.Task;
            _ = Run(system, parameter, registrationVersion, completion);
            return completion.Task;
        }

        private async Task Run(TSystem system, TParameter parameter, int version, TaskCompletionSource<bool> completion)
        {
            try
            {
                bool succeeded = await OnExecuteAsync(system, parameter);
                if (version != registrationVersion || !ReferenceEquals(CliCommandHost.Require<TSystem>(this), system))
                    throw new CliHostUnavailableException("异步命令的宿主已注销或更换，完成结果已失效。");
                LastSucceeded = succeeded;
                if (!succeeded) { undo?.Dispose(); undo = null; }
                completion.TrySetResult(succeeded);
            }
            catch (OperationCanceledException) { LastSucceeded = false; undo?.Dispose(); undo = null; completion.TrySetCanceled(); }
            catch (Exception error) { LastSucceeded = false; undo?.Dispose(); undo = null; completion.TrySetException(error); }
        }

        private async Task ObserveFailure(Task<bool> execution)
        {
            try { await execution; }
            catch (OperationCanceledException) { }
            catch (CliHostUnavailableException error) { Debug.LogWarning(error.Message, Owner); }
            catch (Exception error) { Debug.LogException(error, Owner); }
        }

        public sealed override void Undo()
        {
            LastSucceeded = false;
            LastSucceeded = OnUndo(CliCommandHost.Require<TSystem>(this));
        }

        protected override void OnUnRegisterCommand(PMR_BaseSystem system)
        {
            registrationVersion++;
            LastSucceeded = false;
            undo?.Dispose(); undo = null;
            base.OnUnRegisterCommand(system);
        }

        protected abstract Task<bool> OnExecuteAsync(TSystem system, TParameter parameter);
        // Direct business callers own cancellation policy; CLI Undo waits for execution to complete.
        protected virtual bool OnUndo(TSystem system) => undo != null && undo.TryUndo();
    }
}
