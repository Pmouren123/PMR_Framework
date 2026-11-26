using System;

namespace PMR
{
    /// <summary>Registers a Command on its System and exposes that same instance to PMR CLI.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class RegisterCLICommandAttribute : RegisterCommandAttribute
    {
        public RegisterCLICommandAttribute(Type systemType, string command, string hint, string tag = "") : base(systemType)
        {
            Name = command;
            Hint = hint ?? string.Empty;
            Tag = tag;
        }

        public string Name { get; }
        public string Hint { get; }
        public string Tag { get; set; }
        /// <summary>Alternate CLI invocation names.</summary>
        public string[] Aliases { get; set; } = Array.Empty<string>();
    }
}
