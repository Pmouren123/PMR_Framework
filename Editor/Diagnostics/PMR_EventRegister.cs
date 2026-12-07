#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PMR;
using PMR.Editor;
using UnityEditor;
using UnityEngine;

public class PMR_EventRegister : PMR_SearchTreeEditorWindow<PMR_EventRegister.EventFieldInfo>
{
    private readonly List<EventFieldInfo> events = new List<EventFieldInfo>();
    private readonly List<EventFieldInfo> declarations = new List<EventFieldInfo>();
    private readonly List<Type> declaredCenters = new List<Type>();
    private readonly Dictionary<Type, MonoScript> scripts = new Dictionary<Type, MonoScript>();
    private bool refresh = true;
    private PMR_EventCodeIndex codeIndex;
    private Task<PMR_EventCodeIndex> codeIndexTask;
    private string codeIndexError;
    private readonly Dictionary<MethodBase, int> methodLines = new Dictionary<MethodBase, int>();
    [SerializeField] private bool recording;
    private double nextRefresh;
    [SerializeField] private int scopeTab;

    [MenuItem("PMR_Framework/Debug/事件统计")]
    public static void Open() => GetWindow<PMR_EventRegister>("事件统计").Show();
    protected override float MinimumLeftPaneWidth => 250f;
    protected override float MinimumRightPaneWidth => 430f;
    protected override bool ShowPingButton => false;
    protected override bool ShowCreateButton => false;
    protected override bool ShowDeleteButton => false;
    protected override float WindowHeaderHeight => 94f;

    protected override void OnEnable()
    {
        SetRecording(recording);
        base.OnEnable();
        minSize = new Vector2(740f, 440f);
        EditorApplication.update += UpdateWindow;
        EditorApplication.playModeStateChanged += PlayModeChanged;
        EditorApplication.projectChanged += ProjectChanged;
    }

    protected override void OnDisable()
    {
        PMR_EventStats.Enabled = PMR_EventStats.CaptureCallers = false;
        EditorApplication.update -= UpdateWindow;
        EditorApplication.playModeStateChanged -= PlayModeChanged;
        EditorApplication.projectChanged -= ProjectChanged;
        base.OnDisable();
    }

    private void UpdateWindow()
    {
        if (codeIndexTask != null && codeIndexTask.IsCompleted)
        {
            if (codeIndexTask.Status == TaskStatus.RanToCompletion) { codeIndex = codeIndexTask.Result; codeIndexError = null; }
            else codeIndexError = codeIndexTask.Exception?.GetBaseException().Message ?? "代码索引未完成";
            codeIndexTask = null;
            ReloadTree(); Repaint();
        }
        if (!Application.isPlaying || EditorApplication.timeSinceStartup < nextRefresh) return;
        nextRefresh = EditorApplication.timeSinceStartup + .5;
        ReloadTree();
    }

    private void PlayModeChanged(PlayModeStateChange state) { refresh = true; ReloadTree(); }
    private void ProjectChanged() { refresh = true; }

    private void SetRecording(bool value)
    {
        recording = value;
        PMR_EventStats.Enabled = PMR_EventStats.CaptureCallers = value;
        Repaint();
    }

    protected override void DrawWindowHeader(Rect rect)
    {
        PMR_DebugPanelUtility.DrawHeader(new Rect(rect.x, rect.y, rect.width, 64f),
            "事件中心", "编辑态查看代码调用与订阅关系；点击录制后统计实际调用");
        GUILayout.BeginArea(new Rect(rect.x, rect.y + 66f, rect.width, 24f), EditorStyles.toolbar);
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUI.BeginChangeCheck();
            scopeTab = EditorGUILayout.Popup(Math.Min(scopeTab, 2), new[] { "全部归属", "全局", "场景" },
                EditorStyles.toolbarPopup, GUILayout.Width(110));
            if (EditorGUI.EndChangeCheck()) ReloadTree();
            GUILayout.FlexibleSpace();
            bool nextRecording = GUILayout.Toggle(recording,
                new GUIContent(recording ? "● 停止录制" : "● 录制", "仅录制期间统计实际调用次数和来源；停止后保留已有记录。"),
                EditorStyles.toolbarButton, GUILayout.Width(100));
            if (nextRecording != recording) SetRecording(nextRecording);
            if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(52))) { refresh = true; ReloadTree(); }
        }
        GUILayout.EndArea();
    }

    protected override IEnumerable<PMR_SearchTreeNode<EventFieldInfo>> BuildTree()
    {
        ScanEvents();
        var owners = new SortedDictionary<string, PMR_SearchTreeNode<EventFieldInfo>>(StringComparer.Ordinal);
        var centers = new Dictionary<string, PMR_SearchTreeNode<EventFieldInfo>>();
        foreach (var e in events)
        {
            if (scopeTab == 1 && e.Owner != "global" || scopeTab == 2 && !e.Owner.StartsWith("scene:", StringComparison.Ordinal)) continue;
            if (!owners.TryGetValue(e.Owner, out var owner))
            {
                owner = PMR_SearchTreeNode<EventFieldInfo>.Group("owner:" + e.Owner, e.OwnerLabel);
                owners.Add(e.Owner, owner);
            }
            if (!centers.TryGetValue(e.CenterKey, out var center))
            {
                center = PMR_SearchTreeNode<EventFieldInfo>.Group(e.CenterKey, e.DeclaringType.Name);
                center.SearchText = e.DeclaringTypeName + " " + e.OwnerLabel;
                center.Icon = GetScriptIcon(e.DeclaringType);
                centers.Add(e.CenterKey, center); owner.Add(center);
            }
            var node = PMR_SearchTreeNode<EventFieldInfo>.Item(e.Key, e.FieldName + (e.Generic ? " <" + e.GenericName + ">" : ""), e);
            node.SearchText = e.DeclaringTypeName + " " + e.FieldName + " " + e.OwnerLabel + " " + e.GenericName;
            int calls = 0, subscriptions = 0;
            foreach (var site in codeIndex?.GetSites(e.DeclaringType, e.FieldName) ?? Array.Empty<PMR_EventCodeIndex.Site>())
                if (site.Subscription) subscriptions++; else calls++;
            node.StatusText = calls + " 调用 · " + subscriptions + " 订阅处";
            center.Add(node);
        }
        return owners.Values;
    }

    protected override void DrawGroupEditor(PMR_SearchTreeNode<EventFieldInfo> group)
    {
        PMR_DebugPanelUtility.DrawSection(group.DisplayName, "选择左侧的具体事件查看调用者与订阅者。");
        foreach (var e in events)
            if (e.CenterKey == group.Key)
            {
                EditorGUILayout.LabelField("事件中心", e.DeclaringTypeName);
                EditorGUILayout.LabelField("归属", e.OwnerLabel);
                PMR_DebugPanelUtility.DrawScriptButton(e.DeclaringType, scripts, "PMR Event Panel"); break;
            }
        EditorGUILayout.LabelField("条目", group.Children.Count.ToString());
    }

    protected override void DrawItemEditor(EventFieldInfo e)
    {
        if (e == null) return;
        using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
        {
            GUILayout.Label(e.FieldName, PMR_DebugPanelUtility.HeadingStyle);
            EditorGUILayout.LabelField("事件中心", e.DeclaringTypeName);
            EditorGUILayout.LabelField("归属", e.OwnerLabel);
            EditorGUILayout.LabelField("类型", e.Generic ? "PMR_Event<" + e.GenericName + ">" : "PMR_Event");
            PMR_DebugPanelUtility.DrawScriptButton(e.DeclaringType, scripts, "PMR Event Panel");
        }
        DrawCodeRelations(e);
        if (!(e.Instance is IPMR_Event ev))
        {
            EditorGUILayout.HelpBox("以上关系来自已编译代码，无需 Play Mode。实际订阅对象需在事件实例创建后查看；录制默认关闭。", MessageType.Info); return;
        }
        var callers = (ev as IPMR_EventCallerDiagnostics)?.GetCallers() ?? Array.Empty<PMR_EventCallerInfo>();
        var subscribers = ev.GetSubscribers();
        using (new EditorGUILayout.HorizontalScope(PMR_DebugPanelUtility.CardStyle))
        {
            if (recording || ev.InvokeCount > 0) PMR_DebugPanelUtility.DrawBadge("已录制 " + ev.InvokeCount + " 次调用", recording);
            PMR_DebugPanelUtility.DrawBadge(subscribers.Count + " 个实际订阅者"); GUILayout.FlexibleSpace();
        }
        PMR_DebugPanelUtility.DrawSection("录制的调用", "仅统计点击录制后的实际调用，停止录制后保留记录。");
        if (!(ev is IPMR_EventCallerDiagnostics)) EditorGUILayout.HelpBox("此自定义事件未提供调用来源诊断。", MessageType.Info);
        else if (callers.Count == 0) EditorGUILayout.HelpBox(PMR_EventStats.Enabled && PMR_EventStats.CaptureCallers
            ? "正在录制，尚未触发此事件。"
            : "未录制。点击顶部“录制”后才统计次数与实际来源。", MessageType.Info);
        else if (!PMR_EventStats.Enabled || !PMR_EventStats.CaptureCallers)
            EditorGUILayout.HelpBox("记录已暂停，以下为已采集的调用来源。", MessageType.Info);
        foreach (var caller in callers)
            using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
            {
                GUILayout.Label(caller.MethodName, EditorStyles.wordWrappedLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(caller.InvokeCount + " 次 · 最近 " + caller.LastInvocationUtc.ToLocalTime().ToString("HH:mm:ss.fff"), EditorStyles.miniLabel);
                    GUILayout.FlexibleSpace(); DrawSourceButton(caller.DeclaringType, caller.SourceFile, caller.SourceLine);
                }
                if (!string.IsNullOrEmpty(caller.SourceFile)) GUILayout.Label(new GUIContent(Path.GetFileName(caller.SourceFile) + ":" + caller.SourceLine,
                    caller.SourceFile), EditorStyles.miniLabel);
            }
        PMR_DebugPanelUtility.DrawSection("实际订阅者", "实例当前注册的回调、目标对象与剩余触发次数，不受录制开关影响。");
        if (subscribers.Count == 0) EditorGUILayout.HelpBox("当前没有订阅者。", MessageType.Info);
        foreach (var subscriber in subscribers) DrawSubscriber(subscriber);
    }

    private void DrawCodeRelations(EventFieldInfo entry)
    {
        if (codeIndex == null)
        {
            EditorGUILayout.HelpBox(codeIndexError ?? "正在分析代码中的调用与订阅关系…", codeIndexError == null ? MessageType.Info : MessageType.Warning);
            return;
        }
        var relations = codeIndex.GetSites(entry.DeclaringType, entry.FieldName);
        PMR_DebugPanelUtility.DrawSection("调用者（代码）", "调用此事件 Invoke 的方法，编辑态即可查看。");
        bool found = false;
        foreach (var site in relations)
        {
            if (site.Subscription) continue;
            found = true;
            using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
                DrawMethod(site.Caller, "调用方法");
        }
        if (!found) EditorGUILayout.HelpBox("未解析到直接调用点。", MessageType.Info);
        PMR_DebugPanelUtility.DrawSection("订阅者（代码）", "Register 绑定的回调及注册方法，表示代码关系，不代表当前对象已经订阅。");
        found = false;
        foreach (var site in relations)
        {
            if (!site.Subscription) continue;
            found = true;
            using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
            {
                if (site.Callback != null) DrawMethod(site.Callback, "订阅回调");
                else GUILayout.Label("回调由参数或动态值提供", EditorStyles.wordWrappedLabel);
                DrawMethod(site.Caller, "注册方法");
            }
        }
        if (!found) EditorGUILayout.HelpBox("未解析到直接订阅点。", MessageType.Info);
        GUILayout.Label("根据当前编译结果分析字段、属性、局部别名和委托绑定。反射、动态调用和跨方法传参可能无法解析；代码关系不区分同类型的运行实例。", PMR_DebugPanelUtility.CaptionStyle);
        if (codeIndex.UnreadableMethods > 0)
            EditorGUILayout.HelpBox(codeIndex.UnreadableMethods + " 个方法没有可分析的方法体或元数据，结果可能不完整。", MessageType.Warning);
    }

    private void DrawMethod(MethodBase method, string label)
    {
        Type type = method.DeclaringType;
        while (type != null && type.IsNested && type.Name.StartsWith("<", StringComparison.Ordinal)) type = type.DeclaringType;
        int line = LocateMethodLine(method, type);
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label(label + "：" + method.DeclaringType?.FullName + "." + method.Name, EditorStyles.wordWrappedLabel);
            GUILayout.FlexibleSpace();
            DrawSourceButton(type, null, line);
        }
        if (PMR_DebugPanelUtility.TryLocateScript(type, scripts, out var script))
            GUILayout.Label(AssetDatabase.GetAssetPath(script) + " · 方法定义约第 " + line + " 行", EditorStyles.wordWrappedMiniLabel);
    }

    private int LocateMethodLine(MethodBase method, Type type)
    {
        if (methodLines.TryGetValue(method, out int line)) return line;
        line = 1;
        if (PMR_DebugPanelUtility.TryLocateScript(type, scripts, out var script))
        {
            string name = method.Name;
            if (name.StartsWith("<", StringComparison.Ordinal) && name.IndexOf('>') > 1) name = name.Substring(1, name.IndexOf('>') - 1);
            if (name == ".ctor") name = type.Name;
            var match = Regex.Match(script.text, @"(?m)^\s*(?:(?:public|private|internal|protected|static|override|virtual|sealed|async|unsafe|new)\s+)*(?:[\w.<>,?\[\]]+\s+)?" + Regex.Escape(name) + @"\s*\(");
            if (match.Success) { line = 1; for (int i = 0; i < match.Index; i++) if (script.text[i] == '\n') line++; }
        }
        methodLines[method] = line;
        return line;
    }

    private void DrawSubscriber(PMR_EventSubscriberInfo subscriber)
    {
        using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
        {
            GUILayout.Label(subscriber.MethodName, EditorStyles.wordWrappedLabel);
            var target = subscriber.Target as UnityEngine.Object;
            if (subscriber.Target is UnityEngine.Object)
            {
                using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField("目标对象", target, typeof(UnityEngine.Object), true);
                if (target == null) GUILayout.Label("目标已销毁，将在下次调用时移除", EditorStyles.miniLabel);
            }
            else GUILayout.Label(subscriber.Target == null ? "静态方法" : "目标类型：" + subscriber.Target.GetType().FullName, EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(subscriber.RemainingInvocations > 0 ? "剩余 " + subscriber.RemainingInvocations + " 次" : "持续订阅", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (target != null && GUILayout.Button("定位对象", GUILayout.Width(76))) { EditorGUIUtility.PingObject(target); Selection.activeObject = target; }
                DrawSourceButton(subscriber.DeclaringType, null, 0);
            }
        }
    }

    private void DrawSourceButton(Type type, string file, int line)
    {
        string assetPath = file?.Replace('\\', '/');
        string root = Path.GetFullPath(".").Replace('\\', '/') + "/";
        if (!string.IsNullOrEmpty(assetPath) && assetPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) assetPath = assetPath.Substring(root.Length);
        var source = string.IsNullOrEmpty(assetPath) ? null : AssetDatabase.LoadAssetAtPath<MonoScript>(assetPath);
        if (source == null && type != null) PMR_DebugPanelUtility.TryLocateScript(type, scripts, out source);
        using (new EditorGUI.DisabledScope(source == null))
            if (GUILayout.Button(new GUIContent("定位代码", "在 Project 中选中并高亮脚本，不打开外部编辑器。"), GUILayout.Width(76)))
            {
                Selection.activeObject = source;
                EditorGUIUtility.PingObject(source);
            }
    }

    private Texture2D GetScriptIcon(Type type)
    {
        if (PMR_DebugPanelUtility.TryLocateScript(type, scripts, out var script) && script != null)
            return EditorGUIUtility.ObjectContent(script, typeof(MonoScript)).image as Texture2D;
        return EditorGUIUtility.FindTexture("cs Script Icon");
    }

    private void ScanEvents()
    {
        if (refresh)
        {
            refresh = false; declarations.Clear(); declaredCenters.Clear(); scripts.Clear(); methodLines.Clear();
            var assemblies = new List<Assembly>();
            var projectNames = new HashSet<string>();
            foreach (var assembly in UnityEditor.Compilation.CompilationPipeline.GetAssemblies()) projectNames.Add(assembly.name);
            foreach (var assembly in PMR_DebugPanelUtility.GetLoadedAssemblies())
            {
                if (!projectNames.Contains(assembly.GetName().Name)) continue;
                assemblies.Add(assembly);
                Type[] types;
                try { types = assembly.GetTypes(); } catch (ReflectionTypeLoadException error) { types = error.Types; }
                foreach (var type in types) ScanType(type);
            }
            if (codeIndexTask == null)
            {
                codeIndexError = null;
                codeIndexTask = Task.Run(() => PMR_EventCodeIndex.Build(assemblies));
            }
        }
        events.Clear();
        declarations.Clear();
        if (codeIndex != null)
            foreach (var type in declaredCenters)
                foreach (var definition in codeIndex.GetDefinitions(type))
                    declarations.Add(DescribeEvent(type, definition.Name, definition.EventType, null, DeclaredOwner(type)));
        var liveTypes = new HashSet<Type>();
        foreach (var center in PMR_EventCenterDiagnostics.LiveCenters())
        {
            if (!center.IsRegistered) continue;
            liveTypes.Add(center.GetType());
            foreach (var pair in center.Events) events.Add(DescribeEvent(center.GetType(), pair.Key, pair.Value.GetType(), pair.Value, PMR_EventCenterDiagnostics.OwnerId(center)));
        }
        foreach (var entry in declarations)
        {
            if (liveTypes.Contains(entry.DeclaringType)) continue;
            events.Add(entry);
        }
        events.Sort((a, b) => StringComparer.Ordinal.Compare(a.Key, b.Key));
    }

    private void ScanType(Type type)
    {
        if (type == null || type.ContainsGenericParameters) return;
        if (!typeof(PMR_EventCenter).IsAssignableFrom(type) || type.IsAbstract || DeclaredOwner(type) == null) return;
        declaredCenters.Add(type);
    }

    private static string DeclaredOwner(Type type)
    {
        var attribute = type.GetCustomAttribute<RegisterEventCenterAttribute>(false);
        if (attribute == null)
        {
            if (!PMR_RuntimeRegistry.TryGetEventCenterRegistration(type, out var registration)) return null;
            return registration.Scope == PMR_RegistrationScope.Global ? "global" : "scene:" + registration.SceneKey;
        }
        return attribute.FrameworkType == FrameworkType.Scene
            ? "scene:" + (string.IsNullOrEmpty(attribute.SceneKey) ? "（场景声明）" : attribute.SceneKey) : "global";
    }

    private static EventFieldInfo DescribeEvent(Type center, string name, Type eventType, object instance, string owner)
    {
        bool generic = eventType.IsGenericType && eventType.GetGenericTypeDefinition() == typeof(PMR_Event<>);
        return new EventFieldInfo { DeclaringType = center, DeclaringTypeName = center.FullName ?? center.Name, FieldName = name,
            Generic = generic, GenericName = generic ? eventType.GetGenericArguments()[0].Name : "", Instance = instance, Owner = owner };
    }

    public sealed class EventFieldInfo
    {
        public string Owner;
        public string OwnerLabel => Owner == "global" ? "全局" : "场景 / " + Owner.Substring(6);
        public string CenterKey => "center:" + Owner + ":" + DeclaringType.AssemblyQualifiedName;
        public string Key => CenterKey + ":" + FieldName;
        public string DeclaringTypeName;
        public Type DeclaringType;
        public string FieldName;
        public bool Generic;
        public string GenericName;
        public object Instance;
    }
}
#endif
