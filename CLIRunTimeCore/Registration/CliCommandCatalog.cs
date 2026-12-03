using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PMR
{
    /// <summary>Immutable Command declarations populated by the attribute bootstrap, independent of live Systems.</summary>
    internal static class CliCommandCatalog
    {
        private static readonly Dictionary<Type, CliCommandInfo> declarations = new Dictionary<Type, CliCommandInfo>();
        internal static IEnumerable<CliCommandInfo> Declarations => declarations.Values;
        internal static void Clear() => declarations.Clear();
        internal static bool TryGet(Type type, out CliCommandInfo info) => declarations.TryGetValue(type, out info);

        internal static void Declare(Type type)
        {
            Declare(new CliCommandInfo(type));
        }

        internal static void Declare(CliCommandInfo info)
        {
            Type type = info.CommandType;
            if (info.Tag.Any(char.IsWhiteSpace) || info.Tag.StartsWith("/") ||
                (info.Tag.Length > 0 && info.Tag.All(char.IsDigit)))
            {
                Debug.LogError("[PMR CLI] Invalid help tag on " + type.FullName + ": " + info.Tag +
                    ". Use a single token without a leading slash; page numbers are reserved.");
                return;
            }
            foreach (string name in new[] { info.Name }.Concat(info.Aliases))
                if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsWhiteSpace) || name.StartsWith("/"))
                {
                    Debug.LogError("[PMR CLI] Invalid command name on " + type.FullName + ": " + name);
                    return;
                }
            declarations[type] = info;
        }
    }
}
