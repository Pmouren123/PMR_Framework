using System.ComponentModel;
using PMR.Editor;
using UnityEditor;
using UnityEngine;

namespace PMR.UnityMCP.Editor.Tools.Builtins
{
    [ToolProvider("PMRPackage")]
    internal static class PMRPackageFunctions
    {
        [Description("Manage PMR framework and module packages through the framework package API. Actions: status, list, get, download, check_updates, update, update_framework, install, import, sync, uninstall. To download an official PMR package, use list(scope=official, query=...) to find its exact id, then download(id=..., confirm=false) to preview and download(id=..., confirm=true) to download and install into Modules from the registered Git URL. No URL is needed; download is an alias of install. Dependencies are not installed automatically. Start with status and list(scope=local) to resolve exact module IDs; check_updates fetches module Git sources without replacing workspaces. update replaces one module with a newer Git version; update_framework overwrites framework files from its configured Git URL while preserving Modules. Mutations default to preflight (confirm=false); inspect targets before setting confirm=true. Updates also require overwrite=true to acknowledge replacing local edits. Uninstall requires the exact workspace_path returned by preflight. Returns package-ai JSON with ok/code/message/packages (not success/data). After refreshQueued=true, wait for Unity refresh/compilation and reconnect if needed; inspect state before retrying an interrupted write.")]
        [SceneEditingTool]
        public static string PMRPackage(
            [ToolParam("status, list, get, download, check_updates, update, update_framework, install, import, sync or uninstall", Required = false)] string action = "status",
            [ToolParam("Exact module ID or config/workspace path. Required for get, download, install, update and uninstall; optional for check_updates.", Required = false)] string id = "",
            [ToolParam("Package scope for list/get: all, official, local or custom.", Required = false)] string scope = "all",
            [ToolParam("Optional package search for list.", Required = false)] string query = "",
            [ToolParam("Explicit mutation confirmation after reviewing preflight.", Required = false)] bool confirm = false,
            [ToolParam("Acknowledge replacing local files. Required for update and update_framework.", Required = false)] bool overwrite = false,
            [ToolParam("For import: disk, git or bundle.", Required = false)] string source = "",
            [ToolParam("For disk/bundle import: source path.", Required = false)] string path = "",
            [ToolParam("For Git import: repository URL.", Required = false)] string git_url = "",
            [ToolParam("For confirmed uninstall: exact workspacePath returned by preflight.", Required = false)] string workspace_path = "")
        {
            // Package writes can replace scripts, including this MCP module. Let the
            // framework queue refresh only after returning its structured result.
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return JsonUtility.ToJson(new PMR_ModulePackageAIResponse
                {
                    action = action ?? string.Empty,
                    ok = false,
                    code = "editor_busy",
                    message = "Wait for Unity refresh/compilation to finish and exit Play Mode before managing packages."
                });
            }

            return PMR_ModulePackageAI.Execute(JsonUtility.ToJson(new PMR_ModulePackageAIRequest
            {
                action = action,
                id = id,
                scope = scope,
                query = query,
                confirm = confirm,
                overwrite = overwrite,
                source = source,
                path = path,
                gitUrl = git_url,
                workspacePath = workspace_path
            }));
        }
    }
}
