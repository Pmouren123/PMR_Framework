using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    [Serializable]
    public sealed class PMR_CLICommandRecord
    {
        public string name, hint, description, commandType, hostId, scene, tag;
        public string alias;
        public string[] tags;
        public string[] aliases, hostTypes;
        public bool available, requiresAuthority;
    }

    [Serializable]
    public sealed class PMR_CLIResponse
    {
        public bool success;
        public string code, message;
        public PMR_CLIResponseData data = new PMR_CLIResponseData();
    }

    [Serializable]
    public sealed class PMR_CLILogRecord
    {
        public string level, message;
    }

    [Serializable]
    public sealed class PMR_CLIResponseData
    {
        public bool isPlaying, runtimeReady, authorityEnabled, busy;
        public int undoCount;
        public string nextUndo;
        public string requestId;
        public bool completed, hasBusinessResult, businessSucceeded;
        public List<PMR_CLICommandRecord> commands = new List<PMR_CLICommandRecord>();
        public string[] output = Array.Empty<string>();
        public List<PMR_CLILogRecord> logs = new List<PMR_CLILogRecord>();
        public string[] suggestions = Array.Empty<string>();
    }

    /// <summary>Structured editor-side CLI API shared by MCP and other editor integrations.</summary>
    [InitializeOnLoad]
    public static class PMR_CLIBridge
    {
        private sealed class Operation
        {
            internal string Input;
            internal CliExecutionResult Result;
        }
        private static readonly CLIEditorCore core = CLIEditorCore.Shared;
        private static readonly Dictionary<string, Operation> operations = new Dictionary<string, Operation>(StringComparer.Ordinal);
        private static readonly Queue<string> operationOrder = new Queue<string>();


        public static string Execute(string action = "status", string command = "", string requestId = "",
            string query = "", int limit = 50)
        {
            try
            {
                core.Refresh();
                limit = Mathf.Clamp(limit, 1, 200);
                action = (action ?? "status").Trim().ToLowerInvariant();
                switch (action)
                {
                    case "status": return Reply(true, "OK", "PMR CLI bridge ready.");
                    case "list":
                    {
                        var response = NewResponse(true, "OK", "CLI commands with ready hosts.");
                        foreach (var info in core.GetCatalog().Where(info => string.IsNullOrWhiteSpace(query) ||
                            (info.Name + " " + info.Usage + " " + PMR_RegistrationMetadata.Get(info.CommandType).Alias + " " + string.Join(" ", PMR_RegistrationMetadata.Get(info.CommandType).Tags) + " " +
                             string.Join(" ", info.Aliases) + " " + info.CommandType.FullName).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).Take(limit))
                            response.data.commands.Add(new PMR_CLICommandRecord
                            {
                                name = info.Name, hint = info.Arguments, description = info.Description,
                                tag = info.Tag,
                                alias = PMR_RegistrationMetadata.Get(info.CommandType).Alias, tags = PMR_RegistrationMetadata.Get(info.CommandType).Tags,
                                commandType = info.CommandType.FullName, aliases = info.Aliases,
                                hostTypes = info.HostTypes.Select(type => type.FullName).ToArray(),
                                available = core.Session != null && info.Command != null,
                                requiresAuthority = info.RequiresAuthority,
                                hostId = info.Host != null ? PMR_DebugPanelUtility.GetObjectId(info.Host) : "",
                                scene = info.Host != null ? info.Host.gameObject.scene.name : ""
                            });
                        return JsonUtility.ToJson(response);
                    }
                    case "execute":
                    case "undo":
                        if (action == "undo" && !string.IsNullOrWhiteSpace(command))
                            return Reply(false, "INVALID_ARGUMENT", "Undo only reverses the latest command; omit command.");
                        return Dispatch(action == "undo" ? "/undo" : command, requestId);
                    case "result":
                        return operations.TryGetValue(requestId ?? "", out var operation)
                            ? OperationReply(requestId, operation.Result) : Reply(false, "RESULT_NOT_FOUND", "Unknown request id; results expire on domain reload or cache eviction.");
                    case "history":
                    {
                        var response = NewResponse(true, "OK", "CLI output history.");
                        response.data.output = core.Session?.History.Skip(Math.Max(0, core.Session.History.Count - limit)).ToArray() ?? Array.Empty<string>();
                        if (core.Session != null)
                            response.data.logs = core.Session.Logs.Skip(Math.Max(0, core.Session.Logs.Count - limit))
                                .Select(log => new PMR_CLILogRecord { level = log.Level.ToString(), message = log.Message }).ToList();
                        return JsonUtility.ToJson(response);
                    }
                    case "suggest":
                    {
                        var response = NewResponse(true, "OK", "CLI completion.");
                        response.data.suggestions = core.Session?.Suggestions(command).Take(limit).ToArray() ?? Array.Empty<string>();
                        return JsonUtility.ToJson(response);
                    }
                    case "reset":
                        if (core.Session == null) return Reply(false, "RUNTIME_UNAVAILABLE", "Enter Play Mode and wait for the framework.");
                        core.Session.Reset();
                        return Reply(true, "RESET", "CLI session authorization and local command history reset.");
                    default: return Reply(false, "UNKNOWN_ACTION", "Use status, list, execute, undo, result, history, suggest or reset.");
                }
            }
            catch (Exception error) { return Reply(false, "BRIDGE_FAILED", error.Message); }
        }

        private static string Dispatch(string input, string requestId)
        {
            if (!string.IsNullOrWhiteSpace(requestId) && operations.TryGetValue(requestId, out var cached))
                return cached.Input == input ? OperationReply(requestId, cached.Result) :
                    Reply(false, "REQUEST_ID_CONFLICT", "A different command already uses this request id.");
            if (core.Session == null) return Reply(false, "RUNTIME_UNAVAILABLE", "Enter Play Mode and wait for the framework.");
            var result = core.Session.Dispatch(input);
            string id = string.IsNullOrWhiteSpace(requestId) ? result.Id : requestId;
            operations.Add(id, new Operation { Input = input, Result = result });
            operationOrder.Enqueue(id);
            // Retain a bounded number of completed operations. A running operation is not evicted.
            int attempts = operationOrder.Count;
            while (operations.Count > 128 && attempts-- > 0)
            {
                string oldest = operationOrder.Dequeue();
                if (operations[oldest].Result.Completed) operations.Remove(oldest);
                else operationOrder.Enqueue(oldest);
            }
            return OperationReply(id, result);
        }

        private static string OperationReply(string id, CliExecutionResult result)
        {
            var response = NewResponse(!result.Completed || result.Succeeded, result.Code, result.Message);
            response.data.requestId = id;
            response.data.completed = result.Completed;
            response.data.hasBusinessResult = result.HasBusinessResult;
            response.data.businessSucceeded = result.BusinessSucceeded;
            return JsonUtility.ToJson(response);
        }

        private static PMR_CLIResponse NewResponse(bool success, string code, string message)
        {
            var response = new PMR_CLIResponse { success = success, code = code, message = message };
            response.data.isPlaying = Application.isPlaying;
            response.data.runtimeReady = core.Session != null;
            response.data.authorityEnabled = core.Session?.AuthorityEnabled ?? false;
            response.data.busy = core.Session?.Busy ?? false;
            response.data.undoCount = core.Session?.UndoCount ?? 0;
            response.data.nextUndo = core.Session?.NextUndo ?? string.Empty;
            return response;
        }

        private static string Reply(bool success, string code, string message) => JsonUtility.ToJson(NewResponse(success, code, message));
    }
}
