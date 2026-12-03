using System;
using PMR_Command;
using UnityEngine.Scripting;

namespace PMR
{
    /// <summary>
    /// Owns CLI declarations and direct invocation required by managed stripping and IL2CPP.
    /// Concrete factories/invokers must be referenced by a rooted startup callback before stripping.
    /// </summary>
    [Preserve]
    internal static class CliAotProcessor
    {
        /// <summary>Stores factory/metadata/invoker declarations without constructing a Command or host.</summary>
        [Preserve]
        internal static void Register<TCommand>(Type[] hosts, Func<TCommand> factory,
            string name, string hint, string tag, string[] aliases, string description, string details,
            Action<TCommand, string> invoke) where TCommand : BaseCommand
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            if (invoke == null) throw new ArgumentNullException(nameof(invoke));
            if (hosts == null || hosts.Length == 0)
                throw new ArgumentException("CLI Commands require at least one host.", nameof(hosts));
            foreach (var host in hosts)
                if (host == null || !typeof(PMR_BaseSystem).IsAssignableFrom(host))
                    throw new ArgumentException("CLI hosts must be PMR_BaseSystem types.", nameof(hosts));

            Declare(typeof(TCommand), hosts, name, hint, tag, aliases, description, details,
                (command, arguments) => invoke((TCommand)command, arguments));
            // Keep the factory deferred. Invoking it here would create an unowned business instance.
            foreach (var host in hosts)
                PMR_RuntimeRegistry.RegisterCommand(host, typeof(TCommand), () => factory());
        }

        /// <summary>Declares CLI metadata/invocation when the command factory is registered separately.</summary>
        [Preserve]
        internal static void Declare(Type commandType, Type[] hosts, string name, string hint,
            string tag, string[] aliases, string description, string details, Action<ICommand, string> invoke)
        {
            CliCommandCatalog.Declare(new CliCommandInfo(commandType, hosts, name, hint, tag,
                aliases, description, details, invoke));
        }

        internal static bool TryExecute(CliCommandInfo info, string arguments)
        {
            // Custom parsing takes precedence over generated argument parsing on every backend.
            if (info.Command is ICliArgumentCommand custom)
            {
                custom.ExecuteCli(arguments);
                return true;
            }
            if (info.TypedInvoker != null)
            {
                info.TypedInvoker(info.Command, arguments);
                return true;
            }
#if ENABLE_IL2CPP && !UNITY_EDITOR
            throw MissingDeclaration(info.CommandType);
#else
            return false;
#endif
        }

        internal static InvalidOperationException MissingDeclaration(Type commandType) =>
            new InvalidOperationException("[PMR CLI AOT] Missing static declaration/invoker for '" +
                commandType.FullName + "'. Keep the PMR registration generator and its RoslynAnalyzer label, " +
                "or call PMR_AotProcessor.RegisterCli with a concrete factory and typed invoker from a rooted " +
                "startup callback. IL2CPP cannot fall back to reflection.");
    }
}
