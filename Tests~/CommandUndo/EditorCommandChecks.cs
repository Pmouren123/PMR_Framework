using System;
using System.Linq;
using System.Threading.Tasks;
using PMR;
using PMR.Editor;
using PMR_Command;
using UnityEngine;

[EditorCommandAttribute("editor.increment", "", "Reversible test mutation", Aliases = new[] { "editor.inc" })]
public sealed class EditorIncrement : EditorCommand
{
    public static int Value;
    public override void Execute(CliContext context)
    {
        Value++;
        RegisterUndo(() => { Value--; return true; });
    }
}

[EditorCommandAttribute("editor.pending")]
public sealed class EditorPending : EditorCommand, IAsyncCommand
{
    public static TaskCompletionSource<bool> Done;
    public override bool IsReadOnly => true;
    public Task Completion => Done.Task;
    public bool IsRunning => !Completion.IsCompleted;
    public override void Execute(CliContext context) => Done = new TaskCompletionSource<bool>();
}

[EditorCommandAttribute("editor.mapped")]
[EditorCommandPathMapping]
public sealed class MappedEditorEcho : EditorCommand
{
    public override bool IsReadOnly => true;
    public override void Execute(CliContext context) => context.Reply(context.Arguments);
}

internal static class EditorCommandChecks
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception("EditorCommand: " + message);
    }

    private static PMR_CLIResponse Call(string action, string command = "", string requestId = "", string query = "",
        string alias = "", string path = "", string revision = "")
        => JsonUtility.FromJson<PMR_CLIResponse>(PMR_CLIBridge.Execute(action, command, requestId, query, 50, alias, path, revision));

    internal static async Task Run()
    {
        Application.isPlaying = false;
        var status = Call("status");
        Check(status.success && status.data.editorReady && !status.data.runtimeReady, "offline Editor session");
        var catalog = Call("list", query: "EditorCommand");
        var echo = catalog.data.commands.Single(command => command.name == "editor.echo");
        Check(echo.group == "EditorCommand" && echo.available && !echo.requiresAuthority && echo.hostTypes.Length == 0, "AI discovery without host or GM");
        Check(Call("execute", "/editor.echo hello", "echo").success, "AI execute without Play Mode");
        Check(Call("history").data.logs.Any(log => log.message == "hello"), "AI output matches shared Editor history");
        Check(Call("suggest", "/editor.e").data.suggestions.Contains("/editor.echo"), "AI completion");
        Check(CLIEditorCore.Shared.Session.GetHelp(1, "EditorCommand").Contains("editor.echo"), "help available without GM");
        Check(Call("execute", "/editor.inc", "increment").success && EditorIncrement.Value == 1, "Editor mutation alias");
        Check(Call("execute", "/editor.inc", "increment").success && EditorIncrement.Value == 1, "retry does not mutate twice");
        Check(Call("execute", "/editor.echo conflict", "increment").code == "REQUEST_ID_CONFLICT", "request conflict");
        Check(Call("undo", requestId: "reverse").success && EditorIncrement.Value == 0, "Editor receipt Undo without GM");
        var pending = Call("execute", "/editor.pending", "async");
        Check(pending.code == "RUNNING" && !pending.data.completed, "async bridge returns pending");
        Check(Call("execute", "/editor.echo blocked").code == "BUSY", "busy guard");
        EditorPending.Done.SetResult(true);
        await CLIEditorCore.Shared.Session.Pending;
        Check(Call("result", requestId: "async").data.completed, "AI polling completion");
        Call("reset");
        Check(Call("execute", "/editor.echo after-reset").success && !CLIEditorCore.Shared.Session.AuthorityEnabled, "reset preserves Editor commands without authority");
        using var runtime = new PMR_CliSession(() => Array.Empty<PMR_BaseSystem>(), () => false, _ => false, new CliCommandInvoker());
        Check(runtime.Dispatch("/editor.echo isolated").Code == "UNKNOWN_COMMAND", "runtime channel has no Editor commands");
        Check(!runtime.Logs.Any(log => log.Message == "hello"), "runtime output isolation");
        Check(Call("execute", "/gm -1").code == "COMMAND_REJECTED", "offline editor does not authorize business commands");
        BasicCommands();
        SlotCommandChecks.Run();
        ToolBarMappings();
        MappingWrites();
        Console.WriteLine("PASS: EditorCommand AI bridge discovery, authority, output, completion, Undo, async polling, idempotency, reset and runtime isolation");
    }

    private static void MappingWrites()
    {
        int menuCalls = 0;
        UnityEditor.EditorApplication.MenuHandler = _ => { menuCalls++; return true; };
        int undoCount = CLIEditorCore.Shared.Session.UndoCount;
        string assetPath = EditorCommandPathMappingStore.GetAssetPath(typeof(ToolBarUseCommand));
        var missing = Call("mapping_get", "ToolBarUse").data.pathMappingConfigs.Single();
        Check(!missing.exists && !UnityEditor.AssetDatabase.Assets.ContainsKey(assetPath), "AI read does not create a mapping asset");
        Check(Call("mapping_set", "ToolBarUse", alias: "Empty", path: " ").code == "INVALID_ARGUMENT" &&
            !UnityEditor.AssetDatabase.Assets.ContainsKey(assetPath), "invalid AI write never creates an asset");
        var created = Call("mapping_set", "ToolBarUse", alias: "测试面板", path: "Window/My Tool/面板", revision: missing.revision);
        Check(created.success && created.data.pathMappingConfigs.Single().exists &&
            created.data.pathMappingConfigs.Single().mappings.Any(row => row.alias == "Console"), "AI creates the same SO and preserves defaults");
        var config = EditorCommandPathMappingStore.Load(typeof(ToolBarUseCommand));
        Check(config.Resolve("测试面板") == "Window/My Tool/面板", "AI changes are visible to the shared config and execution resolver");
        var before = Call("mapping_get", "ToolBarUse").data.pathMappingConfigs.Single();
        Check(before.revision == created.data.pathMappingConfigs.Single().revision, "mapping revision stable across reads");
        int saves = UnityEditor.AssetDatabase.SaveCount;
        int records = UnityEditor.Undo.RecordCount;
        Check(Call("mapping_set", "ToolBarUse", alias: "测试面板", path: "Window/My Tool/面板", revision: before.revision).success &&
            UnityEditor.AssetDatabase.SaveCount == saves && UnityEditor.Undo.RecordCount == records, "identical AI upsert is a no-op");
        var updated = Call("mapping_set", "ToolBarUse", alias: " 测试面板 ", path: "Window/Updated/面板", revision: before.revision);
        Check(updated.success && config.Resolve("测试面板") == "Window/Updated/面板" &&
            UnityEditor.AssetDatabase.SaveCount == saves + 1 && UnityEditor.Undo.RecordCount == records + 1, "AI updates save and register Unity Undo");
        Check(Call("execute", "/ToolBarUse 测试面板").success && menuCalls == 1, "AI-written mapping works through normal dispatch");
        var conflict = Call("mapping_set", "ToolBarUse", alias: "测试面板", path: "Window/Stale", revision: before.revision);
        Check(conflict.code == "MAPPING_CONFLICT" && config.Resolve("测试面板") == "Window/Updated/面板" &&
            conflict.data.pathMappingConfigs.Single().revision == updated.data.pathMappingConfigs.Single().revision, "stale AI write returns latest config without changing it");
        // Simulate a human editing the shared SO between the AI's read and write.
        config.Mappings.Add(new EditorCommandPathMappingConfig.Mapping { Alias = "人工配置", Path = "Window/Human" });
        Check(Call("mapping_remove", "ToolBarUse", alias: "测试面板", revision: updated.data.pathMappingConfigs.Single().revision).code == "MAPPING_CONFLICT" &&
            config.Resolve("测试面板") == "Window/Updated/面板", "manual edits invalidate an earlier AI snapshot");
        var latest = Call("mapping_get", "ToolBarUse").data.pathMappingConfigs.Single();
        var removed = Call("mapping_remove", "ToolBarUse", alias: "测试面板", revision: latest.revision);
        Check(removed.success && !removed.data.pathMappingConfigs.Single().mappings.Any(row => row.alias == "测试面板") &&
            config.Resolve("人工配置") == "Window/Human" && config.Resolve("Console") == "Window/General/Console", "AI removes only its requested alias");
        config.Mappings.Add(new EditorCommandPathMappingConfig.Mapping { Alias = " CONSOLE ", Path = "Window/Duplicate" });
        saves = UnityEditor.AssetDatabase.SaveCount;
        Check(Call("mapping_set", "ToolBarUse", alias: "console", path: "Window/Other").code == "INVALID_ARGUMENT" &&
            UnityEditor.AssetDatabase.SaveCount == saves, "ambiguous aliases reject AI writes without saving");
        Check(Call("mapping_get", "SelectionInfo").code == "PATH_MAPPING_UNSUPPORTED" &&
            Call("mapping_set", "SelectionInfo", alias: "x", path: "y").code == "PATH_MAPPING_UNSUPPORTED", "untagged commands reject mapping actions");
        Check(Call("mapping_get", "missing-command").code == "UNKNOWN_COMMAND" &&
            Call("mapping_get").code == "INVALID_ARGUMENT", "mapping actions require a known command");
        string pingPath = EditorCommandPathMappingStore.GetAssetPath(typeof(AssetPingCommand));
        Check(Call("mapping_remove", "AssetPing", alias: "missing").success && !UnityEditor.AssetDatabase.Assets.ContainsKey(pingPath), "removing an absent alias never creates a SO");
        UnityEditor.AssetDatabase.Assets.Remove(assetPath);
        UnityEditor.AssetDatabase.Assets[assetPath] = new UnityEngine.Object();
        Check(!Call("mapping_set", "ToolBarUse", alias: "x", path: "Window/Other").success &&
            !(UnityEditor.AssetDatabase.Assets[assetPath] is EditorCommandPathMappingConfig), "AI cannot overwrite another asset occupying the mapping path");
        UnityEditor.AssetDatabase.Assets.Remove(assetPath);
        Check(CLIEditorCore.Shared.Session.UndoCount == undoCount && !CLIEditorCore.Shared.Session.AuthorityEnabled && menuCalls == 1,
            "mapping writes need no GM, do not execute commands and leave CLI Undo unchanged");
        Console.WriteLine("PASS: AI mapping read/create/upsert/remove, persistence hooks, revision conflicts with human edits, validation and execution isolation");
    }

    private static void ToolBarMappings()
    {
        var config = EditorCommandPathMappingStore.CreateOrLoad(typeof(ToolBarUseCommand));
        Check(ReferenceEquals(config, EditorCommandPathMappingStore.CreateOrLoad(typeof(ToolBarUseCommand))) && UnityEditor.AssetDatabase.Folders.Contains(EditorCommandPathMappingStore.FolderPath),
            "mapping SO is created once under PMRProjectSettings/CLI");
        Check(config.Resolve("Console") == "Window/General/Console", "default mapping");
        var listed = Call("list", query: "ToolBarUse");
        Check(listed.data.pathMappingConfigs.Single().assetPath == EditorCommandPathMappingStore.GetAssetPath(typeof(ToolBarUseCommand)) && listed.data.pathMappingConfigs.Single().mappings.Any(mapping => mapping.alias == "Console"),
            "AI discovers mapping SO path and contents");
        int menuCalls = 0;
        string received = null;
        UnityEditor.EditorApplication.MenuHandler = path => { menuCalls++; received = path; return true; };
        Check(Call("execute", "/ToolBarUse console").success && received == "Window/General/Console", "mapped names match without case sensitivity");
        config.Mappings.Add(new EditorCommandPathMappingConfig.Mapping { Alias = "打开面板", Path = "Window/My Tool/面板" });
        Check(Call("execute", "/ToolBarUse 打开面板").success && received == "Window/My Tool/面板", "Unicode mapping through AI bridge");
        config.Mappings[config.Mappings.Count - 1].Path = "Window/Updated/面板";
        Check(Call("execute", "/ToolBarUse 打开面板").success && received == "Window/Updated/面板", "mapping edits take effect on next dispatch");
        Check(Call("execute", "/ToolBarUse \"Window/Direct Path/Panel\"").success && received == "Window/Direct Path/Panel", "unmapped full paths remain supported");
        config.Mappings.Add(new EditorCommandPathMappingConfig.Mapping { Alias = " CONSOLE ", Path = "Window/Other" });
        int beforeInvalid = menuCalls;
        Check(Call("execute", "/ToolBarUse Console").code == "INVALID_ARGUMENT" && menuCalls == beforeInvalid, "duplicate aliases never dispatch a menu");
        Check(config.GetValidationErrors().Any(error => error.Contains("重复")), "inline duplicate validation");
        config.Mappings.RemoveAt(config.Mappings.Count - 1);
        config.Mappings.Add(new EditorCommandPathMappingConfig.Mapping { Alias = "Empty", Path = " " });
        Check(Call("execute", "/ToolBarUse Empty").code == "INVALID_ARGUMENT" && menuCalls == beforeInvalid, "empty mapped path never dispatches a menu");
        Check(config.GetValidationErrors().Any(error => error.Contains("路径")), "inline missing-path validation");
        Check(CLIEditorCore.Shared.Session.UndoCount == 0, "mapped menu commands do not enter Undo stack");
        UnityEditor.AssetDatabase.Assets.Remove(EditorCommandPathMappingStore.GetAssetPath(typeof(ToolBarUseCommand)));
        Check(Call("execute", "/ToolBarUse Window/General/Console").success, "missing SO preserves full-path use");
        Check(!EditorCommandPathMappingStore.IsEnabled(typeof(SelectionInfoCommand)), "untagged commands have no mapping configs");
        var echoConfig = EditorCommandPathMappingStore.CreateOrLoad(typeof(MappedEditorEcho));
        var pingConfig = EditorCommandPathMappingStore.CreateOrLoad(typeof(AssetPingCommand));
        Check(!ReferenceEquals(echoConfig, pingConfig) && echoConfig.Mappings.Count == 0, "each tagged command gets an independent SO");
        echoConfig.Mappings.Add(new EditorCommandPathMappingConfig.Mapping { Alias = "配置", Path = "Assets/Mapped/Config.asset" });
        Check(Call("execute", "/editor.mapped 配置").success && Call("history").data.logs.Any(log => log.message == "Assets/Mapped/Config.asset"),
            "tag automatically maps arguments for an unrelated EditorCommand");
        Check(echoConfig.Resolve("\"Assets/Unmapped Path/File.asset\"") == "\"Assets/Unmapped Path/File.asset\"", "unmatched argument text is preserved exactly");
        Check(Call("execute", "/editor.echo 配置").success && CLIEditorCore.Shared.Session.Logs.Any(log => log.Message == "配置"), "untagged command arguments remain literal");
        pingConfig.Mappings.Add(new EditorCommandPathMappingConfig.Mapping { Alias = "配置", Path = "Assets/Test Folder/配置.asset" });
        Check(Call("execute", "/AssetPing 配置").code == "SUCCEEDED", "same alias resolves independently per command");
        echoConfig.Bind(typeof(AssetPingCommand));
        Check(Call("execute", "/editor.mapped 配置").code == "INVALID_ARGUMENT", "wrong-owner config rejected");
        echoConfig.Bind(typeof(MappedEditorEcho));
        Check(Call("list", query: "editor.mapped").data.pathMappingConfigs.Single().mappings.Single().alias == "配置", "AI discovers mappings for every tagged command");
        Call("reset");
        Check(Call("execute", "/editor.mapped 配置").success, "mapping resolver survives session reset");
        UnityEditor.AssetDatabase.Assets.Remove(EditorCommandPathMappingStore.GetAssetPath(typeof(MappedEditorEcho)));
        UnityEditor.AssetDatabase.Assets.Remove(EditorCommandPathMappingStore.GetAssetPath(typeof(AssetPingCommand)));
        Console.WriteLine("PASS: EditorCommand mapping tag, per-command SOs, automatic argument resolution, AI discovery, direct paths, invalid mappings and isolation");
    }

    private static void BasicCommands()
    {
        Call("reset");
        int menuCalls = 0;
        UnityEditor.EditorApplication.MenuHandler = path => { menuCalls++; return path == "Window/General/Console"; };
        var toolbar = Call("list", query: "ToolBarUse").data.commands.Single();
        Check(toolbar.available && !toolbar.requiresAuthority && toolbar.group == "EditorCommand", "ToolBarUse AI discovery");
        Check(Call("execute", "/ToolBarUse Window/General/Console", "menu-console").code == "SUCCEEDED" && menuCalls == 1, "menu runs without GM");
        Call("execute", "/ToolBarUse Window/General/Console", "menu-console");
        Check(menuCalls == 1, "AI retries do not click the menu twice");
        Check(CLIEditorCore.Shared.Session.UndoCount == 0 && Call("undo").code == "UNDO_EMPTY", "menu without receipt does not enter history");
        Call("execute", "/editor.increment");
        Call("execute", "/ToolBarUse Window/General/Console");
        Check(CLIEditorCore.Shared.Session.UndoCount == 1 && CLIEditorCore.Shared.Session.NextUndo == "editor.increment",
            "menu without receipt preserves previous Editor Undo");
        Check(Call("undo").success && EditorIncrement.Value == 0, "AI can Undo previous receipt after menu use");
        int callsBeforeInvalidPath = menuCalls;
        int count = CLIEditorCore.Shared.Session.UndoCount;
        Check(Call("execute", "/ToolBarUse").code == "INVALID_ARGUMENT" && menuCalls == callsBeforeInvalidPath, "empty path never invokes menu");
        Check(Call("execute", "/ToolBarUse \"Window/General/Console").code == "INVALID_ARGUMENT", "unclosed quotes rejected");
        Check(Call("execute", "/ToolBarUse Missing/Menu").code == "COMMAND_REJECTED", "missing or disabled menu reports business rejection");
        Check(CLIEditorCore.Shared.Session.UndoCount == count, "failed menu execution does not enter history");
        string received = null;
        UnityEditor.EditorApplication.MenuHandler = path => { received = path; return true; };
        Check(Call("execute", "/toolbaruse \"Window/My Tool/显示面板\"").success && received == "Window/My Tool/显示面板", "full path including spaces, Unicode and quotes");
        Check(Call("execute", "/ToolBarUse 'Window/My Tool/Panel'").success && received == "Window/My Tool/Panel", "single quoted menu path");
        var asset = new UnityEngine.Object();
        UnityEditor.AssetDatabase.Assets["Assets/Test Folder/配置.asset"] = asset;
        Check(Call("execute", "/AssetPing \"Assets/Test Folder/配置.asset\"").code == "SUCCEEDED" && ReferenceEquals(UnityEditor.EditorGUIUtility.LastPing, asset), "asset ping resolves quoted path");
        Check(Call("execute", "/AssetPing Assets/Missing.asset").code == "COMMAND_REJECTED", "missing asset rejected");
        Check(Call("execute", "/AssetPing C:/file.asset").code == "INVALID_ARGUMENT", "asset paths must belong to project");
        count = CLIEditorCore.Shared.Session.UndoCount;
        UnityEditor.Selection.objects = new[] { asset };
        Check(Call("execute", "/SelectionInfo").success && Call("history").data.logs.Any(log => log.message.Contains("Assets/Test Folder/配置.asset")), "AI reads current selection");
        UnityEditor.Selection.objects = Array.Empty<UnityEngine.Object>();
        Check(Call("execute", "/SelectionInfo").success, "empty selection handled");
        Check(Call("execute", "/SelectionInfo unexpected").code == "INVALID_ARGUMENT", "selection query rejects parameters");
        Check(CLIEditorCore.Shared.Session.UndoCount == count, "read-only queries preserve history");
        Console.WriteLine("PASS: ToolBarUse menu paths, failure status, retry protection, missing Undo exclusion, AssetPing and SelectionInfo");
    }
}
