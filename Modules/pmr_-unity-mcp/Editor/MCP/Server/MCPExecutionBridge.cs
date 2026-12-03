// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using PMR.UnityMCP.Editor.Settings;
using PMR.UnityMCP.Editor.State;
using PMR.UnityMCP.Editor.Threading;
using PMR.UnityMCP.Editor.Tools;
using PMR.UnityMCP.Editor.Tools.Builtins;
using PMR.UnityMCP.Editor.Tools.Helpers;
using UnityEngine;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    /// <summary>
    /// Bridges MCP tool calls to PMR's FunctionInvokerController.
    /// Handles thread marshalling and approval workflow.
    /// </summary>
    internal class MCPExecutionBridge
    {
        private readonly IEditorThreadHelper _threadHelper;
        private readonly ISettingsController _settings;
        private readonly IStateController _stateController;
        private readonly FunctionInvokerController _invoker;
        private readonly MCPInteractionLog _interactionLog;
        internal static readonly AsyncLocal<CancellationToken> RequestCancellation = new AsyncLocal<CancellationToken>();
        private static readonly HashSet<string> ConcurrentQueries = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "get_editor_state", "get_compilation_errors", "get_console_logs",
            "get_reload_recovery_status", "get_hierarchy", "get_scene_info",
            "get_selection", "get_prefab_stage", "get_build_settings",
            "get_tags", "get_layers", "get_execute_code_history"
        };

        public MCPExecutionBridge(
            IEditorThreadHelper threadHelper,
            ISettingsController settings,
            IStateController stateController,
            FunctionInvokerController invoker,
            MCPInteractionLog interactionLog)
        {
            _threadHelper = threadHelper ?? throw new ArgumentNullException(nameof(threadHelper));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _stateController = stateController ?? throw new ArgumentNullException(nameof(stateController));
            _invoker = invoker ?? throw new ArgumentNullException(nameof(invoker));
            _interactionLog = interactionLog;
        }

        public async Task<string> ExecuteToolAsync(
            string toolName,
            Dictionary<string, object> arguments,
            CancellationToken ct)
        {
            // Queue request data, never resolve a Unity object on a transport thread.
            // A deep JSON snapshot also isolates nested parameters owned by each caller.
            arguments = arguments == null ? new Dictionary<string, object>() :
                SimpleJsonHelper.Deserialize(SimpleJsonHelper.Serialize(arguments)) as Dictionary<string, object>
                ?? new Dictionary<string, object>();
            string requestedGroup = MCPToolGroups.IsGroup(toolName) ? toolName : null;
            if (requestedGroup != null)
            {
                if (!MCPToolGroups.TryUnwrap(arguments, out var operation, out var operationArguments))
                    return ToolResultFormatter.Error("ACTION_REQUIRED", new { tool = requestedGroup });
                toolName = operation;
                arguments = operationArguments;
            }
            var started = 0;
            async Task<string> Execute(bool persistReload, bool logInteraction)
            {
                ct.ThrowIfCancellationRequested();
                Interlocked.Exchange(ref started, 1);
                return await ExecuteCoreAsync(toolName, arguments, persistReload, logInteraction, ct, requestedGroup);
            }

            try
            {
                ct.ThrowIfCancellationRequested();
                if (MCPRequestHandler.IsHttpThreadTool(toolName))
                {
                    if (requestedGroup == null && string.Equals(toolName, MCPRequestHandler.TestConnectionToolName, StringComparison.OrdinalIgnoreCase))
                    {
                        var raw = EditorStateFunctions.TestConnection();
                        return raw as string ?? SimpleJsonHelper.Serialize(raw);
                    }

                    return await Execute(persistReload: false, logInteraction: false);
                }

                // Only synchronous, explicitly read-only methods may bypass the exclusive
                // async queue. They still execute on Unity's main thread. In particular,
                // request_recompile and wait_for_compilation are NOT concurrent queries.
                if (IsConcurrentQuery(toolName))
                    return await _threadHelper.ExecuteOnEditorThreadAsync(
                        () => Execute(persistReload: false, logInteraction: true), ct).Unwrap();

                return await _threadHelper.ExecuteAsyncOnEditorThreadAsync(
                    () => Execute(persistReload: true, logInteraction: true), ct);
            }
            catch (OperationCanceledException)
            {
                var executionStarted = Volatile.Read(ref started) != 0;
                return ToolResultFormatter.Error(ct.IsCancellationRequested ? "REQUEST_CANCELLED" : "EDITOR_RELOADED", new
                {
                    tool = toolName,
                    execution_started = executionStarted,
                    outcome_unknown = executionStarted,
                    retry_safe = !executionStarted,
                    hint = executionStarted
                        ? "The request was interrupted after starting. Inspect current state before retrying; side effects may have occurred."
                        : "The queued request was cancelled before execution and made no changes."
                });
            }
        }

        internal static bool IsConcurrentQuery(string toolName)
        {
            if (string.IsNullOrEmpty(toolName) || !ConcurrentQueries.Contains(toolName))
                return false;
            var method = ToolRegistry.GetMethod(toolName);
            return method != null && ToolRegistry.IsReadOnly(method) &&
                   !typeof(Task).IsAssignableFrom(method.ReturnType);
        }

        private async Task<string> ExecuteCoreAsync(
            string toolName,
            Dictionary<string, object> arguments,
            bool persistReload,
            bool logInteraction,
            CancellationToken ct,
            string requestedGroup = null)
        {
            var trackReload = false;
            var previousCancellation = RequestCancellation.Value;
            RequestCancellation.Value = ct;
            try
            {
                ct.ThrowIfCancellationRequested();
                var functionCall = new FunctionCall
                {
                    Id = Guid.NewGuid().ToString(),
                    FunctionName = toolName
                };

                foreach (var kvp in arguments)
                    functionCall.Parameters[kvp.Key] = ConvertArgumentToString(kvp.Value);

                ToolRegistry.ManualTools.TryGetValue(toolName, out var manualTool);
                var method = ToolRegistry.GetMethod(toolName);
                if (requestedGroup != null)
                {
                    string validationError = MCPToolGroups.Validate(requestedGroup, toolName, method, arguments);
                    if (validationError != null)
                        return ToolResultFormatter.Error(validationError, new { tool = requestedGroup, action = toolName });
                }
                if (method == null && manualTool == null)
                {
                    var error = ToolResultFormatter.Error("UNKNOWN_TOOL", new { tool = toolName });
                    if (logInteraction)
                        _interactionLog?.Add(toolName, MCPToolCallStatus.Error, error);
                    return error;
                }

                var profile = MCPToolExportPolicy.Parse(_settings.MCPToolExportProfile);
                if (!MCPToolExportPolicy.IsToolAllowed(
                        toolName,
                        profile,
                        _settings.MCPCoreToolsConfigured,
                        _settings.MCPCoreTools,
                        _settings.MCPFullToolsConfigured,
                        _settings.MCPFullTools))
                {
                    var error = ToolResultFormatter.Error("TOOL_NOT_EXPOSED", new
                    {
                        tool = toolName,
                        profile = MCPToolExportPolicy.ToSettingValue(profile)
                    });
                    if (logInteraction)
                        _interactionLog?.Add(toolName, MCPToolCallStatus.Error, error);
                    return error;
                }

                functionCall.IsReadOnly = ToolRegistry.IsReadOnly(method);
                trackReload = persistReload;

                if (trackReload)
                {
                    DomainReloadHandler.ResetResumeCounter();
                    _stateController.SetState(PMRState.ExecutingFunction);
                    DomainReloadHandler.SavePendingFunction(functionCall);
                }

                PluginDebugLogger.Log($"[PMR MCP Server] Executing tool: {toolName}");
                var result = await _invoker.InvokeAsync(functionCall);
                if (trackReload)
                    DomainReloadHandler.CompletePendingFunction(_stateController);

                if (!string.IsNullOrEmpty(functionCall.Error))
                {
                    var errMsg = ToolResultFormatter.Error("TOOL_ERROR",
                        new { tool = toolName, message = functionCall.Error });
                    if (logInteraction)
                        _interactionLog?.Add(toolName, MCPToolCallStatus.Error, errMsg);
                    return errMsg;
                }

                var resultText = result ?? "Completed successfully";
                if (logInteraction)
                {
                    _interactionLog?.Add(toolName,
                        ToolResultFormatter.IsError(resultText) ? MCPToolCallStatus.Error : MCPToolCallStatus.Success,
                        resultText);
                }
                return resultText;
            }
            catch (OperationCanceledException)
            {
                // Preserve pending recovery metadata when the AppDomain is unloading.
                // The caller reports interruption separately from tool failures.
                if (trackReload && !DomainReloadHandler.IsReloading)
                    DomainReloadHandler.CompletePendingFunction(_stateController);
                throw;
            }
            catch (Exception ex)
            {
                if (trackReload)
                {
                    DomainReloadHandler.ClearPendingFunction();
                    _stateController.ClearState();
                }
                var exError = ToolResultFormatter.Error("TOOL_EXCEPTION",
                    new { tool = toolName, message = ex.Message });
                Debug.LogError($"[PMR MCP Server] Error executing tool '{toolName}': {ex.Message}\n{ex.StackTrace}");
                if (logInteraction)
                    _interactionLog?.Add(toolName, MCPToolCallStatus.Error, exError);
                return exError;
            }
            finally
            {
                RequestCancellation.Value = previousCancellation;
            }
        }

        private string ConvertArgumentToString(object value)
        {
            if (value == null) return string.Empty;
            if (value is string strValue) return UnescapeXmlEntities(strValue);
            if (value is bool boolValue) return boolValue ? "true" : "false";
            if (value is int || value is long || value is float || value is double) return value.ToString();
            if (value is Dictionary<string, object> dict) return SimpleJsonHelper.Serialize(dict);
            if (value is System.Collections.IList list)
            {
                var items = new List<object>();
                foreach (var item in list) items.Add(item);
                return SimpleJsonHelper.Serialize(items);
            }
            return value.ToString();
        }

        private string UnescapeXmlEntities(string str)
        {
            if (string.IsNullOrEmpty(str)) return str;
            return str
                .Replace("&lt;", "<")
                .Replace("&gt;", ">")
                .Replace("&amp;", "&")
                .Replace("&quot;", "\"")
                .Replace("&apos;", "'");
        }
    }
}
