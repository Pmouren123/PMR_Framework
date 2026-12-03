// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;
using PMR.UnityMCP.Editor.MCP.Server;
using PMR.UnityMCP.Editor.Services;
using PMR.UnityMCP.Editor.Tools;
using PMR.UnityMCP.Editor.Tools.Helpers;

namespace PMR.UnityMCP.Editor.Tools.Builtins
{
    /// <summary>
    /// Structured MCP bridge for PMR_DebugAI. It provides a small, discoverable
    /// surface for finding live PMR records and testing debug requests without
    /// requiring execute_code snippets.
    /// </summary>
    [ToolProvider("PMRDebugger")]
    internal static class PMRDebuggerFunctions
    {
        [Description("Use PMR_DebugAI to find or test PMR Systems, Events, and Models. " +
                     "operation=find builds a filtered query; operation=test executes a supplied debug request " +
                     "or runs status when request_json is omitted. Results are returned as PMR debug JSON.")]
        [ReadOnlyTool]
        public static object PMRDebugger(
            [ToolParam("find or test", Required = false)] string operation = "find",
            [ToolParam("systems, events, models, or all", Required = false)] string target = "all",
            [ToolParam("Text filter for type, id, event, model, or scene", Required = false)] string query = null,
            [ToolParam("all, global, or scene", Required = false)] string scope = "all",
            [ToolParam("Include fields, model data, and event subscribers", Required = false)] bool include_state = true,
            [ToolParam("Only include registered live Systems/Models", Required = false)] bool registered_only = false,
            [ToolParam("Maximum records, default 200, capped at 1000", Required = false)] int limit = 200,
            [ToolParam("Raw PMR_DebugAI request JSON used by test", Required = false)] string request_json = null,
            [ToolParam("Pretty-print returned JSON", Required = false)] bool pretty = true)
        {
            if (string.Equals(operation, "find", StringComparison.OrdinalIgnoreCase))
                return ExecuteFind(target, query, scope, include_state, registered_only, limit, pretty);

            if (string.Equals(operation, "test", StringComparison.OrdinalIgnoreCase))
                return ExecuteTest(request_json, pretty);

            return Response.Error("INVALID_OPERATION", new { operation, accepted = new[] { "find", "test" } });
        }

        private static string ExecuteFind(
            string target, string query, string scope, bool includeState,
            bool registeredOnly, int limit, bool pretty)
        {
            string action;
            switch ((target ?? "all").Trim().ToLowerInvariant())
            {
                case "systems": action = "list_systems"; break;
                case "events": action = "list_events"; break;
                case "models": action = "list_models"; break;
                case "all": action = "snapshot"; break;
                default:
                    return SimpleJsonHelper.Serialize(Response.Error("INVALID_TARGET",
                        new { target, accepted = new[] { "systems", "events", "models", "all" } }));
            }

            var request = new Dictionary<string, object>
            {
                ["action"] = action,
                ["scope"] = string.IsNullOrWhiteSpace(scope) ? "all" : scope,
                ["query"] = query ?? string.Empty,
                ["includeState"] = includeState,
                ["registeredOnly"] = registeredOnly,
                ["limit"] = limit <= 0 ? 200 : limit,
                ["pretty"] = pretty
            };

            return ExecuteDebugAI(SimpleJsonHelper.Serialize(request));
        }

        private static string ExecuteTest(string requestJson, bool pretty)
        {
            if (string.IsNullOrWhiteSpace(requestJson))
                requestJson = SimpleJsonHelper.Serialize(new Dictionary<string, object>
                {
                    ["action"] = "status",
                    ["pretty"] = pretty
                });

            return ExecuteDebugAI(requestJson);
        }

        private static string ExecuteDebugAI(string requestJson)
        {
            var type = UnityAssemblyUtility.GetLoadedAssemblies()
                .Where(assembly => !assembly.IsDynamic)
                .Select(assembly => assembly.GetType("PMR.Editor.PMR_DebugAI", false))
                .FirstOrDefault(candidate => candidate != null);
            var method = type?.GetMethod("Execute", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(string) }, null);
            if (method == null)
                return SimpleJsonHelper.Serialize(Response.Error("PMR_DEBUGGER_UNAVAILABLE",
                    new { message = "PMR.Editor.PMR_DebugAI is not loaded. Check that the PMR Framework Editor assembly compiled." }));

            try
            {
                return method.Invoke(null, new object[] { requestJson }) as string ??
                    SimpleJsonHelper.Serialize(Response.Error("PMR_DEBUGGER_EMPTY_RESPONSE"));
            }
            catch (TargetInvocationException exception)
            {
                var inner = exception.InnerException ?? exception;
                return SimpleJsonHelper.Serialize(Response.Error("PMR_DEBUGGER_FAILED",
                    new { message = inner.Message }));
            }
            catch (Exception exception)
            {
                return SimpleJsonHelper.Serialize(Response.Error("PMR_DEBUGGER_FAILED",
                    new { message = exception.Message }));
            }
        }
    }
}
