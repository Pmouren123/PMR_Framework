using System;
using PMR;

namespace PMR.Editor
{
    /// <summary>Metadata for a CLI command that exists only in the Unity Editor.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class EditorCommandAttribute : Attribute
    {
        public EditorCommandAttribute(string name, string arguments = "", string description = "")
        {
            Name = name;
            Arguments = arguments ?? string.Empty;
            Description = description ?? string.Empty;
        }

        public string Name { get; }
        public string Arguments { get; }
        public string Description { get; }
        public string[] Aliases { get; set; } = Array.Empty<string>();
    }

    /// <summary>Base for unregistered, Editor-only commands executed by the PMR CLI session.</summary>
    public abstract class EditorCommand : CliInputCommand { }
}
