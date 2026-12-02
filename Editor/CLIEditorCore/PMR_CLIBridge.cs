using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    [Serializable]
    public sealed class PMR_CLICommandRecord
    {
        public string name, hint, description, commandType, hostId, scene, tag, group;
        public string alias;
        public string[] tags;
        public string[] aliases, hostTypes;
        public bool available, requiresAuthority, supportsPathMapping;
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
    public sealed class PMR_CLIPathMappingRecord
    {
        public string alias, path;
    }

    [Serializable]
    public sealed class PMR_CLIPathMappingConfigRecord
    {
        public string command, commandType, assetPath, revision;
        public bool exists;
        public List<PMR_CLIPathMappingRecord> mappings = new List<PMR_CLIPathMappingRecord>();
    }

    [Serializable]
    public sealed class PMR_CLIResponseData
    {
        public bool isPlaying, runtimeReady, editorReady, authorityEnabled, busy;
        public int undoCount;
        public string nextUndo;
        public string requestId;
        public bool completed, hasBusinessResult, businessSucceeded;
        public List<PMR_CLICommandRecord> commands = new List<PMR_CLICommandRecord>();
        public string[] output = Array.Empty<string>();
        public List<PMR_CLILogRecord> logs = new List<PMR_CLILogRecord>();
        public string[] suggestions = Array.Empty<string>();
        public List<PMR_CLIPathMappingConfigRecord> pathMappingConfigs = new List<PMR_CLIPathMappingConfigRecord>();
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
            string query = "", int limit = 50, string mappingAlias = "", string mappingPath = "", string expectedRevision = "")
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
                        var response = NewResponse(true, "OK", "Editor commands and CLI commands with ready hosts.");
                        foreach (var info in core.GetCatalog().Where(info => string.IsNullOrWhiteSpace(query) ||
                            (info.Name + " " + info.Usage + " " + info.Tag + " " + GetGroup(info) + " " + PMR_RegistrationMetadata.Get(info.CommandType).Alias + " " + string.Join(" ", PMR_RegistrationMetadata.Get(info.CommandType).Tags) + " " +
                             string.Join(" ", info.Aliases) + " " + info.CommandType.FullName).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).Take(limit))
                            response.data.commands.Add(new PMR_CLICommandRecord
                            {
                                name = info.Name, hint = info.Arguments, description = info.Description,
                                tag = info.Tag,
                                group = GetGroup(info),
                                alias = PMR_RegistrationMetadata.Get(info.CommandType).Alias, tags = PMR_RegistrationMetadata.Get(info.CommandType).Tags,
                                commandType = info.CommandType.FullName, aliases = info.Aliases,
                                hostTypes = info.HostTypes.Select(type => type.FullName).ToArray(),
                                available = core.Session != null && !core.Session.IsDisposed && info.Command != null,
                                requiresAuthority = info.RequiresAuthority,
                                supportsPathMapping = EditorCommandPathMappingStore.IsEnabled(info.CommandType),
                                hostId = info.Host != null ? PMR_DebugPanelUtility.GetObjectId(info.Host) : "",
                                scene = info.Host != null ? info.Host.gameObject.scene.name : ""
                            });
                        foreach (var info in core.GetCatalog().Where(info => EditorCommandPathMappingStore.IsEnabled(info.CommandType) &&
                            response.data.commands.Any(record => record.commandType == info.CommandType.FullName)))
                            response.data.pathMappingConfigs.Add(MappingRecord(info));
                        return JsonUtility.ToJson(response);
                    }
                    case "mapping_get":
                    case "mapping_set":
                    case "mapping_remove":
                        return MappingAction(action, command, mappingAlias, mappingPath, expectedRevision);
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
                    default: return Reply(false, "UNKNOWN_ACTION", "Use status, list, execute, undo, result, history, suggest, reset, mapping_get, mapping_set or mapping_remove.");
                }
            }
            catch (Exception error) { return Reply(false, "BRIDGE_FAILED", error.Message); }
        }

        private static PMR_CLIPathMappingConfigRecord MappingRecord(CliCommandInfo info)
        {
            var config = EditorCommandPathMappingStore.Load(info.CommandType);
            var record = new PMR_CLIPathMappingConfigRecord
            {
                command = info.Name, commandType = info.CommandType.FullName,
                assetPath = EditorCommandPathMappingStore.GetAssetPath(info.CommandType), exists = config != null
            };
            if (config != null) record.mappings = config.Mappings.Select(mapping => mapping == null ? null :
                new PMR_CLIPathMappingRecord { alias = mapping.Alias, path = mapping.Path }).ToList();
            // Hash the persisted mapping content, so manual edits invalidate an AI's earlier snapshot.
            using (var sha = SHA256.Create())
                record.revision = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(JsonUtility.ToJson(record)))).Replace("-", "").ToLowerInvariant();
            return record;
        }

        private static string MappingAction(string action, string command, string alias, string path, string expectedRevision)
        {
            try
            {
                string name = (command ?? "").Trim().TrimStart('/');
                if (name.Length == 0) return Reply(false, "INVALID_ARGUMENT", "Specify the EditorCommand name in command.");
                var matches = core.GetCatalog().Where(info => string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(info.CommandType.FullName, name, StringComparison.Ordinal)).ToArray();
                if (matches.Length == 0) return Reply(false, "UNKNOWN_COMMAND", "No command matches the supplied name.");
                if (matches.Length > 1) return Reply(false, "AMBIGUOUS_COMMAND", "Specify an unambiguous command type.");
                var info = matches[0];
                if (!EditorCommandPathMappingStore.IsEnabled(info.CommandType))
                    return Reply(false, "PATH_MAPPING_UNSUPPORTED", "The EditorCommand does not declare path mapping support.");
                var current = MappingRecord(info);
                if (action != "mapping_get" && !string.IsNullOrEmpty(expectedRevision) && expectedRevision != current.revision)
                {
                    var conflict = NewResponse(false, "MAPPING_CONFLICT", "Mappings changed. Read the current config and merge before retrying.");
                    conflict.data.pathMappingConfigs.Add(current);
                    return JsonUtility.ToJson(conflict);
                }
                if (action == "mapping_set") EditorCommandPathMappingStore.SetMapping(info.CommandType, alias, path);
                else if (action == "mapping_remove") EditorCommandPathMappingStore.RemoveMapping(info.CommandType, alias);
                var response = NewResponse(true, "OK", action == "mapping_get" ? "EditorCommand path mappings." : "Path mapping saved; other aliases are preserved. Use Unity Edit/Undo to reverse edits.");
                response.data.pathMappingConfigs.Add(action == "mapping_get" ? current : MappingRecord(info));
                return JsonUtility.ToJson(response);
            }
            catch (ArgumentException error) { return Reply(false, "INVALID_ARGUMENT", error.Message); }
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
            response.data.runtimeReady = core.RuntimeReady;
            response.data.editorReady = core.Session != null && !core.Session.IsDisposed;
            response.data.authorityEnabled = core.Session?.AuthorityEnabled ?? false;
            response.data.busy = core.Session?.Busy ?? false;
            response.data.undoCount = core.Session?.UndoCount ?? 0;
            response.data.nextUndo = core.Session?.NextUndo ?? string.Empty;
            return response;
        }

        private static string GetGroup(CliCommandInfo info) => info.Command is EditorCommand ? "EditorCommand" :
            info.Command is CliInputCommand ? "BuiltIn" : "CLICommand";

        private static string Reply(bool success, string code, string message) => JsonUtility.ToJson(NewResponse(success, code, message));
    }
}
