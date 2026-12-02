using System;
using System.Reflection;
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

        internal CliCommandInfo(PMR_BaseSystem host, ICommand command)
        {
            Host = host;
            Command = command ?? throw new ArgumentNullException(nameof(command));
            CommandType = command.GetType();
            var metadata = CommandType.GetCustomAttribute<RegisterCLICommandAttribute>();
            var instruction = CommandType.GetCustomAttribute<CommandInstructionAttribute>();
            Name = metadata?.Name ?? CommandType.Name;
            Tag = metadata?.Tag?.Trim() ?? string.Empty;
            Aliases = metadata?.Aliases ?? Array.Empty<string>();
            Arguments = metadata?.Hint ?? string.Empty;
            Description = instruction?.Title ?? string.Empty;
            Details = instruction?.Instruction ?? string.Empty;
            HostTypes = metadata?.SystemTypes ?? new[] { host.GetType() };
            RequiresAuthority = true;
        }

        public CliCommandInfo(Type type, PMR_BaseSystem host = null, ICommand command = null)
        {
            CommandType = type ?? throw new ArgumentNullException(nameof(type));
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
            Host = host;
            Command = command;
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
            HostTypes = declaration.HostTypes;
            Host = host;
            Command = command;
        }

        internal CliCommandInfo Bind(PMR_BaseSystem host, ICommand command) => new CliCommandInfo(this, host, command);

    }
}

