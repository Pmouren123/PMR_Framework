using System;
using System.Collections.Generic;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    [Serializable]
    public sealed class PMR_DebugAIRequest
    {
        public string protocol;
        public string action;
        public string scope;
        public string scene;
        public string query;
        public string id;
        public bool includeState;
        public bool registeredOnly;
        public bool pretty;
        public int limit;
    }

    [Serializable]
    public sealed class PMR_DebugAIResponse
    {
        public string protocol = PMR_DebugAI.Protocol;
        public string protocolVersion = PMR_DebugAI.ProtocolVersion;
        public string action;
        public bool ok;
        public string code;
        public string message;
        public bool isPlaying;
        public bool isPaused;
        public bool isCompiling;
        public bool frameworkInitialized;
        public bool frameworkReady;
        public bool eventStatsEnabled;
        public bool asyncInitializing;
        public float asyncInitProgress;
        public int systemCount;
        public int eventCount;
        public int modelCount;
        public int uniqueModelCount;
        public int truncated;
        public List<string> supportedActions = new List<string>();
        public List<string> sceneKeys = new List<string>();
        public List<PMR_DebugSystemItem> systems = new List<PMR_DebugSystemItem>();
        public List<PMR_DebugEventItem> events = new List<PMR_DebugEventItem>();
        public List<PMR_DebugModelItem> models = new List<PMR_DebugModelItem>();
    }

    [Serializable]
    public sealed class PMR_DebugSystemItem
    {
        public string id;
        public string typeName;
        public string alias;
        public List<string> tags = new List<string>();
        public string fullName;
        public string assembly;
        public string scope;
        public string sceneName;
        public string declaredScope;
        public int declaredPriority;
        public bool hasDeclaredScopeAttribute;
        public int priority;
        public bool registered;
        public bool initialized;
        public bool present;
        public string gameObjectName;
        public string gameObjectScene;
        public string instanceId;
        public bool activeInHierarchy;
        public bool tickUpdate;
        public bool tickLateUpdate;
        public bool tickFixedUpdate;
        public bool asyncInit;
        public int commandCount;
        public List<string> commands = new List<string>();
        public string scriptPath;
        public List<PMR_DebugFieldItem> fields = new List<PMR_DebugFieldItem>();
    }

    [Serializable]
    public sealed class PMR_DebugEventItem
    {
        public string scope;
        public string sceneName;
        public string id;
        public string center;
        public string fieldName;
        public bool isGeneric;
        public string payloadType;
        public bool present;
        public int subscriberCount;
        public int invokeCount;
        public List<PMR_DebugEventCallerItem> callers = new List<PMR_DebugEventCallerItem>();
        public List<PMR_DebugSubscriberItem> subscribers = new List<PMR_DebugSubscriberItem>();
    }

    [Serializable]
    public sealed class PMR_DebugEventCallerItem
    {
        public string methodName;
        public string sourceFile;
        public int sourceLine;
        public int invokeCount;
        public string lastInvocationUtc;
    }

    [Serializable]
    public sealed class PMR_DebugSubscriberItem
    {
        public string methodName;
        public string target;
        public int remainingInvocations;
    }

    [Serializable]
    public sealed class PMR_DebugModelItem
    {
        public string id;
        public string typeName;
        public string alias;
        public List<string> tags = new List<string>();
        public string fullName;
        public string assembly;
        public string scope;
        public string sceneName;
        public string declaredOwner;
        public bool present;
        public bool initialized;
        public int dataCount;
        public string scriptPath;
        public List<PMR_DebugFieldItem> fields = new List<PMR_DebugFieldItem>();
        public List<PMR_DebugFieldItem> properties = new List<PMR_DebugFieldItem>();
        public List<PMR_DebugFieldItem> data = new List<PMR_DebugFieldItem>();
    }

    [Serializable]
    public sealed class PMR_DebugFieldItem
    {
        public string name;
        public string type;
        public string value;
    }

    /// <summary>Structured read-only bridge for AI inspection of Systems, events, and Models.</summary>
    public static class PMR_DebugAI
    {
        public const string Protocol = "com.pmr.framework.debug-ai";
        public const string ProtocolVersion = "1.0.0";

        private static readonly string[] Actions =
        {
            "status", "snapshot",
            "list_systems", "get_system",
            "list_events", "get_event",
            "list_models", "get_model"
        };

        public static string Execute(string requestJson)
        {
            PMR_DebugAIRequest request;
            try
            {
                if (string.IsNullOrWhiteSpace(requestJson))
                    return Serialize(Error(string.Empty, "invalid_request", "Request JSON is empty."), false);

                request = JsonUtility.FromJson<PMR_DebugAIRequest>(requestJson);
                if (request == null)
                    return Serialize(Error(string.Empty, "invalid_request", "Request JSON is invalid."), false);
            }
            catch (Exception exception)
            {
                return Serialize(Error(string.Empty, "invalid_json", exception.Message), false);
            }

            string action = Normalize(request.action);
            try
            {
                if (!string.IsNullOrWhiteSpace(request.protocol) &&
                    !string.Equals(request.protocol, Protocol, StringComparison.OrdinalIgnoreCase))
                {
                    return Serialize(Error(action, "unsupported_protocol",
                        "Expected protocol '" + Protocol + "'."), request.pretty);
                }

                PMR_DebugAIResponse response;
                switch (action)
                {
                    case "status":
                        response = Status();
                        break;
                    case "snapshot":
                        response = Snapshot(request);
                        break;
                    case "list_systems":
                        response = ListSystems(request);
                        break;
                    case "get_system":
                        response = GetSystem(request);
                        break;
                    case "list_events":
                        response = ListEvents(request);
                        break;
                    case "get_event":
                        response = GetEvent(request);
                        break;
                    case "list_models":
                        response = ListModels(request);
                        break;
                    case "get_model":
                        response = GetModel(request);
                        break;
                    default:
                        response = Error(action, "unsupported_action",
                            "Supported actions: " + string.Join(", ", Actions) + ".");
                        break;
                }

                return Serialize(response, request.pretty);
            }
            catch (Exception exception)
            {
                return Serialize(Error(action, "operation_failed", exception.Message), request.pretty);
            }
        }

        private static PMR_DebugAIResponse Status()
        {
            PMR_DebugAIResponse response = Success("status", "Debug inspector is available.");
            FillRuntime(response);
            response.eventCount = PMR_DebugInspector.CollectEvents(
                null, false, PMR_DebugInspector.MaxLimit).Count;
            response.supportedActions.AddRange(Actions);
            return response;
        }

        private static PMR_DebugAIResponse Snapshot(PMR_DebugAIRequest request)
        {
            if (!TryNormalizeScope(request, out string scope, out PMR_DebugAIResponse error))
                return error;

            int limit = PMR_DebugInspector.ClampLimit(request.limit);
            var response = Success("snapshot", string.Empty);
            FillRuntime(response);
            response.systems.AddRange(PMR_DebugInspector.CollectSystems(
                scope, request.scene, request.query, request.includeState, request.registeredOnly, limit));
            response.events.AddRange(PMR_DebugInspector.CollectEvents(
                request.query, request.includeState, limit, scope, request.scene));
            response.models.AddRange(PMR_DebugInspector.CollectModels(
                scope, request.scene, request.query, request.includeState, request.registeredOnly, limit));
            response.eventCount = response.events.Count;
            response.truncated = CountTruncated(response.systems.Count, response.events.Count, response.models.Count, limit);
            response.message = "Snapshot systems=" + response.systems.Count +
                               " events=" + response.events.Count +
                               " models=" + response.models.Count + ".";
            return response;
        }

        private static PMR_DebugAIResponse ListSystems(PMR_DebugAIRequest request)
        {
            if (!TryNormalizeScope(request, out string scope, out PMR_DebugAIResponse error))
                return error;

            int limit = PMR_DebugInspector.ClampLimit(request.limit);
            List<PMR_DebugSystemItem> items = PMR_DebugInspector.CollectSystems(
                scope, request.scene, request.query, request.includeState, request.registeredOnly, limit);
            PMR_DebugAIResponse response = Success("list_systems", "Found " + items.Count + " system records.");
            FillRuntime(response);
            response.systems.AddRange(items);
            response.truncated = items.Count >= limit ? 1 : 0;
            return response;
        }

        private static PMR_DebugAIResponse GetSystem(PMR_DebugAIRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.id))
                return Error("get_system", "id_required", "An exact system id, type name, or full name is required.");

            List<PMR_DebugSystemItem> items = PMR_DebugInspector.CollectSystems(
                "all", null, null, true, false, PMR_DebugInspector.MaxLimit);
            return FinishGet("get_system", FilterById(items, request.id, item => new[]
            {
                item.id, item.typeName, item.fullName, item.alias
            }));
        }

        private static PMR_DebugAIResponse ListEvents(PMR_DebugAIRequest request)
        {
            if (!TryNormalizeScope(request, out string scope, out PMR_DebugAIResponse error)) return error;
            int limit = PMR_DebugInspector.ClampLimit(request.limit);
            List<PMR_DebugEventItem> items = PMR_DebugInspector.CollectEvents(
                request.query, request.includeState, limit, scope, request.scene);
            PMR_DebugAIResponse response = Success("list_events", "Found " + items.Count + " event records.");
            FillRuntime(response);
            response.events.AddRange(items);
            response.eventCount = items.Count;
            response.truncated = items.Count >= limit ? 1 : 0;
            return response;
        }

        private static PMR_DebugAIResponse GetEvent(PMR_DebugAIRequest request)
        {
            if (!TryNormalizeScope(request, out string scope, out PMR_DebugAIResponse error)) return error;
            if (string.IsNullOrWhiteSpace(request.id))
                return Error("get_event", "id_required",
                    "An exact event id, field name, or center.field is required.");

            List<PMR_DebugEventItem> items = PMR_DebugInspector.CollectEvents(
                null, true, PMR_DebugInspector.MaxLimit, scope, request.scene);
            return FinishGet("get_event", FilterById(items, request.id, item => new[]
            {
                item.id, item.fieldName, item.center + "." + item.fieldName
            }));
        }

        private static PMR_DebugAIResponse ListModels(PMR_DebugAIRequest request)
        {
            if (!TryNormalizeScope(request, out string scope, out PMR_DebugAIResponse error))
                return error;

            int limit = PMR_DebugInspector.ClampLimit(request.limit);
            List<PMR_DebugModelItem> items = PMR_DebugInspector.CollectModels(
                scope, request.scene, request.query, request.includeState, request.registeredOnly, limit);
            PMR_DebugAIResponse response = Success("list_models", "Found " + items.Count + " model records.");
            FillRuntime(response);
            response.models.AddRange(items);
            response.truncated = items.Count >= limit ? 1 : 0;
            return response;
        }

        private static PMR_DebugAIResponse GetModel(PMR_DebugAIRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.id))
                return Error("get_model", "id_required", "An exact model id, type name, or full name is required.");

            List<PMR_DebugModelItem> items = PMR_DebugInspector.CollectModels(
                "all", null, null, true, true, PMR_DebugInspector.MaxLimit, request.id);
            return FinishGet("get_model", FilterById(items, request.id, item => new[]
            {
                item.id, item.typeName, item.fullName, item.alias
            }));
        }

        private static PMR_DebugAIResponse FinishGet<T>(string action, List<T> matches)
        {
            PMR_DebugAIResponse response = Success(action, string.Empty);
            FillRuntime(response);

            if (typeof(T) == typeof(PMR_DebugSystemItem))
            {
                for (int i = 0; i < matches.Count; i++)
                    response.systems.Add((PMR_DebugSystemItem)(object)matches[i]);
            }
            else if (typeof(T) == typeof(PMR_DebugEventItem))
            {
                for (int i = 0; i < matches.Count; i++)
                    response.events.Add((PMR_DebugEventItem)(object)matches[i]);
            }
            else
            {
                for (int i = 0; i < matches.Count; i++)
                    response.models.Add((PMR_DebugModelItem)(object)matches[i]);
            }

            response.eventCount = response.events.Count;
            if (matches.Count == 0)
            {
                response.ok = false;
                response.code = "not_found";
                response.message = "No record matches the exact id.";
                return response;
            }

            if (matches.Count > 1)
            {
                response.ok = false;
                response.code = "ambiguous";
                response.message = "More than one record matches the exact id.";
                return response;
            }

            response.message = "Found 1 exact match.";
            return response;
        }

        private static List<T> FilterById<T>(List<T> items, string id, Func<T, string[]> identities)
        {
            var matches = new List<T>();
            for (int i = 0; i < items.Count; i++)
            {
                if (PMR_DebugInspector.MatchesId(id, identities(items[i])))
                    matches.Add(items[i]);
            }

            return matches;
        }

        private static bool TryNormalizeScope(
            PMR_DebugAIRequest request, out string scope, out PMR_DebugAIResponse error)
        {
            scope = PMR_DebugInspector.NormalizeScope(request.scope);
            if (scope == null)
            {
                error = Error(Normalize(request.action), "invalid_scope", "Scope must be all, global, or scene.");
                return false;
            }

            error = null;
            return true;
        }

        private static void FillRuntime(PMR_DebugAIResponse response)
        {
            PMR_Framework framework = PMR_DebugInspector.FindFramework();
            PMR_SystemMgr systemMgr = framework != null ? framework.SystemMgr : null;
            PMR_ModelMgr modelMgr = framework != null ? framework.ModelMgr : null;

            response.isPlaying = Application.isPlaying;
            response.isPaused = EditorApplication.isPaused;
            response.isCompiling = EditorApplication.isCompiling;
            response.frameworkInitialized = framework != null && framework.IsInitialized;
            response.frameworkReady = MainFrameWork.Current != null && MainFrameWork.Current.IsReady;
            response.eventStatsEnabled = PMR_EventStats.Enabled;
            response.asyncInitializing = framework != null && framework.Scheduler != null && framework.Scheduler.IsAsyncInitializing;
            response.asyncInitProgress = framework != null && framework.Scheduler != null ? framework.Scheduler.AsyncInitProgress : 0f;
            response.systemCount = systemMgr != null ? systemMgr.Count : 0;
            response.modelCount = modelMgr != null ? modelMgr.Count : 0;
            response.uniqueModelCount = modelMgr != null ? modelMgr.UniqueCount : 0;
            response.sceneKeys.AddRange(PMR_DebugInspector.CollectSceneKeys());
        }

        private static int CountTruncated(int systems, int events, int models, int limit)
        {
            int truncated = 0;
            if (systems >= limit) truncated++;
            if (events >= limit) truncated++;
            if (models >= limit) truncated++;
            return truncated;
        }

        private static string Normalize(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToLowerInvariant();
        }

        private static PMR_DebugAIResponse Success(string action, string message)
        {
            return new PMR_DebugAIResponse
            {
                action = action ?? string.Empty,
                ok = true,
                code = "ok",
                message = message ?? string.Empty
            };
        }

        private static PMR_DebugAIResponse Error(string action, string code, string message)
        {
            return new PMR_DebugAIResponse
            {
                action = action ?? string.Empty,
                ok = false,
                code = code ?? "error",
                message = message ?? string.Empty
            };
        }

        private static string Serialize(PMR_DebugAIResponse response, bool pretty)
        {
            return JsonUtility.ToJson(response ?? Error(string.Empty, "error", "Unknown error."), pretty);
        }
    }
}
