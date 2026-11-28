using System;
using System.Threading.Tasks;

namespace PMR_Command
{
    /// <summary>The common invocation boundary for System, CLI and editor calls.</summary>
    public static class CommandExecutor
    {
        public static CommandExecution Execute(ICommand command, Action invoke = null)
        {
            if (command is IAsyncCommand)
                throw new InvalidOperationException("Use ExecuteAsync for an asynchronous Command.");
            return Run(command, invoke, false).GetAwaiter().GetResult();
        }

        public static Task<CommandExecution> ExecuteAsync(ICommand command, Action invoke = null)
            => Run(command, invoke, true);

        private static async Task<CommandExecution> Run(ICommand command, Action invoke, bool awaitCompletion)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            var owned = command as BaseCommand;
            var host = owned?.Owner;
            int version = owned?.RegistrationVersion ?? 0;
            ValidateHost(owned, host, version);
            owned?.BeginExecution();
            bool ended = false;
            try
            {
                (invoke ?? command.Execute)();
                if (awaitCompletion && command is IAsyncCommand asynchronous) await asynchronous.Completion;
                ValidateHost(owned, host, version);
                bool hasBusinessResult = command is ICommandStatus;
                bool businessSucceeded = command is ICommandStatus status && status.LastSucceeded;
                var receipt = owned?.EndExecution(!hasBusinessResult || businessSucceeded);
                ended = true;
                return new CommandExecution(command, hasBusinessResult, businessSucceeded, receipt);
            }
            finally
            {
                if (!ended) owned?.EndExecution(false);
            }
        }

        private static void ValidateHost(BaseCommand command, PMR_BaseSystem host, int version)
        {
            if (command == null) return;
            if (command.RegistrationVersion != version || !ReferenceEquals(command.Owner, host) ||
                (!ReferenceEquals(host, null) && (host == null || !host.IsInitialized || !host.HasCommand(command))))
                throw new CommandHostUnavailableException("命令宿主未初始化或已注销，执行结果已失效。");
        }
    }
}
