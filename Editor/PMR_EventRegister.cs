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
    private List<EventFieldInfo> eventInfos = new List<EventFieldInfo>();
    private string searchFilter = string.Empty;
    private bool needsRefresh = true;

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
        {
            Repaint();
        }
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode)
        {
            AllEventsClear();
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
            var info = eventInfos[i];
            string centerName = info.DeclaringTypeName;

            if (!string.IsNullOrWhiteSpace(searchFilter))
            {
                if (!centerName.ToLower().Contains(searchFilter.ToLower()) &&
                    !info.FieldName.ToLower().Contains(searchFilter.ToLower()))
                {
                    continue;
                }
            }

            if (!groups.ContainsKey(centerName))
            {
                groups[centerName] = new List<EventFieldInfo>();
            }
            groups[centerName].Add(info);
        }

        if (groups.Count == 0)
        {
            EditorGUILayout.HelpBox(
                string.IsNullOrWhiteSpace(searchFilter)
                    ? "未发现任何 PMR_Event / PMR_Event<T> 字段。"
                    : "没有匹配的事件。",
                MessageType.Info);
        }

        foreach (var kvp in groups)
        {
            DrawEventCenterGroup(kvp.Key, kvp.Value);
        }

        EditorGUILayout.EndScrollView();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        EditorGUI.BeginChangeCheck();
        searchFilter = EditorGUILayout.TextField(searchFilter, EditorStyles.toolbarSearchField, GUILayout.MinWidth(150f));
        if (EditorGUI.EndChangeCheck())
        {
            Repaint();
        }

        if (GUILayout.Button("X", EditorStyles.toolbarButton, GUILayout.Width(24f)))
        {
            searchFilter = string.Empty;
            GUI.FocusControl(null);
            Repaint();
        }

        GUILayout.FlexibleSpace();

        if (Application.isPlaying)
        {
            string statsLabel = PMR_EventStats.Enabled ? "关闭统计" : "开启统计";
            if (GUILayout.Button(statsLabel, EditorStyles.toolbarButton, GUILayout.Width(70f)))
            {
                PMR_EventStats.Enabled = !PMR_EventStats.Enabled;
            }

            if (GUILayout.Button("清零统计", EditorStyles.toolbarButton, GUILayout.Width(70f)))
            {
                AllEventsClear();
            }
        }

        if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(60f)))
        {
            Refresh();
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawEventCenterGroup(string centerName, List<EventFieldInfo> infos)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUILayout.LabelField($"<color=#FF9800>{centerName}</color>", TitleStyle);

        EditorGUI.indentLevel++;
        for (int i = 0; i < infos.Count; i++)
        {
            var info = infos[i];
            EditorGUILayout.BeginHorizontal();

            EditorGUILayout.LabelField(GetEventIcon(info), GUILayout.Width(18f));
            EditorGUILayout.LabelField(info.FieldName, GUILayout.MinWidth(120f));

            string typeLabel = info.IsGeneric ? $"<{info.GenericTypeName}>" : "";
            EditorGUILayout.LabelField(typeLabel, EditorStyles.label, GUILayout.Width(80f));

            if (Application.isPlaying && info.EventInstance != null)
            {
                object instance = info.EventInstance;
                int subCount = GetSubscriberCount(instance);
                int invokeCount = GetInvokeCount(instance);

                EditorGUILayout.LabelField($"订阅: {subCount}", GUILayout.Width(70f));
                EditorGUILayout.LabelField($"触发: {invokeCount}", GUILayout.Width(70f));
            }
            else
            {
                EditorGUILayout.LabelField("(已清零)", EditorStyles.label);
            }

            EditorGUILayout.EndHorizontal();
        }
        EditorGUI.indentLevel--;

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(4f);
    }

    private static string GetEventIcon(EventFieldInfo info)
    {
        return info.IsGeneric ? "EvT" : "Ev";
    }

    private void Refresh()
    {
        eventInfos.Clear();

        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            var asm = assemblies[i];
            if (IsSystemAssembly(asm))
            {
                continue;
            }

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
            {
                var type = types[j];
                ScanTypeFields(type);
            }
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
                {
                    fieldValue = field.GetValue(null);
                }
            }
            else if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(PMR_Event<>))
            {
                isPMREvent = true;
                isGeneric = true;
                var genArgs = fieldType.GetGenericArguments();
                if (genArgs.Length > 0)
                {
                    genericTypeName = genArgs[0].Name;
                }
                if (field.IsStatic)
                {
                    fieldValue = field.GetValue(null);
                }
            }

            if (!isPMREvent)
            {
                continue;
            }

            eventInfos.Add(new EventFieldInfo
            {
                DeclaringTypeName = type.FullName ?? type.Name,
                FieldName = field.Name,
                IsGeneric = isGeneric,
                GenericTypeName = genericTypeName,
                EventInstance = fieldValue,
            });
        }
    }

    private static bool IsSystemAssembly(Assembly asm)
    {
        var name = asm.FullName;
        if (string.IsNullOrWhiteSpace(name)) return true;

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

    private static int GetSubscriberCount(object eventInstance)
    {
        if (eventInstance == null) return 0;
        var prop = eventInstance.GetType().GetProperty("SubscriberCount", BindingFlags.Public | BindingFlags.Instance);
        if (prop != null)
        {
            return (int)prop.GetValue(eventInstance);
        }
        return 0;
    }

    private static int GetInvokeCount(object eventInstance)
    {
        if (eventInstance == null) return 0;
        var prop = eventInstance.GetType().GetProperty("InvokeCount", BindingFlags.Public | BindingFlags.Instance);
        if (prop != null)
        {
            return (int)prop.GetValue(eventInstance);
        }
        return 0;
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
        public string FieldName;
        public bool IsGeneric;
        public string GenericTypeName;
        public object EventInstance;
    }
}
