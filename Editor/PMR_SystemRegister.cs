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
    private GUIStyle TitleStyle => titleStyle ?? (titleStyle = new GUIStyle(EditorStyles.boldLabel));

    private readonly List<SystemEntry> entries = new List<SystemEntry>();
    private readonly Dictionary<Type, MonoScript> scriptCache = new Dictionary<Type, MonoScript>();

    private Vector2 systemScrollPosition;
    private Vector2 commandScrollPosition;
    private float systemColumnWidth = 380f;
    private bool resizingColumns;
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

        List<SystemEntry> visible = entries.Where(MatchesSearch).ToList();
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(GetSystemColumnWidth()), GUILayout.ExpandHeight(true)))
            {
                DrawColumnHeader("Runtime Systems", "当前运行时已注册的 System");
                systemScrollPosition = EditorGUILayout.BeginScrollView(systemScrollPosition, GUILayout.ExpandHeight(true));
                DrawSystemsColumn(visible);
                EditorGUILayout.EndScrollView();
            }

            DrawColumnSplitter();

            using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)))
            {
                DrawColumnHeader("Registered Commands", "按所属 System 查看已注册的 Command");
                commandScrollPosition = EditorGUILayout.BeginScrollView(commandScrollPosition, GUILayout.ExpandHeight(true));
                DrawCommandsColumn(visible);
                EditorGUILayout.EndScrollView();
            }
        }
    }

    private float GetSystemColumnWidth()
    {
        float maxWidth = Mathf.Max(320f, position.width - 260f);
        return Mathf.Clamp(systemColumnWidth, 260f, maxWidth);
    }

    private void DrawColumnSplitter()
    {
        Rect splitter = GUILayoutUtility.GetRect(2f, 2f, GUILayout.ExpandHeight(true));
        EditorGUIUtility.AddCursorRect(splitter, MouseCursor.ResizeHorizontal);

        EditorGUI.DrawRect(splitter, EditorGUIUtility.isProSkin
            ? new Color(0.16f, 0.16f, 0.16f)
            : new Color(0.72f, 0.72f, 0.72f));

        Event current = Event.current;
        if (current.type == EventType.MouseDown && current.button == 0 && splitter.Contains(current.mousePosition))
        {
            resizingColumns = true;
            current.Use();
        }
        else if (resizingColumns && current.type == EventType.MouseDrag && current.button == 0)
        {
            systemColumnWidth = current.mousePosition.x;
            Repaint();
            current.Use();
        }
        else if (resizingColumns && current.type == EventType.MouseUp)
        {
            resizingColumns = false;
            current.Use();
        }
    }

    private void DrawColumnHeader(string title, string subtitle)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        EditorGUILayout.LabelField(subtitle, EditorStyles.miniLabel);
        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(2f);
    }

    private void DrawSystemsColumn(List<SystemEntry> visible)
    {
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
                drewAny |= DrawGroup("Scene / " + group.Key, group);
        }
        else
        {
            EditorGUILayout.HelpBox("Runtime systems are visible in Play Mode.", MessageType.Info);
            return;
        }

        if (!drewAny)
            EditorGUILayout.HelpBox("No PMR_BaseSystem types match the current filter.", MessageType.Info);
    }

    private void DrawCommandsColumn(List<SystemEntry> visible)
    {
        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("Registered commands are visible in Play Mode.", MessageType.Info);
            return;
        }

        PMR_SystemMgr manager = FindSystemManager();
        foreach (SystemEntry entry in visible)
            entry.RefreshRegistration(manager);

        List<SystemEntry> systems = ApplyScopeFilter(visible.Where(entry => entry.Instance != null), true, true)
            .Where(entry => entry.Instance is PMR_BaseSystem)
            .OrderBy(entry => entry.Type.FullName)
            .ToList();
        bool drewAny = false;
        foreach (SystemEntry entry in systems)
        {
            PMR_BaseSystem host = (PMR_BaseSystem)entry.Instance;
            if (host.CommandCount == 0)
                continue;

            drewAny = true;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(entry.Type.Name, EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField($"{host.CommandCount}", EditorStyles.miniBoldLabel, GUILayout.Width(24f));
            EditorGUILayout.EndHorizontal();
            for (int i = 0; i < host.Commands.Count; i++)
            {
                ICommand command = host.Commands[i];
                if (command != null)
                {
                    EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
                    GUILayout.Label(command.GetType().Name, EditorStyles.miniLabel, GUILayout.ExpandWidth(true));
                    EditorGUILayout.EndHorizontal();

                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("执行", EditorStyles.miniButton, GUILayout.Width(38f)))
                        InvokeCommand(command, false);
                    if (GUILayout.Button("撤销", EditorStyles.miniButton, GUILayout.Width(38f)))
                        InvokeCommand(command, true);
                    PMR_DebugPanelUtility.DrawScriptButton(command.GetType(), scriptCache, "PMR Command Panel");
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndHorizontal();
                }
            }
            EditorGUILayout.EndVertical();
        }

        if (!drewAny)
            EditorGUILayout.HelpBox("No registered commands match the current filter.", MessageType.Info);
    }

    private static void InvokeCommand(ICommand command, bool undo)
    {
        if (command == null)
            return;

        try
        {
            if (undo)
                command.Undo();
            else
                command.Execute();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        if (DrawCompactSearchField())
            Repaint();

        scopeFilter = GUILayout.Toolbar(scopeFilter, PMR_DebugPanelUtility.ScopeTabs,
            EditorStyles.toolbarButton, GUILayout.Width(200f));

        if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(54f)))
            Refresh();

        EditorGUILayout.EndHorizontal();
    }

    private bool DrawCompactSearchField()
    {
        bool changed = false;
        EditorGUI.BeginChangeCheck();
        searchFilter = EditorGUILayout.TextField(searchFilter, EditorStyles.toolbarSearchField, GUILayout.MinWidth(80f));
        changed |= EditorGUI.EndChangeCheck();

        if (GUILayout.Button("X", EditorStyles.toolbarButton, GUILayout.Width(22f)))
        {
            if (!string.IsNullOrEmpty(searchFilter))
                changed = true;
            searchFilter = string.Empty;
            GUI.FocusControl(null);
        }

        return changed;
    }

    private bool DrawGroup(string title, IEnumerable<SystemEntry> source)
    {
        List<SystemEntry> systems = source.OrderBy(entry => entry.Type.FullName).ToList();
        if (systems.Count == 0)
            return false;

        EditorGUILayout.Space(2f);
        EditorGUILayout.LabelField($"{title} ({systems.Count})", TitleStyle);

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
        EditorGUILayout.LabelField($"P{priority}", EditorStyles.miniLabel, GUILayout.Width(28f));

        GUILayout.FlexibleSpace();
        PMR_DebugPanelUtility.DrawScriptButton(entry.Type, scriptCache, "PMR System Panel");

        if (entry.Instance is MonoBehaviour behaviour && behaviour != null &&
            GUILayout.Button("Object", EditorStyles.miniButton, GUILayout.Width(52f)))
        {
            Selection.activeGameObject = behaviour.gameObject;
            EditorGUIUtility.PingObject(behaviour.gameObject);
        }

        EditorGUILayout.EndHorizontal();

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

        bool wantScene = scopeFilter == PMR_DebugPanelUtility.ScopeTabScene;
        return source.Where(entry =>
            useRuntimeScope
                ? (entry.Registration.Scope == PMR_RegistrationScope.Scene) == wantScene
                : (entry.DeclaredScope == PMR_RegistrationScope.Scene) == wantScene);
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
