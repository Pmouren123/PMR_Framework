using System;
using System.Collections.Generic;
using System.Linq;
using PMR.UnityMCP.Editor.Api.Models;
using PMR.UnityMCP.Editor.Settings;
using PMR.UnityMCP.Editor.Tools;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    /// <summary>The exposure editor uses the same operation-to-tool mapping as the MCP exporter.</summary>
    internal static class MCPToolExposureModel
    {
        internal sealed class Entry
        {
            public string Name;
            public bool IsGroup;
            public readonly List<ToolDefinition> Operations = new List<ToolDefinition>();

            public int SelectedCount(ISet<string> selected)
                => Operations.Count(operation => selected.Contains(operation.function.name));

            public void SetSelected(ISet<string> selected, bool enabled)
            {
                foreach (var operation in Operations)
                {
                    if (enabled) selected.Add(operation.function.name);
                    else selected.Remove(operation.function.name);
                }
            }
        }

        public static List<Entry> Build(IEnumerable<ToolDefinition> operations)
        {
            var entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var operation in operations)
            {
                string name = operation.function.name;
                string group = MCPToolGroups.GetGroup(name, ToolRegistry.GetMethod(name));
                string exposedName = group ?? name;
                if (!entries.TryGetValue(exposedName, out var entry))
                    entries[exposedName] = entry = new Entry { Name = exposedName, IsGroup = group != null };
                entry.Operations.Add(operation);
            }

            foreach (var entry in entries.Values)
                entry.Operations.Sort((left, right) => string.CompareOrdinal(left.function.name, right.function.name));
            return entries.Values.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static HashSet<string> GetSelection(ISettingsController settings, string profile, IEnumerable<string> available)
        {
            var parsed = MCPToolExportPolicy.Parse(profile);
            return new HashSet<string>(available.Where(name => MCPToolExportPolicy.IsToolAllowed(name, parsed,
                settings.MCPCoreToolsConfigured, settings.MCPCoreTools,
                settings.MCPFullToolsConfigured, settings.MCPFullTools)), StringComparer.OrdinalIgnoreCase);
        }

        public static int SelectedToolCount(IEnumerable<Entry> entries, ISet<string> selected)
            => entries.Count(entry => entry.SelectedCount(selected) > 0);
    }
}
