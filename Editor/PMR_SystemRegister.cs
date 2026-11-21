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
    protected override float WindowHeaderHeight => 90f;

    [MenuItem("PMR_Framework/Debug/System Panel")]
    public static void Open()
    {
        GetWindow<PMR_SystemRegister>("System Panel").Show();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        minSize = new Vector2(640f, 360f);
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
        PMR_DebugPanelUtility.DrawHeader(new Rect(rect.x, rect.y, rect.width, 64f),
            "Systems & Commands", "Inspect runtime systems · test registered commands");
        GUILayout.BeginArea(new Rect(rect.x, rect.y + 66f, rect.width, 24f), EditorStyles.toolbar);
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
            if (rect.width > 760f) GUILayout.Label(Application.isPlaying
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
                "[" + (system is PMR_BaseSystem host ? host.CommandCount : 0) + "] " + type.Name, entry);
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

        EditorGUILayout.Space(8);
        using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
        {
            GUILayout.Label(entry.Type.Name, PMR_DebugPanelUtility.HeadingStyle);
            GUILayout.Label(PMR_DebugPanelUtility.GetScopeLabel(
                entry.Registration.Scope == PMR_RegistrationScope.Scene, entry.Registration.SceneName),
                PMR_DebugPanelUtility.CaptionStyle);
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("挂载对象", host.gameObject, typeof(GameObject), true);
            GUILayout.Label("层级路径：" + GetHierarchyPath(host.transform),
                EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                PMR_DebugPanelUtility.DrawBadge(host.IsInitialized ? "Initialized" : "Registered", host.IsInitialized);
                PMR_DebugPanelUtility.DrawBadge(host.CommandCount + " commands");
                GUILayout.FlexibleSpace();
            }
        }
        PMR_DebugPanelUtility.DrawSection("Commands", "Select parameters, then execute an operation or undo its saved state.");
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

    private static string GetHierarchyPath(Transform target)
    {
        var names = new Stack<string>();
        for (Transform current = target; current != null; current = current.parent)
            names.Push(current.name);
        return string.Join("/", names);
    }

    private void DrawCommand(PMR_BaseSystem host, ICommand command)
    {
        if (!commandInputs.TryGetValue(command, out CommandInput input))
        {
            input = new CommandInput(command.GetType());
            commandInputs.Add(command, input);
        }

        using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
        {
            GUILayout.Label(input.Title, PMR_DebugPanelUtility.HeadingStyle);
            if (input.Title != command.GetType().Name)
                GUILayout.Label(command.GetType().Name, PMR_DebugPanelUtility.CaptionStyle);
            PMR_DebugPanelUtility.DrawTags(input.Tags);
            if (!string.IsNullOrWhiteSpace(input.Instruction))
                GUILayout.Label(input.Instruction, EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space(8);
            bool canExecute = DrawCommandFields(command, input);
            if (input.ArgumentType != null)
                canExecute &= DrawArgument(input);
            EditorGUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!canExecute))
                {
                    Color previous = GUI.backgroundColor;
                    GUI.backgroundColor = EditorGUIUtility.isProSkin ? new Color(.35f, .65f, .95f) : new Color(.65f, .82f, 1f);
                    bool execute = GUILayout.Button(new GUIContent("Execute", "Execute this command using the parameter above"), GUILayout.Width(92f), GUILayout.Height(26f));
                    GUI.backgroundColor = previous;
                    if (execute)
                        QueueCommand(host, command, input, false);
                }

                if (GUILayout.Button(new GUIContent("Undo", "Call the command's own Undo implementation"), GUILayout.Width(64f), GUILayout.Height(26f)))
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
        GUILayout.Label("PARAMETER · " + (type.FullName ?? type.Name), PMR_DebugPanelUtility.CaptionStyle);
        if (!input.IsSupported)
        {
            EditorGUILayout.HelpBox("No parameter editor is available for this type. Execute it from code with a typed value.", MessageType.Info);
            return false;
        }

        input.Value = DrawParameterValue("Parameter", type, input.Value);
        return true;
    }

    private static bool DrawCommandFields(ICommand command, CommandInput input)
    {
        bool supported = true;
        foreach (FieldInfo field in input.Fields)
        {
            CommandParameterAttribute attribute = field.GetCustomAttribute<CommandParameterAttribute>();
            string label = string.IsNullOrWhiteSpace(attribute.Label)
                ? ObjectNames.NicifyVariableName(field.Name) : attribute.Label;
            if (field.IsInitOnly || !IsSupportedParameterType(field.FieldType))
            {
                EditorGUILayout.HelpBox(label + ": the field must be writable and use a supported parameter type.", MessageType.Info);
                supported = false;
                continue;
            }

            EditorGUI.BeginChangeCheck();
            object value = DrawParameterValue(label, field.FieldType, field.GetValue(command));
            if (EditorGUI.EndChangeCheck())
                field.SetValue(command, value);
        }
        return supported;
    }

    private static bool IsSupportedParameterType(Type type)
    {
        return type == typeof(string) || type == typeof(bool) ||
            type == typeof(int) || type == typeof(long) || type == typeof(float) || type == typeof(double) ||
            type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4) ||
            type == typeof(Vector2Int) || type == typeof(Vector3Int) ||
            type == typeof(Color) || type == typeof(Rect) || type == typeof(Bounds) ||
            type.IsEnum || typeof(UnityEngine.Object).IsAssignableFrom(type);
    }

    private static object DrawParameterValue(string label, Type type, object value)
    {
        if (type == typeof(string)) value = EditorGUILayout.TextField(label, (string)value ?? string.Empty);
        else if (type == typeof(bool)) value = EditorGUILayout.Toggle(label, (bool)value);
        else if (type == typeof(int)) value = EditorGUILayout.IntField(label, (int)value);
        else if (type == typeof(long)) value = EditorGUILayout.LongField(label, (long)value);
        else if (type == typeof(float)) value = EditorGUILayout.FloatField(label, (float)value);
        else if (type == typeof(double)) value = EditorGUILayout.DoubleField(label, (double)value);
        else if (type == typeof(Vector2)) value = EditorGUILayout.Vector2Field(label, (Vector2)value);
        else if (type == typeof(Vector3)) value = EditorGUILayout.Vector3Field(label, (Vector3)value);
        else if (type == typeof(Vector4)) value = EditorGUILayout.Vector4Field(label, (Vector4)value);
        else if (type == typeof(Vector2Int)) value = EditorGUILayout.Vector2IntField(label, (Vector2Int)value);
        else if (type == typeof(Vector3Int)) value = EditorGUILayout.Vector3IntField(label, (Vector3Int)value);
        else if (type == typeof(Color)) value = EditorGUILayout.ColorField(label, (Color)value);
        else if (type == typeof(Rect)) value = EditorGUILayout.RectField(label, (Rect)value);
        else if (type == typeof(Bounds)) value = EditorGUILayout.BoundsField(label, (Bounds)value);
        else if (type.IsEnum) value = EditorGUILayout.EnumPopup(label, (Enum)value);
        else value = EditorGUILayout.ObjectField(label, value as UnityEngine.Object, type, true);

        return value;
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
            var fields = new List<FieldInfo>();
            for (Type current = commandType; current != null; current = current.BaseType)
            {
                fields.InsertRange(0, current.GetFields(BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(field => field.IsDefined(typeof(CommandParameterAttribute), false))
                    .OrderBy(field => field.MetadataToken));
            }
            Fields = fields.ToArray();
            CommandInstructionAttribute instruction = commandType.GetCustomAttribute<CommandInstructionAttribute>(true);
            Title = string.IsNullOrWhiteSpace(instruction?.Title) ? commandType.Name : instruction.Title;
            Instruction = instruction?.Instruction;
            Tags = string.Join(" / ", commandType.GetCustomAttributes<CommandTagAttribute>(true)
                .Select(attribute => attribute.Tag)
                .Where(tag => !string.IsNullOrWhiteSpace(tag))
                .Distinct());

            Type contract = commandType.GetInterfaces().FirstOrDefault(type =>
                type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ICommand<>));
            if (contract == null)
                return;

            ArgumentType = contract.GetGenericArguments()[0];
            ExecuteMethod = contract.GetMethod(nameof(ICommand.Execute), new[] { ArgumentType });
            IsSupported = IsSupportedParameterType(ArgumentType);
            if (IsSupported)
                Value = ArgumentType == typeof(string) ? string.Empty :
                    ArgumentType.IsValueType ? Activator.CreateInstance(ArgumentType) : null;
        }

        public FieldInfo[] Fields { get; }
        public string Title { get; }
        public string Instruction { get; }
        public string Tags { get; }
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
