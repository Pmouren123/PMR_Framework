// Copyright (C) PMR. Licensed under MIT.
using System;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using PMR.UnityMCP.Editor.MCP.Server;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;
using PMR.UnityMCP.Editor.Tools.Helpers;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PMR.UnityMCP.Editor.Tools.Builtins
{
    [ToolProvider("Hierarchy")]
    internal static class HierarchyFunctions
    {
        [Description("Browse the scene hierarchy tree. Returns a tree-like view of GameObjects " +
                     "with their components, active state, and tags. " +
                     "Use root_name to start from a specific object, or leave empty for full scene.")]
        [ReadOnlyTool]
        public static async Task<string> GetHierarchy(
            [ToolParam("Root object name to start from (empty = entire scene)", Required = false)] string root_name = "",
            [ToolParam("Maximum depth to traverse (1-10)", Required = false)] int depth = 3,
            [ToolParam("Include component names on each object", Required = false)] bool include_components = true,
            [ToolParam("Include inactive objects", Required = false)] bool include_inactive = true)
        {
            try
            {
                depth = Mathf.Clamp(depth, 1, 10);
                var sb = new StringBuilder();
                var slice = Stopwatch.StartNew();

                if (!string.IsNullOrEmpty(root_name))
                {
                    // Find specific root
                    GameObject root = GameObject.Find(root_name);
                    if (root == null)
                    {
                        // Search inactive objects too
                        foreach (var sceneRoot in SceneManager.GetActiveScene().GetRootGameObjects())
                        {
                            if (sceneRoot == null) continue;
                            var found = await FindInChildrenAsync(sceneRoot.transform, root_name, slice);
                            root = found != null ? found.gameObject : null;
                            if (root != null) break;
                        }
                    }
                    if (root == null)
                        return ToolResultFormatter.Error("GAME_OBJECT_NOT_FOUND", new { root_name });

                    await PrintTreeAsync(sb, root.transform, depth, include_components, include_inactive, slice);
                }
                else
                {
                    // Full scene
                    var scene = SceneManager.GetActiveScene();
                    sb.AppendLine($"Scene: {scene.name}");
                    foreach (var root in scene.GetRootGameObjects())
                    {
                        if (root == null) continue;
                        if (!include_inactive && !root.activeSelf) continue;
                        await PrintTreeAsync(sb, root.transform, depth, include_components, include_inactive, slice);
                    }
                }

                return sb.ToString();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                return ToolResultFormatter.Exception(ex);
            }
        }

        // --- Helpers ---

        private static async Task PrintTreeAsync(StringBuilder sb, Transform root, int maxDepth,
            bool includeComponents, bool includeInactive, Stopwatch slice)
        {
            var pending = new Stack<(Transform node, int depth)>();
            pending.Push((root, 0));
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            while (pending.Count > 0)
            {
                cancellation.ThrowIfCancellationRequested();
                if (slice.ElapsedMilliseconds >= 4)
                {
                    await EditorReadyHelper.WaitOneEditorFrame();
                    cancellation.ThrowIfCancellationRequested();
                    slice.Restart();
                }
                var item = pending.Pop();
                var t = item.node;
                if (t == null || !includeInactive && !t.gameObject.activeSelf) continue;
                PrintNode(sb, t, item.depth, maxDepth, includeComponents, includeInactive);
                if (item.depth < maxDepth)
                    for (var i = t.childCount - 1; i >= 0; i--)
                        pending.Push((t.GetChild(i), item.depth + 1));
            }
        }

        private static void PrintNode(StringBuilder sb, Transform t, int indent, int maxDepth,
            bool includeComponents, bool includeInactive)
        {
            if (!includeInactive && !t.gameObject.activeSelf) return;

            string prefix = indent > 0 ? new string(' ', indent * 2) + "|- " : "";
            string active = t.gameObject.activeSelf ? "" : " [INACTIVE]";
            string tag = t.tag != "Untagged" ? $" tag={t.tag}" : "";

            if (includeComponents)
            {
                string comps = GetComponentSummary(t.gameObject);
                sb.AppendLine($"{prefix}{t.name}{active}{tag} [{comps}]");
            }
            else
            {
                sb.AppendLine($"{prefix}{t.name}{active}{tag}");
            }

            if (indent >= maxDepth && t.childCount > 0)
            {
                string childPrefix = new string(' ', (indent + 1) * 2) + "|- ";
                sb.AppendLine($"{childPrefix}... ({t.childCount} children)");
            }
        }

        private static string GetComponentSummary(GameObject go)
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp == null) continue;
                string name = comp.GetType().Name;
                if (name == "Transform" || name == "RectTransform") continue; // Always present, skip
                names.Add(name);
            }
            return names.Count > 0 ? string.Join(", ", names) : "-";
        }

        private static async Task<Transform> FindInChildrenAsync(Transform parent, string name, Stopwatch slice)
        {
            var pending = new Stack<Transform>();
            pending.Push(parent);
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            while (pending.Count > 0)
            {
                cancellation.ThrowIfCancellationRequested();
                if (slice.ElapsedMilliseconds >= 4)
                {
                    await EditorReadyHelper.WaitOneEditorFrame();
                    cancellation.ThrowIfCancellationRequested();
                    slice.Restart();
                }
                var current = pending.Pop();
                if (current == null) continue;
                if (current.name == name) return current;
                for (var i = current.childCount - 1; i >= 0; i--)
                    pending.Push(current.GetChild(i));
            }
            return null;
        }
    }
}
