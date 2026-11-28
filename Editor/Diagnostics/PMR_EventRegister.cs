using System;
using System.Collections.Generic;
using System.Reflection;
using PMR;
using PMR.Editor;
using UnityEditor;
using UnityEngine;

public class PMR_EventRegister : PMR_SearchTreeEditorWindow<PMR_EventRegister.EventFieldInfo>
{
    private readonly List<EventFieldInfo> events = new List<EventFieldInfo>();
    private readonly Dictionary<Type, MonoScript> scripts = new Dictionary<Type, MonoScript>();
    private bool refresh = true;
    private int scope;
    private readonly Dictionary<string, object> inputValues = new Dictionary<string, object>();

    [MenuItem("PMR_Framework/Debug/事件统计")]
    public static void Open() { GetWindow<PMR_EventRegister>("事件统计").Show(); }
    protected override float MinimumLeftPaneWidth => 220f;
    protected override float MinimumRightPaneWidth => 360f;
    protected override bool ShowPingButton => false;
    protected override bool ShowDeleteButton => false;
    protected override float WindowHeaderHeight => 90f;

    protected override void OnEnable()
    {
        base.OnEnable(); minSize = new Vector2(640f, 360f); EditorApplication.update += UpdateWindow; EditorApplication.playModeStateChanged += PlayModeChanged;
    }
    protected override void OnDisable()
    {
        EditorApplication.update -= UpdateWindow; EditorApplication.playModeStateChanged -= PlayModeChanged; base.OnDisable();
    }
    private void UpdateWindow() { if (Application.isPlaying) Repaint(); }
    private void PlayModeChanged(PlayModeStateChange state) { if (state == PlayModeStateChange.ExitingPlayMode) ClearEvents(); refresh = true; ReloadTree(); }

    protected override void DrawWindowHeader(Rect rect)
    {
        PMR_DebugPanelUtility.DrawHeader(new Rect(rect.x, rect.y, rect.width, 64f),
            "Events", "Inspect subscriptions · invoke events with typed parameters");
        GUILayout.BeginArea(new Rect(rect.x, rect.y + 66f, rect.width, 24f), EditorStyles.toolbar); EditorGUILayout.BeginHorizontal();
        int nextScope = GUILayout.Toolbar(scope, PMR_DebugPanelUtility.ScopeTabs, EditorStyles.toolbarButton, GUILayout.Width(180));
        if (nextScope != scope) { scope = nextScope; ReloadTree(); }
        GUILayout.FlexibleSpace();
        if (Application.isPlaying)
        {
            if (GUILayout.Button(PMR_EventStats.Enabled ? "Disable Stats" : "Enable Stats", EditorStyles.toolbarButton, GUILayout.Width(90))) PMR_EventStats.Enabled = !PMR_EventStats.Enabled;
            if (GUILayout.Button("Clear", EditorStyles.toolbarButton, GUILayout.Width(60))) ClearEvents();
        }
        if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(70))) { refresh = true; ReloadTree(); }
        EditorGUILayout.EndHorizontal(); GUILayout.EndArea();
    }

    protected override IEnumerable<PMR_SearchTreeNode<EventFieldInfo>> BuildTree()
    {
        if (refresh) { refresh = false; ScanEvents(); }
        var groups = new Dictionary<string, PMR_SearchTreeNode<EventFieldInfo>>();
        for (int i = 0; i < events.Count; i++)
        {
            EventFieldInfo e = events[i]; if (!MatchesScope(e)) continue;
            PMR_SearchTreeNode<EventFieldInfo> group;
            if (!groups.TryGetValue(e.DeclaringTypeName, out group))
            {
                group = PMR_SearchTreeNode<EventFieldInfo>.Group("center:" + e.DeclaringTypeName, e.DeclaringTypeName); group.SearchText = e.DeclaringTypeName; groups.Add(e.DeclaringTypeName, group);
                group.Icon = GetScriptIcon(e.DeclaringType);
            }
            string label = (e.Generic ? "EvT " : "Ev ") + e.FieldName + (e.Generic ? " <" + e.GenericName + ">" : "");
            var node = PMR_SearchTreeNode<EventFieldInfo>.Item("event:" + e.DeclaringTypeName + "." + e.FieldName, label, e);
            node.SearchText = e.DeclaringTypeName + " " + e.FieldName + " " + e.GenericName; group.Add(node);
        }
        var names = new List<string>(groups.Keys); names.Sort(StringComparer.Ordinal);
        for (int i = 0; i < names.Count; i++) yield return groups[names[i]];
    }

    protected override void DrawGroupEditor(PMR_SearchTreeNode<EventFieldInfo> group)
    {
        EditorGUILayout.LabelField(group.DisplayName, EditorStyles.boldLabel);
        EditorGUILayout.LabelField("EventCenter / 事件所在脚本", EditorStyles.miniLabel);
        PMR_DebugPanelUtility.DrawScriptButton(FindType(group.DisplayName), scripts, "PMR Event Panel");
        EditorGUILayout.LabelField(group.Children.Count + " events", EditorStyles.miniLabel);
    }

    protected override void DrawItemEditor(EventFieldInfo e)
    {
        if (e == null) return;
        EditorGUILayout.Space(8);
        using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
        {
        GUILayout.Label(e.FieldName, PMR_DebugPanelUtility.HeadingStyle);
        EditorGUILayout.LabelField("EventCenter", e.DeclaringTypeName);
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Type", e.Generic ? "PMR_Event<" + e.GenericName + ">" : "PMR_Event");
        PMR_DebugPanelUtility.DrawScriptButton(e.DeclaringType, scripts, "PMR Event Panel"); EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.Space(6);
        DrawInputTest(e);
        EditorGUILayout.Space(6);
        if (!Application.isPlaying || e.Instance == null) { EditorGUILayout.HelpBox("Event statistics are available while playing.", MessageType.Info); return; }
        IReadOnlyList<PMR_EventSubscriberInfo> subs = Subscribers(e.Instance);
        EditorGUILayout.BeginHorizontal(PMR_DebugPanelUtility.CardStyle);
        PMR_DebugPanelUtility.DrawBadge(Count(e.Instance, "SubscriberCount") + " subscribers", true);
        PMR_DebugPanelUtility.DrawBadge(Count(e.Instance, "InvokeCount") + " invokes");
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
        PMR_DebugPanelUtility.DrawSection("Subscribers");
        for (int i = 0; i < subs.Count; i++) if (ShowScope(subs[i].Scope))
            using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
                GUILayout.Label(Describe(subs[i]), EditorStyles.wordWrappedLabel);
    }

    private void DrawInputTest(EventFieldInfo e)
    {
        PMR_DebugPanelUtility.DrawSection("Test Event", "Invoke this event directly to inspect listener behavior.");
        if (!Application.isPlaying || e.Instance == null) { EditorGUILayout.HelpBox("请进入 Play Mode 后测试事件。", MessageType.Info); return; }
        if (!e.Generic)
        {
            if (GUILayout.Button("Invoke()", GUILayout.Height(24))) Invoke(e.Instance, null);
            return;
        }
        EditorGUILayout.LabelField("参数类型", e.GenericName, EditorStyles.miniLabel);
        object value;
        bool supported = DrawTypedInput(e, out value);
        using (new EditorGUI.DisabledScope(!supported))
        {
            if (GUILayout.Button("Invoke(参数)", GUILayout.Height(24))) Invoke(e.Instance, value);
        }
        if (!supported) EditorGUILayout.HelpBox("该事件参数类型没有可用的测试控件。", MessageType.Info);
    }

    private bool DrawTypedInput(EventFieldInfo e, out object value)
    {
        Type type = e.ArgumentType;
        string key = e.DeclaringTypeName + "." + e.FieldName;
        object current;
        if (!inputValues.TryGetValue(key, out current) || current == null || current.GetType() != type)
            current = type == typeof(string) ? "" : type.IsValueType ? Activator.CreateInstance(type) : null;

        if (type == typeof(string)) current = EditorGUILayout.TextField("参数", (string)current);
        else if (type == typeof(bool)) current = EditorGUILayout.Toggle("参数", (bool)current);
        else if (type == typeof(int)) current = EditorGUILayout.IntField("参数", (int)current);
        else if (type == typeof(long)) current = EditorGUILayout.LongField("参数", (long)current);
        else if (type == typeof(float)) current = EditorGUILayout.FloatField("参数", (float)current);
        else if (type == typeof(double)) current = EditorGUILayout.DoubleField("参数", (double)current);
        else if (type == typeof(Vector2)) current = EditorGUILayout.Vector2Field("参数", (Vector2)current);
        else if (type == typeof(Vector3)) current = EditorGUILayout.Vector3Field("参数", (Vector3)current);
        else if (type == typeof(Color)) current = EditorGUILayout.ColorField("参数", (Color)current);
        else if (type.IsEnum) current = EditorGUILayout.EnumPopup("参数", (Enum)current);
        else { value = null; return false; }

        inputValues[key] = current;
        value = current;
        return true;
    }
    private static void Invoke(object instance, object arg) { MethodInfo m = instance.GetType().GetMethod("Invoke"); if (m != null) m.Invoke(instance, arg == null ? null : new[] { arg }); }
    private bool ShowScope(PMR_RegistrationScope s) { return PMR_DebugPanelUtility.MatchesScopeTab(scope, s == PMR_RegistrationScope.Scene, false); }
    private bool MatchesScope(EventFieldInfo e) { if (scope == 0) return true; IReadOnlyList<PMR_EventSubscriberInfo> s = Subscribers(e.Instance); for (int i = 0; i < s.Count; i++) if (ShowScope(s[i].Scope)) return true; return false; }
    private static string Describe(PMR_EventSubscriberInfo s) { string t = s.MethodName + " | Scope: " + PMR_DebugPanelUtility.GetScopeLabel(s.Scope == PMR_RegistrationScope.Scene, s.SceneName); if (s.Target != null) t += " | Target: " + s.Target; if (s.RemainingInvocations > 0) t += " | Remaining: " + s.RemainingInvocations; return t; }
    private static int Count(object o, string p) { PropertyInfo x = o == null ? null : o.GetType().GetProperty(p); return x == null ? 0 : (int)x.GetValue(o); }
    private static IReadOnlyList<PMR_EventSubscriberInfo> Subscribers(object o) { MethodInfo m = o == null ? null : o.GetType().GetMethod("GetSubscribers"); return m == null ? Array.Empty<PMR_EventSubscriberInfo>() : m.Invoke(o, null) as IReadOnlyList<PMR_EventSubscriberInfo> ?? Array.Empty<PMR_EventSubscriberInfo>(); }
    private Type FindType(string name) { for (int i = 0; i < events.Count; i++) if (events[i].DeclaringTypeName == name) return events[i].DeclaringType; return null; }
    private Texture2D GetScriptIcon(Type type)
    {
        if (type != null && PMR_DebugPanelUtility.TryLocateScript(type, scripts, out MonoScript script) && script != null)
        {
            Texture2D icon = EditorGUIUtility.ObjectContent(script, typeof(MonoScript)).image as Texture2D;
            if (icon != null) return icon;
        }
        return EditorGUIUtility.FindTexture("cs Script Icon");
    }
    private void ScanEvents() { events.Clear(); scripts.Clear(); IReadOnlyList<Assembly> asms = PMR_DebugPanelUtility.GetLoadedAssemblies(); for (int i = 0; i < asms.Count; i++) { if (PMR_DebugPanelUtility.IsSystemAssembly(asms[i])) continue; Type[] ts; try { ts = asms[i].GetTypes(); } catch (ReflectionTypeLoadException) { continue; } for (int j = 0; j < ts.Length; j++) ScanType(ts[j]); } }
    private void ScanType(Type t) { if (t == null) return; FieldInfo[] fs = t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance); for (int i = 0; i < fs.Length; i++) { FieldInfo f = fs[i]; Type ft = f.FieldType; bool generic = ft.IsGenericType && ft.GetGenericTypeDefinition() == typeof(PMR_Event<>); if (ft != typeof(PMR_Event) && !generic) continue; events.Add(new EventFieldInfo { DeclaringTypeName = t.FullName ?? t.Name, DeclaringType = t, FieldName = f.Name, Generic = generic, GenericName = generic ? ft.GetGenericArguments()[0].Name : "", ArgumentType = generic ? ft.GetGenericArguments()[0] : null, Instance = f.IsStatic ? f.GetValue(null) : null }); } }
    private void ClearEvents() { for (int i = 0; i < events.Count; i++) { object o = events[i].Instance; o?.GetType().GetMethod("Clear")?.Invoke(o, null); } }

    public sealed class EventFieldInfo { public string DeclaringTypeName; public Type DeclaringType; public string FieldName; public bool Generic; public string GenericName; public Type ArgumentType; public object Instance; }
}
