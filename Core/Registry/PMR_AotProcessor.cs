using System;
using System.Collections.Generic;
using PMR_Command;

namespace PMR
{
    /// <summary>
    /// Unified entry for compile-time AOT providers and CLI declarations.
    /// Rooted providers retain concrete factories/invokers; runtime registration cannot restore stripped code.
    /// </summary>
    public static class PMR_AotProcessor
    {
        public const int ProtocolVersion = 1;
        private static readonly SortedDictionary<string, Action> providers =
            new SortedDictionary<string, Action>(StringComparer.Ordinal);

        /// <summary>
        /// Installs and applies a declaration-only provider. Reinstalling the same id replaces its callback.
        /// Providers record types, metadata and delegates; they must not construct business instances.
        /// </summary>
        public static void Install(string providerId, Action register)
        {
            if (string.IsNullOrEmpty(providerId)) throw new ArgumentException(nameof(providerId));
            providers[providerId] = register ?? throw new ArgumentNullException(nameof(register));
            register();
        }

        // Keep providers across Reset and domain-reload-disabled Play sessions.
        internal static void Apply()
        {
            foreach (var register in providers.Values) register();
        }

        /// <summary>
        /// Declares a CLI factory, metadata and typed invoker without invoking the factory.
        /// The host's normal Command creation path constructs the business instance later.
        /// </summary>
        public static void RegisterCli<TCommand>(Type[] hosts, Func<TCommand> factory,
            string name, string hint, string tag, string[] aliases, string description, string details,
            Action<TCommand, string> invoke) where TCommand : BaseCommand
        {
            CliAotProcessor.Register(hosts, factory, name, hint, tag, aliases, description, details, invoke);
        }

        /// <summary>Declares CLI metadata/invocation when a concrete factory is registered separately.</summary>
        public static void DeclareCli(Type commandType, Type[] hosts, string name, string hint,
            string tag, string[] aliases, string description, string details, Action<ICommand, string> invoke)
        {
            CliAotProcessor.Declare(commandType, hosts, name, hint, tag, aliases, description, details, invoke);
        }
    }
}
