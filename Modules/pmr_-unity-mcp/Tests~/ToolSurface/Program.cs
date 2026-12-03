using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PMR.UnityMCP.Editor.MCP.Server;
using PMR.UnityMCP.Editor.Settings;
using PMR.UnityMCP.Editor.State;
using PMR.UnityMCP.Editor.Threading;
using PMR.UnityMCP.Editor.Tools;
using PMR.UnityMCP.Editor.Tools.Builtins;
using PMR.UnityMCP.Editor.Tools.Helpers;

internal static class Program
{
    private static int _checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        _checks++;
    }
    private static Dictionary<string, object> Args(string action, string key = null, object value = null)
    {
        var result = new Dictionary<string, object> { ["action"] = action };
        if (key != null) result[key] = value;
        return result;
    }
    private static void Code(string response, string code)
        => Check(response.Contains("\"code\":\"" + code + "\""), "Expected " + code + ": " + response);

    public static async Task Main()
    {
        ToolRegistry.ScanAssemblies();
        var package = ToolRegistry.GetMethod("pmr_package");
        Check(package != null, "Package name survives acronym conversion");
        var packageSchema = ToolSchemaBuilder.BuildFromMethod("pmr_package", package).function.parameters;
        Check(packageSchema.properties["confirm"].type == "boolean" && packageSchema.properties["overwrite"].type == "boolean", "Boolean confirmation schema");
        Check(packageSchema.required.Count == 0 && packageSchema.properties.ContainsKey("git_url") && packageSchema.properties.ContainsKey("workspace_path"), "Package parameter export");

        var settings = new TestSettings();
        var exporter = new MCPToolExporter(settings);
        var exported = exporter.ExportTools();
        Check(exported.Any(x => (string)x["name"] == "unity_game_object") && !exported.Any(x => (string)x["name"] == "create_game_object"), "Atomic object tools collapse into one entry");
        Check(exported.Any(x => (string)x["name"] == "external_tool") && exported.Any(x => (string)x["name"] == "execute_code") && exported.Any(x => (string)x["name"] == "test_connection"), "Standalone and external tools retain their identities");
        var objectTool = exported.Single(x => (string)x["name"] == "unity_game_object");
        var objectSchema = (Dictionary<string, object>)objectTool["inputSchema"];
        var props = (Dictionary<string, object>)objectSchema["properties"];
        var actions = (List<string>)((Dictionary<string, object>)props["action"])["enum"];
        Check(actions.SequenceEqual(new[] { "create_game_object", "get_hierarchy" }), "Group enumerates exact actions across providers");
        Check(((string[])objectSchema["required"]).SequenceEqual(new[] { "action" }), "Per-action fields are not globally required");

        var exposureEntries = MCPToolExposureModel.Build(ToolSchemaBuilder.BuildAll());
        Check(exposureEntries.Select(entry => entry.Name).OrderBy(name => name).SequenceEqual(exported.Select(tool => (string)tool["name"]).OrderBy(name => name)), "Exposure panel entries match actual exported tool identities");
        var exposureGroup = exposureEntries.Single(entry => entry.Name == "unity_game_object");
        var exposureSelection = new HashSet<string>(new[] { "get_hierarchy", "external_tool" });
        Check(exposureGroup.IsGroup && exposureGroup.SelectedCount(exposureSelection) == 1 && exposureGroup.Operations.Count == 2, "Panel retains partially selected actions across merged providers");
        exposureGroup.SetSelected(exposureSelection, true);
        Check(exposureSelection.SetEquals(new[] { "get_hierarchy", "create_game_object", "external_tool" }), "Whole-group enable retains unrelated standalone selections");
        exposureGroup.SetSelected(exposureSelection, false);
        Check(exposureSelection.SetEquals(new[] { "external_tool" }) && MCPToolExposureModel.SelectedToolCount(exposureEntries, exposureSelection) == 1, "Whole-group disable removes only its actions and updates exposed count");

        var thread = new TestThread();
        var bridge = new MCPExecutionBridge(thread, settings, new TestState(), new FunctionInvokerController(), null);
        Check(await bridge.ExecuteToolAsync("unity_game_object", Args("get_hierarchy"), CancellationToken.None) == "hierarchy" && thread.Queries == 1, "Grouped query preserves concurrent query dispatch");
        Check(await bridge.ExecuteToolAsync("unity_game_object", Args("create_game_object", "name", "Created"), CancellationToken.None) == "Created" && thread.Exclusive == 1, "Grouped write uses exclusive queue and real invoker");
        Check(DomainReloadHandler.LastPending.FunctionName == "create_game_object" && !DomainReloadHandler.LastPending.IsReadOnly, "Recovery records actual mutation identity");
        int writes = ObjectFixtures.Writes;
        Code(await bridge.ExecuteToolAsync("unity_game_object", new Dictionary<string, object>(), CancellationToken.None), "ACTION_REQUIRED");
        Code(await bridge.ExecuteToolAsync("unity_editor", Args("create_game_object", "name", "Wrong group"), CancellationToken.None), "UNKNOWN_ACTION");
        Code(await bridge.ExecuteToolAsync("unity_game_object", Args("create_game_object"), CancellationToken.None), "MISSING_ACTION_ARGUMENT");
        Code(await bridge.ExecuteToolAsync("unity_game_object", Args("get_hierarchy", "name", "Wrong argument"), CancellationToken.None), "UNKNOWN_ACTION_ARGUMENT");
        Check(ObjectFixtures.Writes == writes, "Invalid action calls have no side effects");

        settings.MCPCoreToolsConfigured = true;
        settings.MCPCoreTools = new[] { "get_hierarchy" };
        settings.MCPToolExportProfile = "core";
        var custom = exporter.ExportTools();
        Check(custom.Count == 1, "Custom allowlist exports only its action group");
        var customSelection = MCPToolExposureModel.GetSelection(settings, "core", ToolSchemaBuilder.BuildAll().Select(tool => tool.function.name));
        Check(customSelection.SetEquals(new[] { "get_hierarchy" }) && MCPToolExposureModel.SelectedToolCount(exposureEntries, customSelection) == custom.Count, "Panel profile preview matches custom exporter without expanding allowed actions");
        props = (Dictionary<string, object>)((Dictionary<string, object>)custom[0]["inputSchema"])["properties"];
        Check(((List<string>)((Dictionary<string, object>)props["action"])["enum"]).SequenceEqual(new[] { "get_hierarchy" }) && !props.ContainsKey("name"), "Hidden write action and parameters do not leak into schema");
        Code(await bridge.ExecuteToolAsync("unity_game_object", Args("create_game_object", "name", "Forbidden"), CancellationToken.None), "TOOL_NOT_EXPOSED");
        Check(ObjectFixtures.Writes == writes, "Group membership cannot bypass allowlist");
        ToolRegistry.SetEnabled("get_hierarchy", false);
        Check(exporter.ExportTools().Count == 0, "Disabled actions immediately disappear, with no stale cache");
        Code(await bridge.ExecuteToolAsync("unity_game_object", Args("get_hierarchy"), CancellationToken.None), "UNKNOWN_ACTION");
        ToolRegistry.SetEnabled("get_hierarchy", true);

        settings.MCPToolExportProfile = "full";
        Check(await bridge.ExecuteToolAsync("create_game_object", new Dictionary<string, object> { ["name"] = "Legacy" }, CancellationToken.None) == "Legacy", "Legacy direct names remain callable under the same policy");
        Check(MCPToolGroups.GetGroup("EXECUTE_CODE", ToolRegistry.GetMethod("execute_code")) == null, "Standalone exclusion is case-insensitive");
        Check(MCPToolExportPolicy.IsToolAllowed("pmr_package", MCPToolExportProfile.Core, false, null, false, null), "Package tool is in default core");

        string request = PMRPackageFunctions.PMRPackage("import", source: "git", git_url: "https://example.invalid/module.git", workspace_path: "Assets/Modules/example");
        Check(request.Contains("\"gitUrl\":\"https://example.invalid/module.git\"") && request.Contains("\"workspacePath\":\"Assets/Modules/example\"") && request.Contains("\"confirm\":false") && request.Contains("\"overwrite\":false"), "Package delegates exact field mappings with safe defaults");
        foreach (string flag in new[] { "isCompiling", "isUpdating", "isPlayingOrWillChangePlaymode" })
        {
            typeof(UnityEditor.EditorApplication).GetField(flag).SetValue(null, true);
            PMR.Editor.PMR_ModulePackageAI.LastRequest = null;
            string busy = PMRPackageFunctions.PMRPackage("update_framework", confirm: true, overwrite: true);
            Check(busy.Contains("editor_busy") && PMR.Editor.PMR_ModulePackageAI.LastRequest == null, "Busy refusal: " + flag);
            typeof(UnityEditor.EditorApplication).GetField(flag).SetValue(null, false);
        }
        Check(ToolResultFormatter.IsError("{\"protocol\":\"com.pmr.framework.package-ai\",\"ok\":false}"), "Package failure is an MCP error");
        Check(!ToolResultFormatter.IsError("{\"protocol\":\"com.pmr.framework.package-ai\",\"ok\":true}"), "Package success is not an MCP error");
        Check(ToolResultFormatter.IsError("{\"success\":false}") && !ToolResultFormatter.IsError("{\"success\":true}") && !ToolResultFormatter.IsError("{\"ok\":false}"), "Standard and unrelated contracts are preserved");
        Console.WriteLine("PASS: " + _checks + " tool surface integration checks.");
    }
}
