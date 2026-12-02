using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public sealed class PMR_CliWindow : EditorWindow
    {
        private CLIEditorCore core;
        private readonly List<string> inputHistory = new List<string>();
        private string input = string.Empty;
        private string draft = string.Empty;
        private int historyIndex;
        private Vector2 outputScroll;
        private double nextRefresh;
        private bool focusInput;
        private PMR_CliSession observedSession;
        [SerializeField] private bool showInfo = true, showWarning = true, showError = true;
        private CliLogEntry selectedLog;
        private Vector2 detailScroll;
        [SerializeField] private bool showPathMappings;
        private EditorCommandPathMappingGUI pathMappingGUI;
        [SerializeField] private int pathMappingSelection;

        [MenuItem("PMR_Framework/Debug/PMR CLI")]
        public static void Open() => GetWindow<PMR_CliWindow>("PMR CLI").Show();

        private void OnEnable()
        {
            core = CLIEditorCore.Shared;
            pathMappingGUI = new EditorCommandPathMappingGUI();
            core.Refresh();
            minSize = new Vector2(560f, 320f);
            EditorApplication.playModeStateChanged += PlayModeChanged;
            ObserveSession();
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            if (observedSession != null) observedSession.Changed -= OnOutputChanged;
            observedSession = null;
            pathMappingGUI?.Dispose();
            pathMappingGUI = null;
            core = null;
        }

        private void PlayModeChanged(PlayModeStateChange state)
        {
            core = CLIEditorCore.Shared;
            core.Refresh();
            inputHistory.Clear();
            historyIndex = 0;
            ObserveSession();
            Repaint();
        }

        private void ObserveSession()
        {
            if (ReferenceEquals(observedSession, core?.Session)) return;
            if (observedSession != null) observedSession.Changed -= OnOutputChanged;
            observedSession = core?.Session;
            if (observedSession != null) observedSession.Changed += OnOutputChanged;
        }

        private void OnOutputChanged()
        {
            outputScroll.y = float.MaxValue;
            Repaint();
        }

        private void OnInspectorUpdate()
        {
            if (core == null || EditorApplication.timeSinceStartup < nextRefresh) return;
            nextRefresh = EditorApplication.timeSinceStartup + .5;
            core.Refresh();
            ObserveSession();
            if (Application.isPlaying) Repaint();
        }

        /// <summary>Transfers input from the command browser without executing it.</summary>
        public static void PrepareInput(string command)
        {
            var window = GetWindow<PMR_CliWindow>("PMR CLI");
            window.input = command ?? string.Empty;
            window.focusInput = true;
            window.Show();
            window.Focus();
            window.Repaint();
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(8, 8, Mathf.Max(0, position.width - 16), Mathf.Max(0, position.height - 16)));
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("PMR CLI", new GUIStyle(EditorStyles.boldLabel) { fontSize = 19 }, GUILayout.Height(26));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("命令查询", GUILayout.Width(76))) PMR_CliCommandWindow.Open();
                var session = core?.Session;
                GUILayout.Label(session == null ? "Editor 核未就绪" : session.Busy ? "执行中" : !core.RuntimeReady ? "EditorCommand 可直接执行" :
                    session.AuthorityEnabled ? "Play · 调试权限已开启" : "Play · 系统命令需 /gm -1", EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(session == null || session.Busy || session.UndoCount == 0))
                    if (GUILayout.Button("撤销上一条 " + (session?.UndoCount ?? 0) + "/5", GUILayout.Width(120))) session.Undo();
            }
            showPathMappings = PMR_InspectorGUI.SectionBar(showPathMappings, "EditorCommand 路径映射", PMR_InspectorSectionLevel.Primary);
            if (showPathMappings) DrawPathMappings();
            DrawConsole();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("›", GUILayout.Width(14));
                HandleKeys();
                GUI.SetNextControlName("PMRCLIInput");
                input = EditorGUILayout.TextField(input);
                if (focusInput)
                {
                    GUI.FocusControl("PMRCLIInput");
                    var editor = (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl);
                    editor.MoveTextEnd();
                    focusInput = false;
                }
                using (new EditorGUI.DisabledScope(core?.Session == null || core.Session.Busy))
                    if (GUILayout.Button("执行", GUILayout.Width(54))) Submit();
            }
            GUILayout.Label("Enter 执行   ·   Tab 补全   ·   ↑↓ 输入历史   ·   /undo 撤回上一条（最多 5 条）", EditorStyles.miniLabel);
            GUILayout.EndArea();
        }

        private void DrawPathMappings()
        {
            var commands = core.GetCatalog().Where(info => EditorCommandPathMappingStore.IsEnabled(info.CommandType)).ToArray();
            if (commands.Length == 0)
            {
                EditorGUILayout.HelpBox("当前没有声明路径映射标签的 EditorCommand。", MessageType.Info);
                return;
            }
            pathMappingSelection = EditorGUILayout.Popup("命令", Mathf.Clamp(pathMappingSelection, 0, commands.Length - 1), commands.Select(info => info.Name).ToArray());
            pathMappingGUI?.Draw(commands[pathMappingSelection].CommandType);
        }

        private bool ShowsLog(CliLogEntry entry) => entry.Level == CliLogLevel.Error ? showError :
            entry.Level == CliLogLevel.Warning ? showWarning : showInfo;

        private void CopySelectedLog()
        {
            if (selectedLog != null) EditorGUIUtility.systemCopyBuffer = selectedLog.Message;
        }

        private void DrawConsole()
        {
            var logs = core?.Session?.Logs ?? Array.Empty<CliLogEntry>();
            if (selectedLog != null && !logs.Contains(selectedLog)) selectedLog = null;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandHeight(true)))
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                {
                    using (new EditorGUI.DisabledScope(core?.Session == null))
                        if (GUILayout.Button("清空", EditorStyles.toolbarButton, GUILayout.Width(42)))
                        { core.Session.ClearHistory(); selectedLog = null; }
                    using (new EditorGUI.DisabledScope(selectedLog == null))
                        if (GUILayout.Button("复制", EditorStyles.toolbarButton, GUILayout.Width(42))) CopySelectedLog();
                    GUILayout.FlexibleSpace();
                    showInfo = GUILayout.Toggle(showInfo, "信息 " + logs.Count(log => log.Level == CliLogLevel.Info), EditorStyles.toolbarButton);
                    showWarning = GUILayout.Toggle(showWarning, "警告 " + logs.Count(log => log.Level == CliLogLevel.Warning), EditorStyles.toolbarButton);
                    showError = GUILayout.Toggle(showError, "错误 " + logs.Count(log => log.Level == CliLogLevel.Error), EditorStyles.toolbarButton);
                }
                outputScroll = EditorGUILayout.BeginScrollView(outputScroll, GUILayout.ExpandHeight(true));
                foreach (var entry in logs.Where(ShowsLog))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        string icon = entry.Level == CliLogLevel.Error ? "console.erroricon.sml" :
                            entry.Level == CliLogLevel.Warning ? "console.warnicon.sml" : "console.infoicon.sml";
                        GUILayout.Label(EditorGUIUtility.IconContent(icon), GUILayout.Width(20), GUILayout.Height(20));
                        var style = new GUIStyle(ReferenceEquals(selectedLog, entry) ? EditorStyles.helpBox : EditorStyles.label)
                        { richText = false, wordWrap = false, clipping = TextClipping.Clip };
                        string firstLine = entry.Message.Split('\n')[0];
                        if (GUILayout.Button(new GUIContent(firstLine, entry.Message), style, GUILayout.Height(20))) selectedLog = entry;
                    }
                }
                if (logs.Count == 0) GUILayout.Label("输入 EditorCommand 可直接执行；系统命令需进入 Play。选择输出可查看详情并复制。", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.EndScrollView();
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    var detailStyle = new GUIStyle(EditorStyles.wordWrappedLabel) { richText = false };
                    string message = selectedLog?.Message ?? "选择一条信息、警告或错误查看完整内容。";
                    float height = Mathf.Max(EditorGUIUtility.singleLineHeight,
                        detailStyle.CalcHeight(new GUIContent(message), Mathf.Max(1f, position.width - 66f)));
                    // Keep short tips compact; long output scrolls without crowding the item list.
                    float maxHeight = Mathf.Max(EditorGUIUtility.singleLineHeight + 4f, Mathf.Min(96f, position.height * .18f));
                    detailScroll = EditorGUILayout.BeginScrollView(detailScroll, GUILayout.Height(Mathf.Min(height + 4f, maxHeight)));
                    EditorGUILayout.SelectableLabel(message, detailStyle, GUILayout.Height(height));
                    EditorGUILayout.EndScrollView();
                }
            }
        }

        private void HandleKeys()
        {
            var evt = Event.current;
            if (evt.type != EventType.KeyDown || GUI.GetNameOfFocusedControl() != "PMRCLIInput") return;
            if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                Submit();
                evt.Use();
            }
            else if (evt.keyCode == KeyCode.Tab)
            {
                try
                {
                    string[] suggestions = core?.Session?.Suggestions(input.StartsWith("/") ? input : "/" + input);
                    if (suggestions != null && suggestions.Length > 0) input = suggestions[0] + " ";
                }
                catch (Exception error) { core?.Session?.Write(error.Message); }
                focusInput = true;
                evt.Use();
            }
            else if (evt.keyCode == KeyCode.UpArrow || evt.keyCode == KeyCode.DownArrow)
            {
                if (historyIndex == inputHistory.Count) draft = input;
                historyIndex = Mathf.Clamp(historyIndex + (evt.keyCode == KeyCode.UpArrow ? -1 : 1), 0, inputHistory.Count);
                input = historyIndex == inputHistory.Count ? draft : inputHistory[historyIndex];
                focusInput = true;
                evt.Use();
            }
        }

        private void Submit()
        {
            var session = core?.Session;
            if (session == null || string.IsNullOrWhiteSpace(input)) return;
            string command = input.Trim();
            if (!command.StartsWith("/")) command = "/" + command;
            session.Write("› " + command);
            session.TryHandle(command);
            inputHistory.Add(command);
            if (inputHistory.Count > 100) inputHistory.RemoveAt(0);
            historyIndex = inputHistory.Count;
            input = draft = string.Empty;
            focusInput = true;
        }

    }
}
