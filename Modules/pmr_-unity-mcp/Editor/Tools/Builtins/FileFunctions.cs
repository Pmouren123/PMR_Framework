// Copyright (C) PMR. Licensed under MIT.
using System.Collections.Generic;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;
using System.IO;
using System.Threading.Tasks;
using PMR.UnityMCP.Editor.MCP.Server;
using PMR.UnityMCP.Editor.Tools.Helpers;
using UnityEditor;

namespace PMR.UnityMCP.Editor.Tools.Builtins
{
    [ToolProvider("File")]
    internal static class FileFunctions
    {
        [Description("Read the contents of a file")]
        [ReadOnlyTool]
        public static async Task<string> ReadFile(
            [ToolParam("Path to the file (relative to project root or absolute)")] string path)
        {
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            cancellation.ThrowIfCancellationRequested();
            var fullPath = ResolveProjectPath(path);
            var content = await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                if (!File.Exists(fullPath)) return null;
                // Bound allocation and disk reads even for very large files.
                using (var reader = new StreamReader(fullPath))
                {
                    var buffer = new char[10001];
                    int count = 0;
                    while (count < buffer.Length)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        int read = reader.Read(buffer, count, buffer.Length - count);
                        if (read == 0) break;
                        count += read;
                    }
                    return new string(buffer, 0, System.Math.Min(count, 10000)) +
                           (count > 10000 ? "\n... (truncated after 10000 chars)" : "");
                }
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            return content ?? ToolResultFormatter.Error("FILE_NOT_FOUND", new { path });
        }

        [Description("Write content to a file (creates or overwrites)")]
        [SceneEditingTool]
        public static async Task<string> WriteFile(
            [ToolParam("Path to the file")] string path,
            [ToolParam("Content to write")] string content)
        {
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            cancellation.ThrowIfCancellationRequested();
            var fullPath = ResolveProjectPath(path);
            await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                var directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                cancellation.ThrowIfCancellationRequested();
                File.WriteAllText(fullPath, content);
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            AssetDatabase.Refresh();
            return $"Written {content?.Length ?? 0} chars to {path}";
        }

        [Description("Search for files by name pattern in the project")]
        [ReadOnlyTool]
        public static async Task<string> SearchFiles(
            [ToolParam("Search pattern (e.g. '*.cs', 'Player*', '*.prefab')")] string pattern,
            [ToolParam("Directory to search in", Required = false)] string directory = "Assets")
        {
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            cancellation.ThrowIfCancellationRequested();
            var projectRoot = Path.GetDirectoryName(UnityEngine.Application.dataPath).Replace('\\', '/').TrimEnd('/') + "/";
            var fullPath = ResolveProjectPath(directory);
            var found = await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                if (!Directory.Exists(fullPath))
                    return (exists: false, count: 0, results: new List<string>());

                var results = new List<string>();
                int count = 0;
                foreach (var file in Directory.EnumerateFiles(fullPath, pattern, SearchOption.AllDirectories))
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (count < 100)
                    {
                        var relative = file.Replace('\\', '/');
                        if (relative.StartsWith(projectRoot, System.StringComparison.OrdinalIgnoreCase))
                            relative = relative.Substring(projectRoot.Length);
                        results.Add($"  - {relative}");
                    }
                    count++;
                }
                return (exists: true, count, results);
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (!found.exists) return ToolResultFormatter.Error("DIRECTORY_NOT_FOUND", new { directory });
            if (found.count == 0) return $"No files matching '{pattern}' in {directory}";
            return $"Found {found.count} files:\n{string.Join("\n", found.results)}" +
                   (found.count > 100 ? $"\n... and {found.count - 100} more" : "");
        }

        [Description("List files and directories in a directory")]
        [ReadOnlyTool]
        public static async Task<string> ListDirectory(
            [ToolParam("Path to directory")] string path,
            [ToolParam("Include subdirectories", Required = false)] string recursive = "false")
        {
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            cancellation.ThrowIfCancellationRequested();
            var fullPath = ResolveProjectPath(path);
            var result = await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                if (!Directory.Exists(fullPath)) return null;
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"Contents of {path}:");

                int count = 0;
                foreach (var dir in Directory.EnumerateDirectories(fullPath))
                {
                    cancellation.ThrowIfCancellationRequested();
                    sb.AppendLine($"  [DIR] {Path.GetFileName(dir)}/");
                    if (++count >= 200) { sb.AppendLine("  ... (truncated)"); return sb.ToString(); }
                }
                foreach (var file in Directory.EnumerateFiles(fullPath))
                {
                    cancellation.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(file);
                    if (name.StartsWith(".")) continue;
                    if (name.EndsWith(".meta")) continue;
                    sb.AppendLine($"  {name}");
                    count++;
                    if (count >= 200) { sb.AppendLine("  ... (truncated)"); break; }
                }

                return sb.ToString();
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            return result ?? ToolResultFormatter.Error("DIRECTORY_NOT_FOUND", new { path });
        }

        [Description("Check if a file or directory exists")]
        [ReadOnlyTool]
        public static async Task<string> Exists(
            [ToolParam("Path to check")] string path)
        {
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            cancellation.ThrowIfCancellationRequested();
            var fullPath = ResolveProjectPath(path);
            var result = await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                bool fileExists = File.Exists(fullPath);
                bool dirExists = Directory.Exists(fullPath);
                return fileExists ? "File exists" :
                       dirExists ? "Directory exists" :
                       "Does not exist";
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            return result;
        }

        private static string ResolveProjectPath(string path)
        {
            if (Path.IsPathRooted(path)) return path;
            var projectRoot = Path.GetDirectoryName(UnityEngine.Application.dataPath);
            return Path.Combine(projectRoot, path);
        }
    }
}
