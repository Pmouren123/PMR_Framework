using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;

namespace PMR.Editor
{
    internal static class EditorCommandCatalog
    {
        internal static IReadOnlyList<CliCommandInfo> Discover()
        {
            var result = new List<CliCommandInfo>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<EditorCommand>())
            {
                if (type.IsAbstract || type.ContainsGenericParameters) continue;
                var metadata = type.GetCustomAttribute<EditorCommandAttribute>();
                if (metadata == null) continue;
                if (!IsValidName(metadata.Name) || metadata.Aliases?.Any(alias => !IsValidName(alias)) == true || type.GetConstructor(Type.EmptyTypes) == null)
                {
                    UnityEngine.Debug.LogWarning("[PMR CLI] EditorCommand needs valid single-token names and a public parameterless constructor: " + type.FullName);
                    continue;
                }

                try
                {
                    var command = (EditorCommand)Activator.CreateInstance(type);
                    result.Add(new CliCommandInfo(command, metadata.Name, metadata.Arguments,
                        metadata.Description, "EditorCommand", metadata.Aliases));
                }
                catch (Exception error)
                {
                    UnityEngine.Debug.LogError("[PMR CLI] Failed to create EditorCommand '" + type.FullName + "': " + error.Message);
                }
            }
            return result.OrderBy(info => info.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static bool IsValidName(string name) => !string.IsNullOrWhiteSpace(name) &&
            !name.StartsWith("/", StringComparison.Ordinal) && !name.Any(char.IsWhiteSpace);
    }
}
