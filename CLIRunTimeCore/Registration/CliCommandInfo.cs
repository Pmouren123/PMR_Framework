using System;
#if UNITY_EDITOR || !ENABLE_IL2CPP
using System.Reflection;
#endif
using PMR_Command;

namespace PMR
{
    /// <summary>Metadata usable by a runtime console or an offline editor catalog.</summary>
    public sealed class CliCommandInfo
    {
        public Type CommandType { get; }
        public PMR_BaseSystem Host { get; }
        public ICommand Command { get; }
        public string Name { get; }
        public string Tag { get; }
        public string[] Aliases { get; }
        public string Arguments { get; }
        public string Usage => "/" + Name + (string.IsNullOrWhiteSpace(Arguments) ? string.Empty : " " + Arguments);
        public string Description { get; }
        public string Details { get; }
        public bool RequiresAuthority { get; }
        public Type[] HostTypes { get; }
        internal Action<ICommand, string> TypedInvoker { get; }

        internal CliCommandInfo(Type type, Type[] hosts, string name, string hint, string tag,
            string[] aliases, string description, string details, Action<ICommand, string> invoke)
        {
            CommandType = type ?? throw new ArgumentNullException(nameof(type));
            HostTypes = hosts ?? Array.Empty<Type>();
            Name = name;
            Arguments = hint ?? string.Empty;
            Tag = tag?.Trim() ?? string.Empty;
            Aliases = aliases ?? Array.Empty<string>();
            Description = description ?? string.Empty;
            Details = details ?? string.Empty;
            RequiresAuthority = true;
            TypedInvoker = invoke ?? throw new ArgumentNullException(nameof(invoke));
        }

        internal CliCommandInfo(PMR_BaseSystem host, ICommand command)
        {
            Host = host;
            Command = command ?? throw new ArgumentNullException(nameof(command));
            CommandType = command.GetType();
            if (CliCommandCatalog.TryGet(CommandType, out var declaration))
            {
                Name = declaration.Name; Tag = declaration.Tag; Aliases = declaration.Aliases;
                Arguments = declaration.Arguments; Description = declaration.Description; Details = declaration.Details;
                HostTypes = declaration.HostTypes; RequiresAuthority = declaration.RequiresAuthority;
                TypedInvoker = declaration.TypedInvoker;
                return;
            }
#if UNITY_EDITOR || !ENABLE_IL2CPP
            var metadata = CommandType.GetCustomAttribute<RegisterCLICommandAttribute>();
            var instruction = CommandType.GetCustomAttribute<CommandInstructionAttribute>();
            Name = metadata?.Name ?? CommandType.Name;
            Tag = metadata?.Tag?.Trim() ?? string.Empty;
            Aliases = metadata?.Aliases ?? Array.Empty<string>();
            Arguments = metadata?.Hint ?? string.Empty;
            Description = instruction?.Title ?? string.Empty;
            Details = instruction?.Instruction ?? string.Empty;
            HostTypes = metadata?.SystemTypes ?? new[] { host.GetType() };
#else
            // DispatchHosted already supplies a direct invocation; it needs no reflected CLI exposure.
            Name = CommandType.Name;
            Tag = Arguments = Description = Details = string.Empty;
            Aliases = Array.Empty<string>();
            HostTypes = new[] { host.GetType() };
#endif
            RequiresAuthority = true;
        }

        public CliCommandInfo(Type type, PMR_BaseSystem host = null, ICommand command = null)
        {
            CommandType = type ?? throw new ArgumentNullException(nameof(type));
            Host = host;
            Command = command;
            if (CliCommandCatalog.TryGet(type, out var declaration))
            {
                Name = declaration.Name; Tag = declaration.Tag; Aliases = declaration.Aliases;
                Arguments = declaration.Arguments; Description = declaration.Description; Details = declaration.Details;
                HostTypes = declaration.HostTypes; RequiresAuthority = declaration.RequiresAuthority;
                TypedInvoker = declaration.TypedInvoker;
                return;
            }
#if UNITY_EDITOR || !ENABLE_IL2CPP
            var metadata = type.GetCustomAttribute<RegisterCLICommandAttribute>()
                ?? throw new ArgumentException("Missing RegisterCLICommand attribute: " + type.FullName);
            Name = metadata.Name;
            Tag = metadata.Tag?.Trim() ?? string.Empty;
            Aliases = metadata.Aliases ?? Array.Empty<string>();
            Arguments = metadata.Hint;
            HostTypes = metadata.SystemTypes;
            RequiresAuthority = true;
            var instruction = type.GetCustomAttribute<CommandInstructionAttribute>();
            Description = instruction?.Title ?? string.Empty;
            Details = instruction?.Instruction ?? string.Empty;
#else
            throw CliAotProcessor.MissingDeclaration(type);
#endif
        }

        public CliCommandInfo(CliInputCommand command, string name, string arguments, string description, params string[] aliases)
            : this(command, name, arguments, description, string.Empty, aliases)
        {
        }

        public CliCommandInfo(CliInputCommand command, string name, string arguments, string description, string tag, string[] aliases)
        {
            Command = command ?? throw new ArgumentNullException(nameof(command));
            CommandType = command.GetType();
            Name = name;
            Tag = tag?.Trim() ?? string.Empty;
            Arguments = arguments;
            Description = description;
            Details = string.Empty;
            Aliases = aliases ?? Array.Empty<string>();
            HostTypes = Array.Empty<Type>();
            RequiresAuthority = false;
        }

        private CliCommandInfo(CliCommandInfo declaration, PMR_BaseSystem host, ICommand command)
        {
            CommandType = declaration.CommandType;
            Name = declaration.Name;
            Tag = declaration.Tag;
            Aliases = declaration.Aliases;
            Arguments = declaration.Arguments;
            Description = declaration.Description;
            Details = declaration.Details;
            RequiresAuthority = declaration.RequiresAuthority;
            TypedInvoker = declaration.TypedInvoker;
            HostTypes = declaration.HostTypes;
            Host = host;
            Command = command;
        }

        internal CliCommandInfo Bind(PMR_BaseSystem host, ICommand command) => new CliCommandInfo(this, host, command);

    }
}

