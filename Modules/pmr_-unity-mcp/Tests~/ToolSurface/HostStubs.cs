using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using PMR.UnityMCP.Editor.Settings;
using PMR.UnityMCP.Editor.State;
using PMR.UnityMCP.Editor.Threading;
using PMR.UnityMCP.Editor.Tools;

namespace UnityEditor
{
    public static class EditorApplication
    {
        public static bool isCompiling, isUpdating, isPlayingOrWillChangePlaymode;
    }
}
namespace UnityEngine
{
    public static class Debug
    {
        public static void LogError(object message) => throw new Exception(message.ToString());
        public static void LogWarning(object message) { }
    }
    public struct Vector2 { public Vector2(float x, float y) { } public static Vector2 zero => default; }
    public struct Vector3 { public Vector3(float x, float y, float z) { } public static Vector3 zero => default; }
    public struct Color { public Color(float r, float g, float b, float a) { } public static Color white => default; }
    public static class ColorUtility { public static bool TryParseHtmlString(string value, out Color color) { color = default; return false; } }
    public static class JsonUtility
    {
        public static string ToJson(object value) => System.Text.Json.JsonSerializer.Serialize(value,
            new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
    }
}
namespace PMR.Editor
{
    public sealed class PMR_ModulePackageAIRequest
    {
        public string action, id, scope, query, source, path, gitUrl, workspacePath;
        public bool confirm, overwrite;
    }
    public sealed class PMR_ModulePackageAIResponse
    {
        public string protocol = PMR_ModulePackageAI.Protocol;
        public string action, code, message;
        public bool ok;
    }
    public static class PMR_ModulePackageAI
    {
        public const string Protocol = "com.pmr.framework.package-ai";
        public static string LastRequest;
        public static string Execute(string request) { LastRequest = request; return request; }
    }
}
namespace PMR.UnityMCP.Editor.Services
{
    internal static class UnityAssemblyUtility
    {
        public static IEnumerable<Assembly> GetLoadedAssemblies() => new[] { typeof(UnityAssemblyUtility).Assembly };
    }
}
namespace PMR.UnityMCP.Editor.Settings
{
    internal static class PluginDebugLogger { public static void Log(string value) { } }
    internal sealed class TestSettings : ISettingsController
    {
        public bool MCPServerEnabled { get; set; }
        public int MCPServerPort { get; set; }
        public string MCPToolExportProfile { get; set; } = "full";
        public bool MCPCoreToolsConfigured { get; set; }
        public string[] MCPCoreTools { get; set; } = Array.Empty<string>();
        public bool MCPFullToolsConfigured { get; set; }
        public string[] MCPFullTools { get; set; } = Array.Empty<string>();
        public string MCPSelectedConfigTarget { get; set; }
        public bool ExecuteCodeSafetyChecksEnabled { get; set; }
        public bool ExecuteCodeStrictFilesystemSafetyEnabled { get; set; }
        public bool ExecuteCodeProjectNamespaceInjectionEnabled { get; set; }
        public bool PluginDebugLoggingEnabled { get; set; }
        public event Action OnSettingsChanged;
    }
}
namespace PMR.UnityMCP.Editor.State
{
    internal static class DomainReloadHandler
    {
        public static FunctionCall LastPending;
        public static bool IsReloading => false;
        public static void ResetResumeCounter() { }
        public static void SavePendingFunction(FunctionCall call) => LastPending = call;
        public static void CompletePendingFunction(IStateController state) { }
        public static void ClearPendingFunction() { }
    }
    internal sealed class TestState : IStateController
    {
        public PMRState CurrentState { get; private set; }
        public bool IsInitialized => true;
        public event Action<PMRState> OnStateChanged;
        public event Action OnCancelRequested;
        public void SetState(PMRState value) => CurrentState = value;
        public void ReturnToPreviousState() { }
        public void ClearState() { }
        public void RequestCancel() { }
    }
}
namespace PMR.UnityMCP.Editor.Threading
{
    internal sealed class TestThread : IEditorThreadHelper
    {
        public int Queries, Exclusive;
        public bool IsMainThread => true;
        public void Dispose() { }
        public Task ExecuteOnEditorThreadAsync(Action action, CancellationToken token = default) { action(); return Task.CompletedTask; }
        public Task<T> ExecuteOnEditorThreadAsync<T>(Func<T> action, CancellationToken token = default) { Queries++; return Task.FromResult(action()); }
        public Task<T> ExecuteAsyncOnEditorThreadAsync<T>(Func<Task<T>> action, CancellationToken token = default) { Exclusive++; return action(); }
    }
}
namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal enum MCPToolCallStatus { Success, Interrupted, Error }
    internal sealed class MCPInteractionLog { public void Add(string tool, MCPToolCallStatus status, string result) { } }
    internal static class MCPRequestHandler
    {
        public const string TestConnectionToolName = "test_connection";
        public static bool IsHttpThreadTool(string tool) => tool == TestConnectionToolName;
    }
}
namespace PMR.UnityMCP.Editor.Tools.Builtins
{
    [ToolProvider("GameObject")]
    internal static class ObjectFixtures
    {
        public static int Writes;
        [SceneEditingTool]
        public static string CreateGameObject([ToolParam("Name")] string name) { Writes++; return name; }
    }
    [ToolProvider("Hierarchy")]
    internal static class HierarchyFixtures
    {
        [ReadOnlyTool]
        public static string GetHierarchy() => "hierarchy";
    }
    [ToolProvider("EditorState")]
    internal static class EditorStateFunctions
    {
        [ReadOnlyTool]
        public static string GetEditorState() => "editor";
        [ReadOnlyTool]
        public static object TestConnection() => "connected";
    }
    [ToolProvider("Script")]
    internal static class ScriptFixtures
    {
        [SceneEditingTool]
        public static string ExecuteCode() => "code";
    }
}
namespace ThirdParty
{
    [ToolProvider("Scene")]
    internal static class ExternalFixtures { public static string ExternalTool() => "external"; }
}
