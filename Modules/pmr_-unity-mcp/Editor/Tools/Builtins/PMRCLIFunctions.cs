using System.ComponentModel;
using PMR.Editor;
using PMR.UnityMCP.Editor.MCP.Server;

namespace PMR.UnityMCP.Editor.Tools.Builtins
{
    [ToolProvider("PMRCLI")]
    internal static class PMRCLIFunctions
    {
        [Description("Use PMR CLI through the shared Editor core. Actions: status, list, execute, undo, result, history, suggest, reset, mapping_get, mapping_set, mapping_remove. First list commands and read hints, group, available and requiresAuthority. EditorCommand needs no System, Play Mode or /gm -1; editor.echo is a read-only channel test. CLICommand needs Play Mode, a live framework/host and /gm -1, plus game authorization. Editor window, System panel and MCP share Editor undo/history; game UI output is isolated. Undo reverses only the latest command, retaining at most 5. Returns structured success/code/message/data; history includes info/warning/error logs. Async execute returns RUNNING with requestId; poll result using that id. Reuse request_id for retry-safe execution; never execute again merely to poll. Path mappings: mapping_get reads a tagged EditorCommand's SO without creating it; mapping_set upserts one alias (creating the SO if needed); mapping_remove removes one alias. Other aliases are preserved. Read pathMappingConfigs.revision and pass expected_revision to avoid overwriting human edits. Mapping edits use Unity Edit/Undo, not CLI undo, and do not execute the mapped command.")]
        [SceneEditingTool]
        public static string PMR_CLI(
            [ToolParam("status, list, execute, undo, result, history, suggest, reset, mapping_get, mapping_set or mapping_remove", Required = false)] string action = "status",
            [ToolParam("For execute: slash-prefixed CLI input. For undo: leave empty; only the latest command can be reversed (max 5 retained). For suggest: slash-prefixed partial name. For mapping actions: exact EditorCommand name or full type name, without arguments.", Required = false)] string command = "",
            [ToolParam("Client id for idempotent execute/undo, or returned requestId for result polling.", Required = false)] string request_id = "",
            [ToolParam("Optional command catalog search.", Required = false)] string query = "",
            [ToolParam("Maximum catalog/history/completion items, 1-200.", Required = false)] int limit = 50,
            [ToolParam("Alias to add/update with mapping_set or delete with mapping_remove. Case-insensitive; other aliases are preserved.", Required = false)] string mapping_alias = "",
            [ToolParam("Target path for mapping_set. Required and non-empty for that action.", Required = false)] string mapping_path = "",
            [ToolParam("Revision returned by mapping_get/list. Pass on mapping_set/remove to detect human or AI edits since reading; MAPPING_CONFLICT returns the current config without writing.", Required = false)] string expected_revision = "")
            => PMR_CLIBridge.Execute(action, command, request_id, query, limit, mapping_alias, mapping_path, expected_revision);
    }
}
