// Copyright (C) PMR. Licensed under MIT.
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;
using System.IO;
using System.Threading.Tasks;
using PMR.UnityMCP.Editor.MCP.Server;
using PMR.UnityMCP.Editor.Tools;
using UnityEditor;
using UnityEditor.PackageManager;

namespace PMR.UnityMCP.Editor.Tools.Builtins
{
    [ToolProvider("Package")]
    internal static class PackageFunctions
    {
        [Description("Install a Unity package by name")]
        [SceneEditingTool]
        public static string InstallPackage(
            [ToolParam("Package identifier (e.g. 'com.unity.textmeshpro', 'com.unity.cinemachine')")] string package_id)
        {
            var request = Client.Add(package_id);
            // Note: Package installation is async in Unity, we just kick it off
            return $"Package installation initiated for '{package_id}'. Check Package Manager for status.";
        }

        [Description("Remove a Unity package")]
        [SceneEditingTool]
        public static string RemovePackage(
            [ToolParam("Package name to remove")] string package_name)
        {
            var request = Client.Remove(package_name);
            return $"Package removal initiated for '{package_name}'. Check Package Manager for status.";
        }

        [Description("List all installed packages")]
        [ReadOnlyTool]
        public static async Task<string> ListPackages()
        {
            // Reading the manifest does not need to launch a UPM resolve/list request.
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            var manifestPath = Path.Combine(Path.GetDirectoryName(UnityEngine.Application.dataPath), "Packages/manifest.json");
            var content = await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                if (!File.Exists(manifestPath)) return null;
                using (var reader = new StreamReader(manifestPath))
                {
                    var buffer = new char[5001];
                    var count = reader.ReadBlock(buffer, 0, buffer.Length);
                    return new string(buffer, 0, System.Math.Min(count, 5000)) +
                        (count > 5000 ? "\n... (truncated)" : "");
                }
            }, cancellation);
            cancellation.ThrowIfCancellationRequested();
            return content == null ? "Package manifest not found." : $"Package manifest:\n{content}";
        }
    }
}
