using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using PMR;
using PMR.Editor;
using PMR_Command;
using PMR_System;
using UnityEditor;
using UnityEngine;

public class PMR_SystemRegister : PMR_SearchTreeEditorWindow<PMR_SystemRegister.SystemEntry>
{
    private readonly Dictionary<Type, MonoScript> scriptCache = new Dictionary<Type, MonoScript>();
    private readonly Dictionary<ICommand, CommandInput> commandInputs = new Dictionary<ICommand, CommandInput>();
    private PMR_BaseSystem commandHost;
    private int scopeFilter;

    protected override float MinimumLeftPaneWidth => 260f;
    protected override float MinimumRightPaneWidth => 300f;
    protected override bool ShowPingButton => false;
    protected override bool ShowDeleteButton => false;
    protected override float WindowHeaderHeight => 24f;

    [MenuItem("PMR_Framework/Debug/System Panel")]
    public static void Open()
    {
        GetWindow<PMR_SystemRegister>("System Panel").Show();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    protected override void OnDisable()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.delayCall -= RefreshAfterPlayModeChange;
        commandInputs.Clear();
        commandHost = null;
        base.OnDisable();
    }

    private void OnInspectorUpdate()
    {
        if (Application.isPlaying)
            Repaint();
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        commandInputs.Clear();
        commandHost = null;
        EditorApplication.delayCall -= RefreshAfterPlayModeChange;
        EditorApplication.delayCall += RefreshAfterPlayModeChange;
    }

    private void RefreshAfterPlayModeChange()
    {
        if (this != null)
            ReloadTree();
    }

    protected override void DrawWindowHeader(Rect rect)
    {
        GUILayout.BeginArea(rect, EditorStyles.toolbar);
        using (new EditorGUILayout.HorizontalScope())
        {
            int nextScope = GUILayout.Toolbar(scopeFilter, PMR_DebugPanelUtility.ScopeTabs,
                EditorStyles.toolbarButton, GUILayout.Width(200f));
            if (nextScope != scopeFilter)
            {
                scopeFilter = nextScope;
                ReloadTree();
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label(Application.isPlaying
                ? "Select a System to load its Commands"
                : "Runtime systems are visible in Play Mode", EditorStyles.miniLabel);
        }
        GUILayout.EndArea();
    }

    protected override IEnumerable<PMR_SearchTreeNode<SystemEntry>> BuildTree()
    {
        PMR_SystemMgr manager = Application.isPlaying ? FindSystemManager() : null;
        if (manager == null)
            yield break;

        var groups = new Dictionary<string, PMR_SearchTreeNode<SystemEntry>>();
        foreach (ISystem system in manager.Systems.OrderBy(system => system?.GetType().FullName))
        {
            if (system == null || system is UnityEngine.Object destroyed && destroyed == null)
                continue;

            PMR_SystemRegistrationInfo registration = manager.GetRegistration(system);
            bool isScene = registration.Scope == PMR_RegistrationScope.Scene;
            if (!PMR_DebugPanelUtility.MatchesScopeTab(scopeFilter, isScene, false))
                continue;

            string sceneName = PMR_DebugPanelUtility.NormalizeSceneName(registration.SceneName);
            string groupKey = isScene ? "scene:" + sceneName : "global";
            if (!groups.TryGetValue(groupKey, out PMR_SearchTreeNode<SystemEntry> group))
            {
                group = PMR_SearchTreeNode<SystemEntry>.Group(groupKey, isScene ? "Scene / " + sceneName : "Global");
                groups.Add(groupKey, group);
            }

            Type type = system.GetType();
            string identity = system is UnityEngine.Object unityObject
                ? PMR_DebugPanelUtility.GetObjectId(unityObject)
                : RuntimeHelpers.GetHashCode(system).ToString();
            var entry = new SystemEntry(type, system, registration);
            var node = PMR_SearchTreeNode<SystemEntry>.Item("system:" + type.AssemblyQualifiedName + ":" + identity,
                (system.IsInitialized ? "[OK] " : "[  ] ") + type.Name, entry);
            node.SearchText = type.FullName + " " + sceneName;
            node.StatusText = "P" + system.Priority;
            group.Add(node);
        }

        foreach (PMR_SearchTreeNode<SystemEntry> group in groups.Values.OrderBy(group => group.Key, StringComparer.Ordinal))
            yield return group;
    }

    protected override void OnNodeSelected(PMR_SearchTreeNode<SystemEntry> node)
    {
        PMR_BaseSystem host = node?.Value?.Instance as PMR_BaseSystem;
        if (ReferenceEquals(commandHost, host))
            return;

        commandHost = host;
        commandInputs.Clear();
    }

    protected override void DrawDetailsToolbar(PMR_SearchTreeNode<SystemEntry> node)
    {
        SystemEntry entry = node?.Value;
        if (entry == null)
            return;

        PMR_DebugPanelUtility.DrawScriptButton(entry.Type, scriptCache, "PMR System Panel");
        if (entry.Instance is MonoBehaviour behaviour && behaviour != null &&
            GUILayout.Button("Object", EditorStyles.toolbarButton, GUILayout.Width(52f)))
        {
            Selection.activeGameObject = behaviour.gameObject;
            EditorGUIUtility.PingObject(behaviour.gameObject);
        }
    }

    protected override void DrawGroupEditor(PMR_SearchTreeNode<SystemEntry> group)
    {
        EditorGUILayout.LabelField(group.DisplayName, EditorStyles.boldLabel);
        EditorGUILayout.LabelField(group.Children.Count + " Systems");
        EditorGUILayout.HelpBox("Select a System on the left to load its registered Commands.", MessageType.Info);
    }

    protected override void DrawItemEditor(SystemEntry entry)
    {
        PMR_SystemMgr manager = Application.isPlaying ? FindSystemManager() : null;
        PMR_BaseSystem host = entry.Instance as PMR_BaseSystem;
        if (host == null || manager == null || !manager.IsRegistered(entry.Instance))
        {
            commandInputs.Clear();
            EditorGUILayout.HelpBox("This System is no longer available. Refresh the System list.", MessageType.Info);
            return;
        }

        EditorGUILayout.LabelField("Registered Commands", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Scope", PMR_DebugPanelUtility.GetScopeLabel(
            entry.Registration.Scope == PMR_RegistrationScope.Scene, entry.Registration.SceneName));
        EditorGUILayout.LabelField("State", host.IsInitialized ? "Initialized" : "Not initialized");
        EditorGUILayout.LabelField("Count", host.CommandCount.ToString());
        if (host.CommandCount == 0)
        {
            commandInputs.Clear();
            EditorGUILayout.HelpBox("This System has no registered Commands.", MessageType.Info);
            return;
        }

        foreach (ICommand stale in commandInputs.Keys.Where(command => !host.HasCommand(command)).ToArray())
            commandInputs.Remove(stale);

        IReadOnlyList<ICommand> commands = host.Commands;
        for (int commandIndex = 0; commandIndex < commands.Count; commandIndex++)
        {
            ICommand command = commands[commandIndex];
            if (command != null)
                DrawCommand(host, command);
        }
    }

    private void DrawCommand(PMR_BaseSystem host, ICommand command)
    {
        if (!commandInputs.TryGetValue(command, out CommandInput input))
        {
            input = new CommandInput(command.GetType());
            commandInputs.Add(command, input);
        }

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField(command.GetType().Name, EditorStyles.boldLabel);
            bool canExecute = input.ArgumentType == null || DrawArgument(input);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!canExecute))
                {
                    if (GUILayout.Button("Execute", EditorStyles.miniButton, GUILayout.Width(62f)))
                        QueueCommand(host, command, input, false);
                }

                if (GUILayout.Button("Undo", EditorStyles.miniButton, GUILayout.Width(52f)))
                    QueueCommand(host, command, input, true);
                if (command.GetType().IsDefined(typeof(RegisterCommandAttribute), false) &&
                    PMR_DebugPanelUtility.TryLocateScript(command.GetType(), scriptCache, out _))
                    PMR_DebugPanelUtility.DrawScriptButton(command.GetType(), scriptCache, "PMR Command Panel");
                GUILayout.FlexibleSpace();
            }
        }
    }

    private static bool DrawArgument(CommandInput input)
    {
        Type type = input.ArgumentType;
        EditorGUILayout.LabelField("Parameter type", type.FullName ?? type.Name);
        if (!input.IsSupported)
        {
            EditorGUILayout.HelpBox("No parameter editor is available for this type. Execute it from code with a typed value.", MessageType.Info);
            return false;
        }

        object value = input.Value;
        if (type == typeof(string)) value = EditorGUILayout.TextField("Parameter", (string)value);
        else if (type == typeof(bool)) value = EditorGUILayout.Toggle("Parameter", (bool)value);
        else if (type == typeof(int)) value = EditorGUILayout.IntField("Parameter", (int)value);
        else if (type == typeof(long)) value = EditorGUILayout.LongField("Parameter", (long)value);
        else if (type == typeof(float)) value = EditorGUILayout.FloatField("Parameter", (float)value);
        else if (type == typeof(double)) value = EditorGUILayout.DoubleField("Parameter", (double)value);
        else if (type == typeof(Vector2)) value = EditorGUILayout.Vector2Field("Parameter", (Vector2)value);
        else if (type == typeof(Vector3)) value = EditorGUILayout.Vector3Field("Parameter", (Vector3)value);
        else if (type == typeof(Vector4)) value = EditorGUILayout.Vector4Field("Parameter", (Vector4)value);
        else if (type == typeof(Vector2Int)) value = EditorGUILayout.Vector2IntField("Parameter", (Vector2Int)value);
        else if (type == typeof(Vector3Int)) value = EditorGUILayout.Vector3IntField("Parameter", (Vector3Int)value);
        else if (type == typeof(Color)) value = EditorGUILayout.ColorField("Parameter", (Color)value);
        else if (type == typeof(Rect)) value = EditorGUILayout.RectField("Parameter", (Rect)value);
        else if (type == typeof(Bounds)) value = EditorGUILayout.BoundsField("Parameter", (Bounds)value);
        else if (type.IsEnum) value = EditorGUILayout.EnumPopup("Parameter", (Enum)value);
        else value = EditorGUILayout.ObjectField("Parameter", value as UnityEngine.Object, type, true);

        input.Value = value;
        return true;
    }

    private void QueueCommand(PMR_BaseSystem host, ICommand command, CommandInput input, bool undo)
    {
        object argument = input.Value;
        EditorApplication.delayCall += () =>
        {
            PMR_SystemMgr manager = Application.isPlaying ? FindSystemManager() : null;
            if (this == null || host == null || manager == null || !manager.IsRegistered(host) || !host.HasCommand(command))
                return;

            try
            {
                if (undo)
                    command.Undo();
                else if (input.ExecuteMethod != null)
                    input.ExecuteMethod.Invoke(command, new[] { argument });
                else
                    command.Execute();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception is TargetInvocationException invocation && invocation.InnerException != null
                    ? invocation.InnerException : exception);
            }

            Repaint();
        };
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

    private sealed class CommandInput
    {
        public CommandInput(Type commandType)
        {
            Type contract = commandType.GetInterfaces().FirstOrDefault(type =>
                type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ICommand<>));
            if (contract == null)
                return;

            ArgumentType = contract.GetGenericArguments()[0];
            ExecuteMethod = contract.GetMethod(nameof(ICommand.Execute), new[] { ArgumentType });
            IsSupported = ArgumentType == typeof(string) || ArgumentType == typeof(bool) ||
                ArgumentType == typeof(int) || ArgumentType == typeof(long) ||
                ArgumentType == typeof(float) || ArgumentType == typeof(double) ||
                ArgumentType == typeof(Vector2) || ArgumentType == typeof(Vector3) || ArgumentType == typeof(Vector4) ||
                ArgumentType == typeof(Vector2Int) || ArgumentType == typeof(Vector3Int) ||
                ArgumentType == typeof(Color) || ArgumentType == typeof(Rect) || ArgumentType == typeof(Bounds) ||
                ArgumentType.IsEnum || typeof(UnityEngine.Object).IsAssignableFrom(ArgumentType);
            if (IsSupported)
                Value = ArgumentType == typeof(string) ? string.Empty :
                    ArgumentType.IsValueType ? Activator.CreateInstance(ArgumentType) : null;
        }

        public Type ArgumentType { get; }
        public MethodInfo ExecuteMethod { get; }
        public bool IsSupported { get; }
        public object Value { get; set; }
    }

    public sealed class SystemEntry
    {
        public SystemEntry(Type type, ISystem instance, PMR_SystemRegistrationInfo registration)
        {
            Type = type;
            Instance = instance;
            Registration = registration;
        }

        public Type Type { get; }
        public ISystem Instance { get; }
        public PMR_SystemRegistrationInfo Registration { get; }
    }
}
