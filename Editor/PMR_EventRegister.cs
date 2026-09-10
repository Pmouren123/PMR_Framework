using System;
using System.Collections.Generic;
using System.Reflection;
using PMR;
using UnityEditor;
using UnityEngine;

public class PMR_EventRegister : EditorWindow
{
    private GUIStyle _titleStyle;
    private GUIStyle TitleStyle => _titleStyle ?? (_titleStyle = new GUIStyle(EditorStyles.boldLabel) { richText = true });

    private Vector2 scrollPosition;
    private readonly List<EventFieldInfo> eventInfos = new List<EventFieldInfo>();
    private readonly HashSet<string> expandedEvents = new HashSet<string>();
    private readonly Dictionary<Type, MonoScript> scriptCache = new Dictionary<Type, MonoScript>();

    private string searchFilter = string.Empty;
    private bool needsRefresh = true;
    private int scopeFilter;

    [MenuItem("PMR_Framework/Debug/事件统计")]
    public static void Open()
    {
        var window = GetWindow<PMR_EventRegister>("事件统计");
        window.Refresh();
        window.Show();
    }

    private void OnEnable()
    {
        Refresh();
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private void OnDisable()
    {
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
    }

    private void OnEditorUpdate()
    {
        if (Application.isPlaying)
            Repaint();
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode)
        {
            AllEventsClear();
            needsRefresh = true;
            Repaint();
        }
    }

    private void OnGUI()
    {
        DrawToolbar();

        if (needsRefresh)
        {
            needsRefresh = false;
            Refresh();
        }

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));

        var groups = new Dictionary<string, List<EventFieldInfo>>();
        for (int i = 0; i < eventInfos.Count; i++)
        {
            EventFieldInfo info = eventInfos[i];
            string centerName = info.DeclaringTypeName;

            if (!PMR_DebugPanelUtility.ContainsIgnoreCase(centerName, searchFilter) &&
                !PMR_DebugPanelUtility.ContainsIgnoreCase(info.FieldName, searchFilter))
            {
                continue;
            }

            if (!groups.ContainsKey(centerName))
                groups[centerName] = new List<EventFieldInfo>();

            groups[centerName].Add(info);
        }

        List<string> centerNames = new List<string>(groups.Keys);
        centerNames.Sort(StringComparer.Ordinal);

        if (groups.Count == 0)
        {
            EditorGUILayout.HelpBox(
                string.IsNullOrWhiteSpace(searchFilter)
                    ? "No PMR_Event / PMR_Event<T> fields found."
                    : "No matching events.",
                MessageType.Info);
        }

        for (int i = 0; i < centerNames.Count; i++)
            DrawEventCenterGroup(centerNames[i], groups[centerNames[i]]);

        EditorGUILayout.EndScrollView();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        if (PMR_DebugPanelUtility.DrawSearchField(ref searchFilter))
            Repaint();

        GUILayout.FlexibleSpace();

        scopeFilter = GUILayout.Toolbar(scopeFilter, PMR_DebugPanelUtility.ScopeTabs, EditorStyles.toolbarButton, GUILayout.Width(180f));

        if (Application.isPlaying)
        {
            string statsLabel = PMR_EventStats.Enabled ? "Disable Stats" : "Enable Stats";
            if (GUILayout.Button(statsLabel, EditorStyles.toolbarButton, GUILayout.Width(90f)))
                PMR_EventStats.Enabled = !PMR_EventStats.Enabled;

            if (GUILayout.Button("Clear", EditorStyles.toolbarButton, GUILayout.Width(60f)))
                AllEventsClear();
        }

        if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(70f)))
            Refresh();

        EditorGUILayout.EndHorizontal();
    }

    private void DrawEventCenterGroup(string centerName, List<EventFieldInfo> infos)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField($"<color=#FF9800>{centerName}</color>", TitleStyle);
        GUILayout.FlexibleSpace();
        Type declaringType = infos.Count > 0 ? infos[0].DeclaringType : null;
        PMR_DebugPanelUtility.DrawScriptButton(declaringType, scriptCache, "PMR Event Panel");
        EditorGUILayout.EndHorizontal();

        EditorGUI.indentLevel++;
        for (int i = 0; i < infos.Count; i++)
        {
            EventFieldInfo info = infos[i];
            IReadOnlyList<PMR_EventSubscriberInfo> subscribers = GetSubscribers(info.EventInstance);
            int globalCount = 0;
            int sceneCount = 0;
            bool hasVisibleSubscriber = false;
            var globalSubscribers = new List<PMR_EventSubscriberInfo>();
            var sceneSubscribers = new Dictionary<string, List<PMR_EventSubscriberInfo>>(StringComparer.Ordinal);

            for (int subscriberIndex = 0; subscriberIndex < subscribers.Count; subscriberIndex++)
            {
                PMR_EventSubscriberInfo subscriber = subscribers[subscriberIndex];
                if (subscriber.Scope == PMR_RegistrationScope.Global)
                {
                    globalCount++;
                    if (ShouldShowScope(PMR_RegistrationScope.Global))
                    {
                        globalSubscribers.Add(subscriber);
                        hasVisibleSubscriber = true;
                    }
                }
                else
                {
                    sceneCount++;
                    if (!ShouldShowScope(PMR_RegistrationScope.Scene))
                        continue;

                    string sceneName = string.IsNullOrWhiteSpace(subscriber.SceneName)
                        ? PMR_DebugPanelUtility.UnknownSceneName
                        : subscriber.SceneName;

                    if (!sceneSubscribers.TryGetValue(sceneName, out List<PMR_EventSubscriberInfo> list))
                    {
                        list = new List<PMR_EventSubscriberInfo>();
                        sceneSubscribers[sceneName] = list;
                    }

                    list.Add(subscriber);
                    hasVisibleSubscriber = true;
                }
            }

            if (scopeFilter == PMR_DebugPanelUtility.ScopeTabGlobal && globalCount == 0 ||
                scopeFilter == PMR_DebugPanelUtility.ScopeTabScene && sceneCount == 0)
                continue;

            EditorGUILayout.BeginHorizontal();

            string eventKey = info.DeclaringTypeName + "." + info.FieldName;
            bool expanded = expandedEvents.Contains(eventKey);
            bool nextExpanded = EditorGUILayout.Foldout(expanded, GetEventIcon(info) + " " + info.FieldName, true, EditorStyles.foldout);
            if (nextExpanded != expanded)
            {
                if (nextExpanded) expandedEvents.Add(eventKey);
                else expandedEvents.Remove(eventKey);
            }

            string typeLabel = info.IsGeneric ? $"<{info.GenericTypeName}>" : string.Empty;
            EditorGUILayout.LabelField(typeLabel, EditorStyles.label, GUILayout.Width(80f));

            if (Application.isPlaying && info.EventInstance != null)
            {
                object instance = info.EventInstance;
                int subCount = GetSubscriberCount(instance);
                int invokeCount = GetInvokeCount(instance);

                EditorGUILayout.LabelField($"Subscribers: {subCount}", GUILayout.Width(110f));
                EditorGUILayout.LabelField($"Invokes: {invokeCount}", GUILayout.Width(90f));
                EditorGUILayout.LabelField($"Global: {globalCount}", GUILayout.Width(80f));
                EditorGUILayout.LabelField($"Scene: {sceneCount}", GUILayout.Width(80f));
            }
            else
            {
                EditorGUILayout.LabelField("Cleared", EditorStyles.label);
            }

            EditorGUILayout.EndHorizontal();

            if (nextExpanded)
            {
                EditorGUI.indentLevel++;

                if (ShouldShowScope(PMR_RegistrationScope.Global))
                    DrawSubscriberGroup("Global", globalSubscribers);

                if (ShouldShowScope(PMR_RegistrationScope.Scene))
                {
                    List<string> sceneNames = new List<string>(sceneSubscribers.Keys);
                    sceneNames.Sort(StringComparer.Ordinal);
                    for (int sceneIndex = 0; sceneIndex < sceneNames.Count; sceneIndex++)
                        DrawSubscriberGroup("Scene / " + sceneNames[sceneIndex], sceneSubscribers[sceneNames[sceneIndex]]);
                }

                if (!hasVisibleSubscriber)
                    EditorGUILayout.LabelField(GetEmptySubscriberMessage(), EditorStyles.miniLabel);

                EditorGUI.indentLevel--;
            }
        }
        EditorGUI.indentLevel--;

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(4f);
    }

    private void DrawSubscriberGroup(string title, IReadOnlyList<PMR_EventSubscriberInfo> subscribers)
    {
        if (subscribers == null || subscribers.Count == 0)
            return;

        EditorGUILayout.LabelField($"{title} ({subscribers.Count})", EditorStyles.miniBoldLabel);
        EditorGUI.indentLevel++;
        for (int i = 0; i < subscribers.Count; i++)
            EditorGUILayout.LabelField(DescribeSubscriber(subscribers[i]), EditorStyles.miniLabel);
        EditorGUI.indentLevel--;
    }

    private bool ShouldShowScope(PMR_RegistrationScope scope)
    {
        return PMR_DebugPanelUtility.MatchesScopeTab(scopeFilter, scope == PMR_RegistrationScope.Scene, false);
    }

    private string GetEmptySubscriberMessage()
    {
        if (scopeFilter == PMR_DebugPanelUtility.ScopeTabGlobal)
            return "No global subscribers.";

        if (scopeFilter == PMR_DebugPanelUtility.ScopeTabScene)
            return "No scene subscribers.";

        return "No subscribers match the current filter.";
    }

    private static string DescribeSubscriber(PMR_EventSubscriberInfo subscriber)
    {
        string text = subscriber.MethodName;

        string targetLabel = FormatTarget(subscriber.Target);
        if (!string.IsNullOrEmpty(targetLabel))
            text += " | Target: " + targetLabel;

        string scopeLabel = PMR_DebugPanelUtility.GetScopeLabel(subscriber.Scope == PMR_RegistrationScope.Scene, subscriber.SceneName);
        text += " | Scope: " + scopeLabel;

        if (subscriber.RemainingInvocations > 0)
            text += " | Remaining: " + subscriber.RemainingInvocations;

        return text;
    }

    private static string FormatTarget(object target)
    {
        if (target == null)
            return string.Empty;

        if (target is UnityEngine.Object unityObject)
            return unityObject.name;

        return target.ToString();
    }

    private static string GetEventIcon(EventFieldInfo info)
    {
        return info.IsGeneric ? "EvT" : "Ev";
    }

    private void Refresh()
    {
        eventInfos.Clear();
        scriptCache.Clear();

        var assemblies = PMR_DebugPanelUtility.GetLoadedAssemblies();
        for (int i = 0; i < assemblies.Count; i++)
        {
            var asm = assemblies[i];
            if (PMR_DebugPanelUtility.IsSystemAssembly(asm))
                continue;

            Type[] types;
            try
            {
                types = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException)
            {
                continue;
            }

            for (int j = 0; j < types.Length; j++)
                ScanTypeFields(types[j]);
        }

        eventInfos.Sort((a, b) => string.Compare(a.DeclaringTypeName + a.FieldName, b.DeclaringTypeName + b.FieldName, StringComparison.Ordinal));
    }

    private void ScanTypeFields(Type type)
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var fields = type.GetFields(flags);

        for (int i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            var fieldType = field.FieldType;

            bool isPMREvent = false;
            bool isGeneric = false;
            string genericTypeName = string.Empty;
            object fieldValue = null;

            if (fieldType == typeof(PMR_Event))
            {
                isPMREvent = true;
                if (field.IsStatic)
                    fieldValue = field.GetValue(null);
            }
            else if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(PMR_Event<>))
            {
                isPMREvent = true;
                isGeneric = true;
                var genArgs = fieldType.GetGenericArguments();
                if (genArgs.Length > 0)
                    genericTypeName = genArgs[0].Name;

                if (field.IsStatic)
                    fieldValue = field.GetValue(null);
            }

            if (!isPMREvent)
                continue;

            eventInfos.Add(new EventFieldInfo
            {
                DeclaringTypeName = type.FullName ?? type.Name,
                DeclaringType = type,
                FieldName = field.Name,
                IsGeneric = isGeneric,
                GenericTypeName = genericTypeName,
                EventInstance = fieldValue,
            });
        }
    }

    private static int GetSubscriberCount(object eventInstance)
    {
        if (eventInstance == null) return 0;
        var prop = eventInstance.GetType().GetProperty("SubscriberCount", BindingFlags.Public | BindingFlags.Instance);
        if (prop != null)
            return (int)prop.GetValue(eventInstance);
        return 0;
    }

    private static int GetInvokeCount(object eventInstance)
    {
        if (eventInstance == null) return 0;
        var prop = eventInstance.GetType().GetProperty("InvokeCount", BindingFlags.Public | BindingFlags.Instance);
        if (prop != null)
            return (int)prop.GetValue(eventInstance);
        return 0;
    }

    private static IReadOnlyList<PMR_EventSubscriberInfo> GetSubscribers(object eventInstance)
    {
        if (eventInstance == null) return Array.Empty<PMR_EventSubscriberInfo>();
        var method = eventInstance.GetType().GetMethod("GetSubscribers", BindingFlags.Public | BindingFlags.Instance);
        return method?.Invoke(eventInstance, null) as IReadOnlyList<PMR_EventSubscriberInfo>
               ?? Array.Empty<PMR_EventSubscriberInfo>();
    }

    private void AllEventsClear()
    {
        for (int i = 0; i < eventInfos.Count; i++)
        {
            object instance = eventInfos[i].EventInstance;
            if (instance == null) continue;

            var method = instance.GetType().GetMethod("Clear", BindingFlags.Public | BindingFlags.Instance);
            method?.Invoke(instance, null);
        }
    }

    private class EventFieldInfo
    {
        public string DeclaringTypeName;
        public Type DeclaringType;
        public string FieldName;
        public bool IsGeneric;
        public string GenericTypeName;
        public object EventInstance;
    }
}
