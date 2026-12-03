// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using PMR.UnityMCP.Editor.Tools;
using PMR.UnityMCP.Editor.Settings;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    /// <summary>
    /// Exports PMR tool definitions to MCP tool schema format.
    /// </summary>
    internal class MCPToolExporter
    {
        private readonly ISettingsController _settings;

        public MCPToolExporter(ISettingsController settings)
        {
            _settings = settings;
        }

        public List<Dictionary<string, object>> ExportTools()
        {
            var mcpTools = new List<Dictionary<string, object>>();
            var groups = new Dictionary<string, List<PMR.UnityMCP.Editor.Api.Models.ToolDefinition>>();
            var tools = ToolSchemaBuilder.BuildAll();
            var profile = MCPToolExportPolicy.Parse(_settings?.MCPToolExportProfile);

            PluginDebugLogger.Log($"[PMR MCP Server] Exporting tools with profile '{MCPToolExportPolicy.ToSettingValue(profile)}'");

            foreach (var tool in tools)
            {
                if (!MCPToolExportPolicy.IsToolAllowed(
                        tool.function.name,
                        profile,
                        _settings?.MCPCoreToolsConfigured ?? false,
                        _settings?.MCPCoreTools,
                        _settings?.MCPFullToolsConfigured ?? false,
                        _settings?.MCPFullTools))
                    continue;

                string group = MCPToolGroups.GetGroup(tool.function.name, ToolRegistry.GetMethod(tool.function.name));
                if (group != null)
                {
                    if (!groups.TryGetValue(group, out var actions))
                        groups[group] = actions = new List<PMR.UnityMCP.Editor.Api.Models.ToolDefinition>();
                    actions.Add(tool);
                    continue;
                }

                var mcpTool = new Dictionary<string, object>
                {
                    ["name"] = tool.function.name,
                    ["description"] = MCPToolExportPolicy.BuildDescriptionPrefix(tool.function.name, profile) + tool.function.description,
                    ["inputSchema"] = ConvertParametersToJsonSchema(tool.function.parameters)
                };
                mcpTools.Add(mcpTool);
            }

            var groupNames = new List<string>(groups.Keys);
            groupNames.Sort(StringComparer.Ordinal);
            foreach (var groupName in groupNames)
            {
                var exported = MCPToolGroups.Export(groupName, groups[groupName]);
                exported["description"] = MCPToolExportPolicy.BuildDescriptionPrefix(profile) + exported["description"];
                mcpTools.Add(exported);
            }

            // Sort the final surface so grouped Unity tools also precede code fallback.
            mcpTools.Sort((left, right) =>
            {
                var leftName = (string)left["name"];
                var rightName = (string)right["name"];
                var rank = MCPToolExportPolicy.GetSortRank(leftName, profile)
                    .CompareTo(MCPToolExportPolicy.GetSortRank(rightName, profile));
                return rank != 0 ? rank : string.Compare(leftName, rightName, StringComparison.OrdinalIgnoreCase);
            });
            return mcpTools;
        }

        internal static Dictionary<string, object> ConvertParametersToJsonSchema(
            PMR.UnityMCP.Editor.Api.Models.ToolParametersDef parameters)
        {
            var properties = new Dictionary<string, object>();

            foreach (var prop in parameters.properties)
            {
                properties[prop.Key] = ConvertPropertyToJsonSchema(prop.Value);
            }

            var schema = new Dictionary<string, object>
            {
                ["type"] = "object",
                ["properties"] = properties
            };

            if (parameters.required != null && parameters.required.Count > 0)
                schema["required"] = parameters.required;

            return schema;
        }

        internal static Dictionary<string, object> ConvertPropertyToJsonSchema(
            PMR.UnityMCP.Editor.Api.Models.ToolPropertyDef property)
        {
            var schema = new Dictionary<string, object>
            {
                ["type"] = property.type, ["description"] = property.description
            };
            if (property.@enum != null && property.@enum.Count > 0) schema["enum"] = property.@enum;
            if (!string.IsNullOrEmpty(property.@default)) schema["default"] = property.@default;
            return schema;
        }
    }
}
