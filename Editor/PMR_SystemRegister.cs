using System;
using System.Collections.Generic;
using System.Linq;
using PMR;
using PMR_System;
using UnityEditor;
using UnityEngine;

public class PMR_SystemRegister : EditorWindow
{
    private GUIStyle titleStyle;
    private GUIStyle TitleStyle => titleStyle ?? (titleStyle = new GUIStyle(EditorStyles.boldLabel) { richText = true });
    private readonly List<SystemEntry> entries = new List<SystemEntry>();
    private readonly Dictionary<Type, MonoScript> scriptCache = new Dictionary<Type, MonoScript>();
    private Vector2 scrollPosition;
    private string searchFilter = string.Empty;
    private int scopeFilter;
    private static readonly string[] ScopeFilters = { "All", "Global", "Scene" };

    [MenuItem("PMR_Framework/Debug/系统面板")]
    public static void Open()
    {
        var window = GetWindow<PMR_SystemRegister>("系统面板");
        window.Refresh();
        window.Show();
    }

    private void OnEnable()
    {
        Refresh();
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private void OnDisable() => EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        EditorApplication.delayCall += () =>
        {
            if (this == null) return;
            Refresh();
            Repaint();
        };
    }

    private void OnGUI()
    {
        DrawToolbar();
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));
        List<SystemEntry> visible = entries.Where(MatchesSearch).ToList();

        if (Application.isPlaying)
        {
            PMR_SystemMgr manager = FindSystemManager();
            foreach (SystemEntry entry in visible) entry.RefreshRegistration(manager);
            IEnumerable<SystemEntry> registered = visible.Where(entry => entry.Instance != null);
            if (scopeFilter != 0)
            {
                PMR_RegistrationScope expected = scopeFilter == 1 ? PMR_RegistrationScope.Global : PMR_RegistrationScope.Scene;
                registered = registered.Where(entry => entry.Registration.Scope == expected);
            }

            DrawGroup("Global", registered.Where(entry => entry.Registration.Scope == PMR_RegistrationScope.Global));
            foreach (var group in registered.Where(entry => entry.Registration.Scope == PMR_RegistrationScope.Scene)
                         .GroupBy(entry => string.IsNullOrEmpty(entry.Registration.SceneName) ? "Unknown Scene" : entry.Registration.SceneName)
                         .OrderBy(group => group.Key))
                DrawGroup("Scene: " + group.Key, group);
            if (scopeFilter == 0) DrawGroup("Not Registered", visible.Where(entry => entry.Instance == null));
        }
        else
        {
            EditorGUILayout.HelpBox("System definitions are collected from PMR_BaseSystem subclasses. Runtime state appears in Play Mode.", MessageType.Info);
            DrawGroup("System Definitions", visible);
        }

        if (visible.Count == 0) EditorGUILayout.HelpBox("No PMR_BaseSystem types match the current filter.", MessageType.Info);
        EditorGUILayout.EndScrollView();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        searchFilter = EditorGUILayout.TextField(searchFilter, EditorStyles.toolbarSearchField, GUILayout.MinWidth(150f));
        if (GUILayout.Button("X", EditorStyles.toolbarButton, GUILayout.Width(24f)))
        {
            searchFilter = string.Empty;
            GUI.FocusControl(null);
        }
        GUILayout.FlexibleSpace();
        using (new EditorGUI.DisabledScope(!Application.isPlaying))
            scopeFilter = GUILayout.Toolbar(scopeFilter, ScopeFilters, EditorStyles.toolbarButton, GUILayout.Width(180f));
        if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(60f))) Refresh();
        EditorGUILayout.EndHorizontal();
    }

    private void DrawGroup(string title, IEnumerable<SystemEntry> source)
    {
        List<SystemEntry> systems = source.OrderBy(entry => entry.Type.FullName).ToList();
        if (systems.Count == 0) return;
        EditorGUILayout.Space(3f);
        EditorGUILayout.LabelField($"<color=#FF9800>{title} ({systems.Count})</color>", TitleStyle);
        foreach (SystemEntry entry in systems) DrawEntry(entry);
    }

    private void DrawEntry(SystemEntry entry)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.BeginHorizontal();
        string state = entry.Instance == null ? "[--]" : entry.Instance.IsInitialized ? "[OK]" : "[  ]";
        EditorGUILayout.LabelField($"{state} {entry.Type.Name}", EditorStyles.boldLabel);
        if (entry.Instance != null)
        {
            EditorGUILayout.LabelField($"Prio: {entry.Instance.Priority}", GUILayout.Width(65f));
            EditorGUILayout.LabelField(entry.Instance.IsInitialized ? "Initialized" : "Registered", GUILayout.Width(76f));
        }
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Script", EditorStyles.miniButton, GUILayout.Width(52f))) LocateScript(entry.Type);
        if (entry.Instance is MonoBehaviour behaviour && behaviour != null && GUILayout.Button("Object", EditorStyles.miniButton, GUILayout.Width(52f)))
        {
            Selection.activeGameObject = behaviour.gameObject;
            EditorGUIUtility.PingObject(behaviour.gameObject);
        }
        EditorGUILayout.EndHorizontal();

        if (entry.Instance is MonoBehaviour component && component != null)
        {
            string scope = entry.Registration.Scope == PMR_RegistrationScope.Global ? "Global" : "Scene / " + entry.Registration.SceneName;
            EditorGUILayout.LabelField($"Scope: {scope} | Object Scene: {component.gameObject.scene.name} | Active: {component.gameObject.activeInHierarchy}", EditorStyles.miniLabel);
        }
        else EditorGUILayout.LabelField(entry.Type.FullName, EditorStyles.miniLabel);
        EditorGUILayout.EndVertical();
    }

    private bool MatchesSearch(SystemEntry entry)
    {
        if (string.IsNullOrEmpty(searchFilter)) return true;
        return entry.Type.Name.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
               entry.Type.FullName != null && entry.Type.FullName.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void Refresh()
    {
        entries.Clear();
        scriptCache.Clear();
        var runtimeSystems = new Dictionary<Type, ISystem>();
        PMR_SystemMgr manager = Application.isPlaying ? FindSystemManager() : null;
        if (manager != null)
            foreach (ISystem system in manager.Systems)
                if (system != null && !runtimeSystems.ContainsKey(system.GetType())) runtimeSystems.Add(system.GetType(), system);

        foreach (Type type in TypeCache.GetTypesDerivedFrom<PMR_BaseSystem>())
        {
            if (type.IsAbstract || type.IsGenericTypeDefinition) continue;
            runtimeSystems.TryGetValue(type, out ISystem instance);
            entries.Add(new SystemEntry(type, instance, manager));
        }
    }

    private static PMR_SystemMgr FindSystemManager()
    {
#if UNITY_2023_1_OR_NEWER
        PMR_Framework framework = UnityEngine.Object.FindAnyObjectByType<PMR_Framework>();
#else
        PMR_Framework framework = UnityEngine.Object.FindObjectOfType<PMR_Framework>();
#endif
        return framework != null ? framework.SystemMgr : null;
    }

    private void LocateScript(Type type)
    {
        if (!scriptCache.TryGetValue(type, out MonoScript script))
        {
            foreach (string guid in AssetDatabase.FindAssets(type.Name + " t:MonoScript"))
            {
                MonoScript candidate = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
                if (candidate != null && candidate.GetClass() == type) { script = candidate; break; }
            }
            scriptCache[type] = script;
        }
        if (script == null) { Debug.LogWarning($"[PMR System Panel] Script for '{type.FullName}' was not found."); return; }
        Selection.activeObject = script;
        EditorGUIUtility.PingObject(script);
    }

    private sealed class SystemEntry
    {
        public SystemEntry(Type type, ISystem instance, PMR_SystemMgr manager)
        {
            Type = type;
            Instance = instance;
            RefreshRegistration(manager);
        }
        public Type Type { get; }
        public ISystem Instance { get; }
        public PMR_SystemRegistrationInfo Registration { get; private set; }
        public void RefreshRegistration(PMR_SystemMgr manager)
        {
            Registration = Instance != null && manager != null
                ? manager.GetRegistration(Instance)
                : new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }
    }
}
