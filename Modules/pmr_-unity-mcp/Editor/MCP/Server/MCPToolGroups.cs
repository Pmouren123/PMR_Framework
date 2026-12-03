using System;
using System.Collections.Generic;
using System.Reflection;
using PMR.UnityMCP.Editor.Api.Models;
using PMR.UnityMCP.Editor.Tools;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    /// <summary>Groups the MCP surface while retaining the original operation as execution identity.</summary>
    internal static class MCPToolGroups
    {
        private static readonly Dictionary<string, string> CategoryGroups = new Dictionary<string, string>
        {
            ["GameObject"] = "unity_game_object",
            ["Hierarchy"] = "unity_game_object",
            ["ComponentProperty"] = "unity_component",
            ["Scene"] = "unity_scene",
            ["Asset"] = "unity_asset",
            ["File"] = "unity_file",
            ["Code"] = "unity_script",
            ["Script"] = "unity_script",
            ["Prefab"] = "unity_prefab",
            ["Camera"] = "unity_camera",
            ["Screenshot"] = "unity_screenshot",
            ["Performance"] = "unity_performance",
            ["InputSimulation"] = "unity_input",
            ["EditorState"] = "unity_editor",
            ["MenuItem"] = "unity_editor",
            ["Visual"] = "unity_editor",
            ["Compilation"] = "unity_compilation",
            ["Package"] = "unity_package",
            ["UI"] = "unity_ui",
            ["Animation"] = "unity_animation"
        };

        public static bool IsGroup(string name) => name != null && CategoryGroups.ContainsValue(name);

        public static string GetGroup(string operation, MethodInfo method)
        {
            if (string.Equals(operation, "execute_code", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(operation, "test_connection", StringComparison.OrdinalIgnoreCase) || method == null)
                return null;

            // External providers retain their public surface even if they reuse a category.
            if (method.DeclaringType?.Namespace != "PMR.UnityMCP.Editor.Tools.Builtins")
                return null;

            var category = method.DeclaringType.GetCustomAttribute<ToolProviderAttribute>()?.Category;
            return category != null && CategoryGroups.TryGetValue(category, out var group) ? group : null;
        }

        public static bool TryUnwrap(Dictionary<string, object> arguments,
            out string operation, out Dictionary<string, object> operationArguments)
        {
            operation = null;
            operationArguments = null;
            if (!arguments.TryGetValue("action", out var action) || !(action is string name) ||
                string.IsNullOrWhiteSpace(name))
                return false;

            operation = name;
            operationArguments = new Dictionary<string, object>(arguments);
            operationArguments.Remove("action");
            return true;
        }

        public static string Validate(string group, string operation, MethodInfo method,
            Dictionary<string, object> arguments)
        {
            if (GetGroup(operation, method) != group || !ToolRegistry.IsEnabled(operation))
                return "UNKNOWN_ACTION";

            ToolParametersDef schema = ToolSchemaBuilder.BuildFromMethod(operation, method).function.parameters;
            foreach (var required in schema.required)
            {
                if (!arguments.TryGetValue(required, out var value) || value == null)
                    return "MISSING_ACTION_ARGUMENT";
            }
            foreach (var argument in arguments)
            {
                if (!schema.properties.ContainsKey(argument.Key))
                    return "UNKNOWN_ACTION_ARGUMENT";
            }
            return null;
        }

        public static Dictionary<string, object> Export(string group, List<ToolDefinition> actions)
        {
            actions.Sort((left, right) => string.CompareOrdinal(left.function.name, right.function.name));
            var names = new List<string>();
            var descriptions = new List<string>();
            var properties = new Dictionary<string, object>();
            foreach (var action in actions)
            {
                string name = action.function.name;
                names.Add(name);
                var required = action.function.parameters.required;
                descriptions.Add(name + (required.Count > 0 ? " (required: " + string.Join(", ", required) + ")" : "") +
                    ": " + action.function.description);
                foreach (var parameter in action.function.parameters.properties)
                {
                    var incoming = MCPToolExporter.ConvertPropertyToJsonSchema(parameter.Value);
                    string description = name + ": " + parameter.Value.description;
                    if (!properties.TryGetValue(parameter.Key, out var existing))
                    {
                        incoming["description"] = description;
                        properties[parameter.Key] = incoming;
                    }
                    else
                    {
                        var merged = (Dictionary<string, object>)existing;
                        merged["description"] += "\n" + description;
                        // Shared field names may have different scalar types across actions.
                        var types = merged["type"] as List<string> ?? new List<string> { (string)merged["type"] };
                        if (!types.Contains(parameter.Value.type)) types.Add(parameter.Value.type);
                        if (types.Count > 1) merged["type"] = types;
                        // Per-action validation belongs to the selected operation, not a shared enum.
                        merged.Remove("enum");
                        merged.Remove("default");
                    }
                }
            }
            properties["action"] = new Dictionary<string, object>
            {
                ["type"] = "string", ["enum"] = names,
                ["description"] = "Operation to execute. Supply its parameters as sibling fields; omit parameters belonging to other actions."
            };
            return new Dictionary<string, object>
            {
                ["name"] = group,
                ["description"] = "Unity operations selected by action. Only actions allowed by the active tool profile are listed.\n" + string.Join("\n", descriptions),
                ["inputSchema"] = new Dictionary<string, object>
                {
                    ["type"] = "object", ["properties"] = properties,
                    ["required"] = new[] { "action" }, ["additionalProperties"] = false
                }
            };
        }
    }
}
