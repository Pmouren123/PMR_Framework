using System;

namespace PMR.Editor
{
    /// <summary>Enables an independent path-mapping SO and automatic argument mapping for an EditorCommand.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class EditorCommandPathMappingAttribute : Attribute
    {
        public EditorCommandPathMappingAttribute(params string[] defaultAliasPathPairs)
        {
            DefaultAliasPathPairs = defaultAliasPathPairs ?? Array.Empty<string>();
        }

        public string[] DefaultAliasPathPairs { get; }
    }
}
