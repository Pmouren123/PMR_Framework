using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PMR;
using PMR_Command;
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

    [MenuItem("PMR_Framework/Debug/System Panel")]
    public static void Open()
    {
        var window = GetWindow<PMR_SystemRegister>("System Panel");
        window.Refresh();
        window.Show();
    }

    private void OnEnable()
    {
        Refresh();
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private void OnDisable()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
    }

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
        bool drewAny = false;

        if (Application.isPlaying)
        {
            PMR_SystemMgr manager = FindSystemManager();
            foreach (SystemEntry entry in visible)
                entry.RefreshRegistration(manager);

            IEnumerable<SystemEntry> runtimeEntries = ApplyScopeFilter(visible.Where(entry => entry.Instance != null), true, true);

            drewAny |= DrawGroup("Global", runtimeEntries.Where(entry => entry.Registration.Scope == PMR_RegistrationScope.Global));

            foreach (var group in runtimeEntries
                         .Where(entry => entry.Registration.Scope == PMR_RegistrationScope.Scene)
                         .GroupBy(entry => PMR_DebugPanelUtility.NormalizeSceneName(entry.Registration.SceneName))
                         .OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                drewAny |= DrawGroup("Scene / " + group.Key, group);
            }
        }
        else
        {
            visible = ApplyScopeFilter(visible, false, false).ToList();
            EditorGUILayout.HelpBox("Systems are grouped by Global / Scene scope. Runtime registration is visible only in Play Mode.", MessageType.Info);
            drewAny |= DrawGroup("Global Definitions", visible.Where(entry => entry.DeclaredScope == PMR_RegistrationScope.Global));
            drewAny |= DrawGroup("Scene Definitions", visible.Where(entry => entry.DeclaredScope == PMR_RegistrationScope.Scene));
        }

        if (!drewAny)
        {
            if (scopeFilter == PMR_DebugPanelUtility.ScopeTabEnabled && !Application.isPlaying)
                EditorGUILayout.HelpBox("Enabled only shows initialized systems in Play Mode.", MessageType.Info);
            else if (scopeFilter == PMR_DebugPanelUtility.ScopeTabEnabled)
                EditorGUILayout.HelpBox("No initialized systems match the current filter.", MessageType.Info);
            else
                EditorGUILayout.HelpBox("No PMR_BaseSystem types match the current filter.", MessageType.Info);
        }

        EditorGUILayout.EndScrollView();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        if (PMR_DebugPanelUtility.DrawSearchField(ref searchFilter))
            Repaint();

        GUILayout.FlexibleSpace();

        scopeFilter = GUILayout.Toolbar(scopeFilter, PMR_DebugPanelUtility.ScopeTabsWithEnabled, EditorStyles.toolbarButton, GUILayout.Width(280f));

        if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(60f)))
            Refresh();

        EditorGUILayout.EndHorizontal();
    }

    private bool DrawGroup(string title, IEnumerable<SystemEntry> source)
    {
        List<SystemEntry> systems = source.OrderBy(entry => entry.Type.FullName).ToList();
        if (systems.Count == 0)
            return false;

        EditorGUILayout.Space(3f);
        EditorGUILayout.LabelField($"<color=#FF9800>{title} ({systems.Count})</color>", TitleStyle);

        for (int i = 0; i < systems.Count; i++)
            DrawEntry(systems[i]);

        return true;
    }

    private void DrawEntry(SystemEntry entry)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.BeginHorizontal();

        string state = entry.Instance == null ? "[--]" : entry.Instance.IsInitialized ? "[OK]" : "[  ]";
        EditorGUILayout.LabelField($"{state} {entry.Type.Name}", EditorStyles.boldLabel);

        int priority = entry.Instance != null ? entry.Instance.Priority : entry.DeclaredPriority;
        EditorGUILayout.LabelField($"Prio: {priority}", GUILayout.Width(65f));

        if (entry.Instance != null)
            EditorGUILayout.LabelField(entry.Instance.IsInitialized ? "Initialized" : "Registered", GUILayout.Width(90f));
        else
            EditorGUILayout.LabelField(entry.HasDeclaredScopeAttribute ? "Declared" : "Definition", GUILayout.Width(90f));

        GUILayout.FlexibleSpace();
        PMR_DebugPanelUtility.DrawScriptButton(entry.Type, scriptCache, "PMR System Panel");

        if (entry.Instance is MonoBehaviour behaviour && behaviour != null &&
            GUILayout.Button("Object", EditorStyles.miniButton, GUILayout.Width(52f)))
        {
            Selection.activeGameObject = behaviour.gameObject;
            EditorGUIUtility.PingObject(behaviour.gameObject);
        }

        EditorGUILayout.EndHorizontal();

        if (entry.Instance is MonoBehaviour component && component != null)
        {
            string runtimeScope = PMR_DebugPanelUtility.GetScopeLabel(entry.Registration.Scope == PMR_RegistrationScope.Scene, entry.Registration.SceneName);
            string declaredScope = PMR_DebugPanelUtility.GetScopeLabel(entry.DeclaredScope == PMR_RegistrationScope.Scene, string.Empty);
            EditorGUILayout.LabelField($"Runtime: {runtimeScope} | Declared: {declaredScope}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Object Scene: {component.gameObject.scene.name} | Active: {component.gameObject.activeInHierarchy}", EditorStyles.miniLabel);
            if (entry.Instance is PMR_BaseSystem host && host.CommandCount > 0)
                EditorGUILayout.LabelField("Commands: " + FormatCommandNames(host), EditorStyles.miniLabel);
        }
        else
        {
            string declaredScope = PMR_DebugPanelUtility.GetScopeLabel(entry.DeclaredScope == PMR_RegistrationScope.Scene, string.Empty);
            EditorGUILayout.LabelField($"Declared: {declaredScope} | Priority: {entry.DeclaredPriority}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField(entry.Type.FullName, EditorStyles.miniLabel);
        }

        EditorGUILayout.EndVertical();
    }

    private bool MatchesSearch(SystemEntry entry)
    {
        if (string.IsNullOrEmpty(searchFilter))
            return true;

        return PMR_DebugPanelUtility.ContainsIgnoreCase(entry.Type.Name, searchFilter) ||
               PMR_DebugPanelUtility.ContainsIgnoreCase(entry.Type.FullName, searchFilter);
    }

    private void Refresh()
    {
        entries.Clear();
        scriptCache.Clear();

        var registeredTypes = new HashSet<Type>();
        PMR_SystemMgr manager = Application.isPlaying ? FindSystemManager() : null;
        if (manager != null)
        {
            foreach (ISystem system in manager.Systems)
            {
                if (system == null) continue;
                registeredTypes.Add(system.GetType());
                entries.Add(new SystemEntry(system.GetType(), system, manager));
            }
        }

        foreach (Type type in TypeCache.GetTypesDerivedFrom<PMR_BaseSystem>())
        {
            if (type.IsAbstract || type.IsGenericTypeDefinition) continue;
            if (!registeredTypes.Contains(type))
                entries.Add(new SystemEntry(type, null, manager));
        }
    }

    private IEnumerable<SystemEntry> ApplyScopeFilter(IEnumerable<SystemEntry> source, bool useRuntimeScope, bool isPlaying)
    {
        if (scopeFilter == PMR_DebugPanelUtility.ScopeTabAll)
            return source;

        if (scopeFilter == PMR_DebugPanelUtility.ScopeTabEnabled)
        {
            return isPlaying
                ? source.Where(entry => entry.Instance != null && entry.Instance.IsInitialized)
                : Enumerable.Empty<SystemEntry>();
        }

        bool wantScene = scopeFilter == PMR_DebugPanelUtility.ScopeTabScene;
        return source.Where(entry =>
            useRuntimeScope
                ? (entry.Registration.Scope == PMR_RegistrationScope.Scene) == wantScene
                : (entry.DeclaredScope == PMR_RegistrationScope.Scene) == wantScene);
    }

    private static string FormatCommandNames(PMR_BaseSystem host)
    {
        var names = new List<string>(host.CommandCount);
        IReadOnlyList<ICommand> commands = host.Commands;
        for (int i = 0; i < commands.Count; i++)
        {
            if (commands[i] != null)
                names.Add(commands[i].GetType().Name);
        }

        return string.Join(", ", names);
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

    private sealed class SystemEntry
    {
        public SystemEntry(Type type, ISystem instance, PMR_SystemMgr manager)
        {
            Type = type;
            Instance = instance;
            RefreshMetadata();
            RefreshRegistration(manager);
        }

        public Type Type { get; }
        public ISystem Instance { get; }
        public PMR_SystemRegistrationInfo Registration { get; private set; }
        public PMR_RegistrationScope DeclaredScope { get; private set; }
        public int DeclaredPriority { get; private set; }
        public bool HasDeclaredScopeAttribute { get; private set; }

        public void RefreshRegistration(PMR_SystemMgr manager)
        {
            Registration = Instance != null && manager != null
                ? manager.GetRegistration(Instance)
                : new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        private void RefreshMetadata()
        {
            PMR_SystemScopeAttribute scopeAttribute = Type.GetCustomAttribute<PMR_SystemScopeAttribute>(true);
            PMR_SystemOrderAttribute orderAttribute = Type.GetCustomAttribute<PMR_SystemOrderAttribute>(true);

            HasDeclaredScopeAttribute = scopeAttribute != null;
            DeclaredScope = scopeAttribute != null ? scopeAttribute.Scope : PMR_RegistrationScope.Global;
            DeclaredPriority = orderAttribute != null ? orderAttribute.Priority : 0;
        }
    }
}
