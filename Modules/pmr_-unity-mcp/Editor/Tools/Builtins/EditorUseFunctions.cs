// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;
using PMR.UnityMCP.Editor.Tools.Helpers;
using PMR.UnityMCP.Editor.MCP.Server;
using PMR.UnityMCP.Editor.Services;
using UnityEditor;
using UnityEngine;

namespace PMR.UnityMCP.Editor.Tools.Builtins
{
    /// <summary>
    /// Invokes editor-facing methods exposed through Unity's ContextMenuAttribute or
    /// a project-defined CreateMenuAttribute. This is intentionally narrower than
    /// execute_code: only parameterless methods carrying one of those attributes run.
    /// </summary>
    [ToolProvider("EditorUse")]
    internal static class EditorUseFunctions
    {
        private const string ContextMenuAttributeName = "ContextMenuAttribute";
        private const string CreateMenuAttributeName = "CreateMenuAttribute";

        [Description("Invoke a parameterless method marked with [ContextMenu(\"...\")] or [CreateMenu(\"...\")]. " +
                     "Use target for instance methods; static methods do not need a target. " +
                     "method_type accepts context_menu, create_menu, or auto.")]
        [SceneEditingTool]
        public static async Task<object> EditorUse(
            [ToolParam("ContextMenu/CreateMenu label or path")] string menu_name,
            [ToolParam("context_menu, create_menu, or auto", Required = false)] string method_type = "auto",
            [ToolParam("Target GameObject name, path, or instance id for instance methods", Required = false)] string target = null,
            [ToolParam("Object lookup mode: by_id, by_name, by_path, or by_id_or_name_or_path", Required = false)] string find_method = null,
            [ToolParam("Include inactive objects while resolving target", Required = false)] bool include_inactive = true)
        {
            if (string.IsNullOrWhiteSpace(menu_name))
                return Response.Error("MENU_NAME_REQUIRED", new { message = "menu_name cannot be empty." });

            var requested = NormalizeMethodType(method_type);
            if (requested == null)
                return Response.Error("INVALID_METHOD_TYPE", new { method_type, accepted = new[] { "context_menu", "create_menu", "auto" } });

            var targets = ResolveTargets(target, find_method, include_inactive);
            if (targets.Error != null)
                return targets.Error;

            var invocations = new List<object>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var cancellation = MCPExecutionBridge.RequestCancellation.Value;
            var slice = Stopwatch.StartNew();
            async Task YieldIfNeeded()
            {
                cancellation.ThrowIfCancellationRequested();
                if (slice.ElapsedMilliseconds < 4) return;
                await EditorReadyHelper.WaitOneEditorFrame();
                cancellation.ThrowIfCancellationRequested();
                slice.Restart();
            }
            foreach (var assembly in GetAssemblies())
            {
                await YieldIfNeeded();
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
                catch { continue; }

                foreach (var type in types)
                {
                    await YieldIfNeeded();
                    MethodInfo[] methods;
                    try { methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance); }
                    catch { continue; }

                    foreach (var method in methods)
                    {
                        await YieldIfNeeded();
                        if (!method.IsStatic && !typeof(Component).IsAssignableFrom(type))
                            continue;
                        var attributeKind = GetAttributeKind(method, menu_name, requested);
                        if (attributeKind == null || method.GetParameters().Length != 0)
                            continue;

                        var receivers = method.IsStatic ? new object[] { null } : targets.Objects
                            .Where(component => component != null && method.DeclaringType.IsInstanceOfType(component))
                            .Cast<object>().ToArray();
                        if (!method.IsStatic && receivers.Length == 0)
                            continue;

                        foreach (var receiver in receivers)
                        {
                            await YieldIfNeeded();
                            var component = receiver as Component;
                            if (!method.IsStatic && component == null) continue;
                            var identity = type.FullName + "." + method.Name + "@" + (component == null ? "static" : ObjectIdentity(component));
                            if (!seen.Add(identity)) continue;
                            try
                            {
                                var result = method.Invoke(receiver, null);
                                invocations.Add(new
                                {
                                    attribute = attributeKind,
                                    type = type.FullName,
                                    method = method.Name,
                                    target = component == null ? null : ObjectsHelper.GetGameObjectPath(component.gameObject),
                                    returnValue = result == null ? null : result.ToString()
                                });
                            }
                            catch (TargetInvocationException ex)
                            {
                                var inner = ex.InnerException ?? ex;
                                return Response.Error("EDITOR_METHOD_FAILED", new
                                {
                                    attribute = attributeKind,
                                    type = type.FullName,
                                    method = method.Name,
                                    message = inner.Message
                                });
                            }
                            catch (Exception ex)
                            {
                                return Response.Error("EDITOR_METHOD_FAILED", new
                                {
                                    attribute = attributeKind,
                                    type = type.FullName,
                                    method = method.Name,
                                    message = ex.Message
                                });
                            }
                        }
                    }
                }
            }

            if (invocations.Count == 0)
                return Response.Error("EDITOR_METHOD_NOT_FOUND", new { menu_name, method_type = requested, target });

            return Response.Success($"Invoked {invocations.Count} editor method(s) for '{menu_name}'.", invocations);
        }

        private static string NormalizeMethodType(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Equals("auto", StringComparison.OrdinalIgnoreCase)) return "auto";
            if (value.Equals("context_menu", StringComparison.OrdinalIgnoreCase) || value.Equals("contextmenu", StringComparison.OrdinalIgnoreCase)) return "context_menu";
            if (value.Equals("create_menu", StringComparison.OrdinalIgnoreCase) || value.Equals("createmenu", StringComparison.OrdinalIgnoreCase)) return "create_menu";
            return null;
        }

        private static string GetAttributeKind(MethodInfo method, string menuName, string requested)
        {
            foreach (var attribute in method.GetCustomAttributes(true).OfType<Attribute>())
            {
                var typeName = attribute.GetType().Name;
                string kind = attribute is ContextMenu || typeName.Equals(ContextMenuAttributeName, StringComparison.Ordinal) ? "context_menu" :
                              typeName.Equals(CreateMenuAttributeName, StringComparison.Ordinal) ? "create_menu" : null;
                if (kind == null || (requested != "auto" && requested != kind)) continue;
                var label = ReadMenuLabel(attribute);
                if (label == null)
                {
                    try
                    {
                        var data = CustomAttributeData.GetCustomAttributes(method)
                            .FirstOrDefault(d => d.AttributeType == attribute.GetType());
                        if (data != null && data.ConstructorArguments.Count > 0)
                            label = data.ConstructorArguments[0].Value as string;
                    }
                    catch { }
                }
                if (string.Equals(label, menuName, StringComparison.Ordinal)) return kind;
            }
            return null;
        }

        private static string ReadMenuLabel(Attribute attribute)
        {
            if (attribute is ContextMenu contextMenu) return contextMenu.menuItem;
            var type = attribute.GetType();
            foreach (var name in new[] { "menuItem", "MenuItem", "menuName", "MenuName", "name", "Name", "path", "Path" })
            {
                var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.IgnoreCase);
                if (property != null && property.GetIndexParameters().Length == 0)
                {
                    try { return property.GetValue(attribute, null) as string; } catch { }
                }
                var field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.IgnoreCase);
                if (field != null)
                {
                    try { return field.GetValue(attribute) as string; } catch { }
                }
            }
            return null;
        }

        private static (List<Component> Objects, object Error) ResolveTargets(string target, string findMethod, bool includeInactive)
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                var selected = Selection.activeGameObject;
                return selected == null
                    ? (new List<Component>(), null)
                    : (selected.GetComponents<Component>().Where(c => c != null).ToList(), null);
            }
            var go = ObjectsHelper.FindObject(target, findMethod, includeInactive);
            if (go == null)
                return (new List<Component>(), Response.Error("TARGET_NOT_FOUND", new { target, find_method = findMethod }));
            return (go.GetComponents<Component>().Where(c => c != null).ToList(), null);
        }

        private static IEnumerable<Assembly> GetAssemblies()
        {
            return UnityAssemblyUtility.GetLoadedAssemblies().Where(a => !a.IsDynamic);
        }

        private static string ObjectIdentity(Component component)
        {
            return component == null ? "null" : ObjectIdHelper.GetSerializableId(component);
        }
    }
}
