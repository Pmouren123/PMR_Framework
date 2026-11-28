using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using CompilationPipeline = UnityEditor.Compilation.CompilationPipeline;
using UnityEngine;

internal static class PMR_DebugPanelUtility
{
    private static GUIStyle cardStyle;
    private static GUIStyle headingStyle;
    private static GUIStyle captionStyle;
    private static GUIStyle tagStyle;
    private static bool styledForDark;

    private static void EnsureStyles()
    {
        if (cardStyle != null && styledForDark == EditorGUIUtility.isProSkin) return;
        styledForDark = EditorGUIUtility.isProSkin;
        cardStyle = new GUIStyle(EditorStyles.helpBox)
        {
            padding = new RectOffset(12, 12, 10, 10),
            margin = new RectOffset(0, 0, 4, 8)
        };
        headingStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15, wordWrap = true };
        captionStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel);
        captionStyle.normal.textColor = styledForDark ? new Color(.64f, .68f, .73f) : new Color(.35f, .39f, .44f);
        tagStyle = new GUIStyle(EditorStyles.helpBox)
        {
            fontSize = 10, wordWrap = true,
            padding = new RectOffset(7, 7, 4, 4), margin = new RectOffset(0, 0, 4, 5)
        };
        tagStyle.normal.textColor = styledForDark ? new Color(.48f, .77f, 1f) : new Color(.12f, .36f, .6f);
    }

    public static GUIStyle CardStyle { get { EnsureStyles(); return cardStyle; } }
    public static GUIStyle HeadingStyle { get { EnsureStyles(); return headingStyle; } }
    public static GUIStyle CaptionStyle { get { EnsureStyles(); return captionStyle; } }

    public static void DrawHeader(Rect rect, string title, string subtitle)
    {
        EnsureStyles();
        EditorGUI.DrawRect(rect, styledForDark ? new Color(.15f, .17f, .20f) : new Color(.88f, .91f, .95f));
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3f, rect.height), new Color(.25f, .6f, .9f));
        GUI.Label(new Rect(rect.x + 14, rect.y + 9, rect.width - 108, 23), title, headingStyle);
        GUI.Label(new Rect(rect.x + 14, rect.y + 35, rect.width - 28, 20), subtitle, captionStyle);
        Rect stateRect = new Rect(rect.xMax - 88, rect.y + 12, 76, 20);
        GUI.Label(stateRect, Application.isPlaying ? "●  LIVE" : "○  EDIT", EditorStyles.centeredGreyMiniLabel);
    }

    public static void DrawHeader(string title, string subtitle)
    {
        DrawHeader(GUILayoutUtility.GetRect(0f, 64f, GUILayout.ExpandWidth(true)), title, subtitle);
    }

    public static void DrawBadge(string text, bool active = false)
    {
        Color previous = GUI.contentColor;
        if (active) GUI.contentColor = EditorGUIUtility.isProSkin ? new Color(.55f, .86f, .68f) : new Color(.12f, .45f, .24f);
        GUILayout.Label(text, EditorStyles.miniButton, GUILayout.ExpandWidth(false), GUILayout.Height(20));
        GUI.contentColor = previous;
    }

    public static void DrawTags(string tags)
    {
        if (string.IsNullOrWhiteSpace(tags)) return;
        EnsureStyles();
        GUILayout.Label(tags, tagStyle);
    }

    public static void DrawSection(string title, string detail = null)
    {
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        if (!string.IsNullOrEmpty(detail)) GUILayout.Label(detail, CaptionStyle);
        EditorGUILayout.Space(4);
    }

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

            // Plain C# Commands can share a file with their System, so GetClass()
            // and filename searches alone cannot locate them.
            if (script == null)
                script = LocateDeclaredScript(type);

            if (script != null)
                cache[type] = script;
        }

        return script != null;
    }

    private static MonoScript LocateDeclaredScript(Type type)
    {
        string typeName = type.Name.Split('`')[0];
        string declaration = @"\b(?:class|struct|interface|enum|record)\s+" + Regex.Escape(typeName) + @"\b";
        string namespacePattern = string.IsNullOrEmpty(type.Namespace) ? null :
            @"\bnamespace\s+" + Regex.Escape(type.Namespace) + @"\s*[{;]";
        MonoScript match = null;
        foreach (UnityEditor.Compilation.Assembly assembly in CompilationPipeline.GetAssemblies())
        {
            if (assembly.name != type.Assembly.GetName().Name)
                continue;

            foreach (string path in assembly.sourceFiles)
            {
                if (!File.Exists(path))
                    continue;
                string source = File.ReadAllText(path);
                if (source.IndexOf(typeName, StringComparison.Ordinal) < 0)
                    continue;
                // Ignore declarations mentioned only in comments or string literals.
                source = Regex.Replace(source,
                    "//[^\r\n]*|/\\*[\\s\\S]*?\\*/|@\"(?:\"\"|[^\"])*\"|\"(?:\\\\.|[^\"\\\\])*\"|'(?:\\\\.|[^'\\\\])*'", " ");
                if (!Regex.IsMatch(source, declaration) ||
                    namespacePattern != null && !Regex.IsMatch(source, namespacePattern))
                    continue;

                string assetPath = FileUtil.GetProjectRelativePath(path.Replace('\\', '/'));
                if (string.IsNullOrEmpty(assetPath))
                    assetPath = path.Replace('\\', '/');
                MonoScript candidate = AssetDatabase.LoadAssetAtPath<MonoScript>(assetPath);
                if (candidate == null)
                    continue;
                // Never choose an arbitrary file when declarations are ambiguous.
                if (match != null && match != candidate)
                    return null;
                match = candidate;
            }
        }
        return match;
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
