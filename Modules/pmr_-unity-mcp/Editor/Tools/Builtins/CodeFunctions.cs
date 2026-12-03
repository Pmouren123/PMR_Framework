// Copyright (C) PMR. Licensed under MIT.
using System;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;
using System.IO;
using System.Threading.Tasks;
using PMR.UnityMCP.Editor.MCP.Server;
using PMR.UnityMCP.Editor.Tools.Helpers;
using UnityEditor;

namespace PMR.UnityMCP.Editor.Tools.Builtins
{
    [ToolProvider("Code")]
    internal static class CodeFunctions
    {
        [Description("Create a new C# script with the specified content")]
        [SceneEditingTool]
        public static async Task<string> CreateScript(
            [ToolParam("Script file name (without .cs)")]
            string name,
            [ToolParam("C# source code content")] string content,
            [ToolParam("Path to save (e.g. 'Assets/Scripts/')", Required = false)]
            string save_path = "Assets/Scripts/")
        {
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            cancellation.ThrowIfCancellationRequested();
            var directory = ResolveProjectPath(save_path);
            var fullPath = Path.Combine(directory, $"{name}.cs");
            await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                Directory.CreateDirectory(directory);
                cancellation.ThrowIfCancellationRequested();
                File.WriteAllText(fullPath, content);
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            AssetDatabase.Refresh();

            return $"Created script '{name}.cs' at {fullPath}";
        }

        [Description("Edit/replace the contents of an existing script")]
        [SceneEditingTool]
        public static async Task<string> EditScript(
            [ToolParam("Path to the script file")] string path,
            [ToolParam("New full content for the script")]
            string content)
        {
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            cancellation.ThrowIfCancellationRequested();
            var fullPath = ResolveProjectPath(path);
            var written = await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                if (!File.Exists(fullPath))
                    return false;
                cancellation.ThrowIfCancellationRequested();
                File.WriteAllText(fullPath, content);
                return true;
            }, cancellation);
            if (!written)
                return ToolResultFormatter.Error("SCRIPT_NOT_FOUND", new { path });
            cancellation.ThrowIfCancellationRequested();
            AssetDatabase.Refresh();

            return $"Updated script at {path}";
        }

        [Description("Patch a script by finding and replacing specific text. " +
                     "Safer than edit_script for small changes since it doesn't require sending the entire file content. " +
                     "The old_text must match exactly (including whitespace and indentation).")]
        [SceneEditingTool]
        public static async Task<string> PatchScript(
            [ToolParam("Path to the script file")] string path,
            [ToolParam("Exact text to find in the file")] string old_text,
            [ToolParam("Replacement text")] string new_text,
            [ToolParam("Replace all occurrences (default: false, only first)", Required = false)]
            bool replace_all = false)
        {
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            cancellation.ThrowIfCancellationRequested();
            // An empty match never advances the occurrence scan and used to
            // freeze the editor indefinitely, even for an empty source file.
            if (string.IsNullOrEmpty(old_text))
                return ToolResultFormatter.Error("PATCH_TEXT_REQUIRED",
                    new { path, hint = "old_text must contain at least one character." });

            var fullPath = ResolveProjectPath(path);
            var patched = await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                if (!File.Exists(fullPath))
                    return (error: "SCRIPT_NOT_FOUND", occurrences: 0);
                var content = File.ReadAllText(fullPath);
                cancellation.ThrowIfCancellationRequested();
                int firstIndex = content.IndexOf(old_text, StringComparison.Ordinal);
                if (firstIndex < 0)
                    return (error: "PATCH_TEXT_NOT_FOUND", occurrences: 0);

                int occurrences = 0;
                int index = firstIndex;
                while (index >= 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    occurrences++;
                    index = content.IndexOf(old_text, index + old_text.Length, StringComparison.Ordinal);
                }

                var newContent = replace_all
                    ? content.Replace(old_text, new_text)
                    : content.Substring(0, firstIndex) + new_text + content.Substring(firstIndex + old_text.Length);
                cancellation.ThrowIfCancellationRequested();
                File.WriteAllText(fullPath, newContent);
                return (error: (string)null, occurrences);
            }, cancellation);
            if (patched.error != null)
                return ToolResultFormatter.Error(patched.error, new { path });
            cancellation.ThrowIfCancellationRequested();
            AssetDatabase.Refresh();

            string replacedInfo = replace_all
                ? $"Replaced all {patched.occurrences} occurrence(s)"
                : $"Replaced first occurrence (of {patched.occurrences} total)";

            return $"Patched script at {path}. {replacedInfo}.";
        }

        private static string ResolveProjectPath(string path)
        {
            if (Path.IsPathRooted(path)) return path;
            var projectRoot = Path.GetDirectoryName(UnityEngine.Application.dataPath);
            return Path.Combine(projectRoot, path);
        }
    }
}
