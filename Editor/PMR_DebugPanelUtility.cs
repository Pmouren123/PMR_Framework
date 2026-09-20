using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;

internal static class PMR_DebugPanelUtility
{
    public const int ScopeTabAll = 0;
    public const int ScopeTabGlobal = 1;
    public const int ScopeTabScene = 2;
    public const int ScopeTabEnabled = 3;

    public const string UnknownSceneName = "Unknown Scene";

    public static readonly string[] ScopeTabs = { "All", "Global", "Scene" };
    public static readonly string[] ScopeTabsWithEnabled = { "All", "Global", "Scene", "Enabled" };

    public static bool ContainsIgnoreCase(string source, string filter)
    {
        if (string.IsNullOrEmpty(filter))
            return true;

        return source != null && source.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static bool IsSystemAssembly(Assembly asm)
    {
        string name = asm?.FullName;
        if (string.IsNullOrWhiteSpace(name))
            return true;

        return name.StartsWith("System", StringComparison.Ordinal) ||
               name.StartsWith("Unity", StringComparison.Ordinal) ||
               name.StartsWith("Mono", StringComparison.Ordinal) ||
               name.StartsWith("mscorlib", StringComparison.Ordinal) ||
               name.StartsWith("netstandard", StringComparison.Ordinal) ||
               name.StartsWith("Microsoft", StringComparison.Ordinal) ||
               name.StartsWith("Bee", StringComparison.Ordinal) ||
               name.StartsWith("ExCSS", StringComparison.Ordinal) ||
               name.StartsWith("nunit", StringComparison.Ordinal) ||
               name.StartsWith("log4net", StringComparison.Ordinal) ||
               name.StartsWith("NuGet", StringComparison.Ordinal) ||
               name.StartsWith("ICSharpCode", StringComparison.Ordinal);
    }

    /// <summary>
    /// Unity 6.6+ prefers CurrentAssemblies over AppDomain.GetAssemblies (UAC0005).
    /// </summary>
    public static IReadOnlyList<Assembly> GetLoadedAssemblies()
    {
#if UNITY_6000_6_OR_NEWER
        return UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies();
#else
        return AppDomain.CurrentDomain.GetAssemblies();
#endif
    }

    /// <summary>
    /// Unity 6.3+ replaces InstanceID with EntityId. Keep the JSON id as a string on both APIs.
    /// </summary>
    public static string GetObjectId(UnityEngine.Object obj)
    {
        if (obj == null)
            return "0";

#if UNITY_6000_3_OR_NEWER
        return obj.GetEntityId().ToString();
#else
        return obj.GetInstanceID().ToString(CultureInfo.InvariantCulture);
#endif
    }

    public static bool TryLocateScript(Type type, Dictionary<Type, MonoScript> cache, out MonoScript script)
    {
        script = null;
        if (type == null || cache == null)
            return false;

        if (!cache.TryGetValue(type, out script))
        {
            string[] guids = AssetDatabase.FindAssets(type.Name + " t:MonoScript");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                MonoScript candidate = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (candidate != null && candidate.GetClass() == type)
                {
                    script = candidate;
                    break;
                }
            }

            cache[type] = script;
        }

        return script != null;
    }

    public static bool DrawSearchField(ref string searchFilter)
    {
        EditorGUI.BeginChangeCheck();
        searchFilter = EditorGUILayout.TextField(searchFilter, EditorStyles.toolbarSearchField, GUILayout.MinWidth(150f));
        bool changed = EditorGUI.EndChangeCheck();

        if (GUILayout.Button("X", EditorStyles.toolbarButton, GUILayout.Width(24f)))
        {
            if (!string.IsNullOrEmpty(searchFilter))
                changed = true;
            searchFilter = string.Empty;
            GUI.FocusControl(null);
        }

        return changed;
    }

    public static void DrawScriptButton(Type type, Dictionary<Type, MonoScript> cache, string logContext)
    {
        using (new EditorGUI.DisabledScope(type == null))
        {
            if (!GUILayout.Button("Script", EditorStyles.miniButton, GUILayout.Width(52f)))
                return;
        }

        if (type == null)
            return;

        if (!TryLocateScript(type, cache, out MonoScript script))
        {
            Debug.LogWarning($"[{logContext}] Script for '{type.FullName}' was not found.");
            return;
        }

        Selection.activeObject = script;
        EditorGUIUtility.PingObject(script);
    }

    public static bool MatchesScopeTab(int scopeTab, bool isSceneScope, bool isEnabled)
    {
        switch (scopeTab)
        {
            case ScopeTabGlobal:
                return !isSceneScope;
            case ScopeTabScene:
                return isSceneScope;
            case ScopeTabEnabled:
                return isEnabled;
            default:
                return true;
        }
    }

    public static string GetScopeLabel(bool isSceneScope, string sceneName)
    {
        return isSceneScope ? GetSceneScopeLabel(sceneName) : "Global";
    }

    public static string GetSceneScopeLabel(string sceneName)
    {
        return "Scene / " + NormalizeSceneName(sceneName);
    }

    public static string NormalizeSceneName(string sceneName)
    {
        return string.IsNullOrWhiteSpace(sceneName) ? UnknownSceneName : sceneName;
    }
}
