using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    /// <summary>Ready-command browser, independent of the CLI console window.</summary>
    public sealed class PMR_CliCommandWindow : PMR_SearchTreeEditorWindow<CliCommandInfo>
    {
        private CLIEditorCore core;
        private string signature;
        private double nextRefresh;

        protected override float WindowHeaderHeight => 42f;
        protected override float MinimumLeftPaneWidth => 235f;
        protected override float MinimumRightPaneWidth => 320f;
        protected override bool ShowPingButton => false;
        protected override bool ShowDeleteButton => false;

        [MenuItem("PMR_Framework/Debug/PMR CLI 命令查询")]
        public static void Open() => GetWindow<PMR_CliCommandWindow>("CLI 命令查询").Show();

        protected override void OnEnable()
        {
            core = CLIEditorCore.Shared;
            core.Refresh();
            base.OnEnable();
            minSize = new Vector2(680f, 360f);
            EditorApplication.playModeStateChanged += PlayModeChanged;
        }

        protected override void OnDisable()
        {
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            core = null;
            base.OnDisable();
        }

        private void PlayModeChanged(PlayModeStateChange state)
        {
            core.Refresh();
            signature = null;
            ReloadTree();
            Repaint();
        }

        private void OnInspectorUpdate()
        {
            if (core == null || EditorApplication.timeSinceStartup < nextRefresh) return;
            nextRefresh = EditorApplication.timeSinceStartup + .5;
            bool changed = core.Refresh();
            string next = string.Join("|", core.GetCatalog().Select(info => info.CommandType.FullName + ":" + info.Tag + ":" +
                (info.Host != null ? PMR_DebugPanelUtility.GetObjectId(info.Host) : "-")));
            if (changed || next != signature) { signature = next; ReloadTree(); }
            if (Application.isPlaying) Repaint();
        }

        protected override void DrawWindowHeader(Rect rect)
        {
            GUILayout.BeginArea(new Rect(rect.x + 8, rect.y + 8, rect.width - 16, rect.height - 12));
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("CLI 命令查询", EditorStyles.boldLabel);
                GUILayout.Label(core?.Session == null ? "进入 Play 后显示已就绪命令" : "仅显示宿主已就绪的命令", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("打开 CLI", GUILayout.Width(80))) PMR_CliWindow.Open();
            }
            GUILayout.EndArea();
        }

        protected override void OnItemDoubleClicked(CliCommandInfo info)
            => PMR_CliWindow.PrepareInput("/" + info.Name + " ");

        protected override IEnumerable<PMR_SearchTreeNode<CliCommandInfo>> BuildTree()
        {
            if (core == null) yield break;
            var root = PMR_SearchTreeNode<CliCommandInfo>.Group("cli", "CLI");
            foreach (var info in core.GetCatalog())
            {
                PMR_RegistrationMetadata metadata = PMR_RegistrationMetadata.Get(info.CommandType);
                string[] folders = metadata.Tags.Length > 0 ? metadata.Tags :
                    new[] { info.Command is CliInputCommand ? "CLI 内置" : "未分类" };
                var item = PMR_SearchTreeNode<CliCommandInfo>.Item(info.CommandType.AssemblyQualifiedName +
                    ":" + (info.Host != null ? PMR_DebugPanelUtility.GetObjectId(info.Host) : "-"),
                    metadata.Alias.Length > 0 ? metadata.Alias : "/" + info.Name, info);
                item.SearchText = info.CommandType.FullName + " " + info.Usage + " " + string.Join(" ", folders) + " " + info.Description + " " + string.Join(" ", info.Aliases);
                item.StatusText = info.Host != null ? info.Host.gameObject.scene.name : "";
                PMR_RegistrationMetadata.AddItem(root, folders, item);
            }
            foreach (var folder in root.Children) yield return folder;
        }

        protected override void DrawDetailsToolbar(PMR_SearchTreeNode<CliCommandInfo> node)
        {
            var info = node?.Value;
            if (info != null && GUILayout.Button("Script", EditorStyles.toolbarButton, GUILayout.Width(52)))
                foreach (string guid in AssetDatabase.FindAssets(info.CommandType.Name + " t:MonoScript"))
                {
                    var script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
                    if (script != null && script.GetClass() == info.CommandType)
                    {
                        Selection.activeObject = script;
                        EditorGUIUtility.PingObject(script);
                        break;
                    }
                }
        }

        protected override void DrawItemEditor(CliCommandInfo info)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("/" + info.Name, new GUIStyle(EditorStyles.boldLabel) { fontSize = 18 });
            EditorGUILayout.LabelField(info.Description, EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("提示", EditorStyles.boldLabel);
            EditorGUILayout.SelectableLabel(info.Usage, EditorStyles.wordWrappedLabel, GUILayout.Height(48));
            EditorGUILayout.LabelField("命令类型", info.CommandType.FullName, EditorStyles.wordWrappedMiniLabel);
            var hosts = info.CommandType.GetCustomAttributes<RegisterCommandAttribute>().SelectMany(tag => tag.SystemTypes);
            EditorGUILayout.LabelField("注册宿主", string.Join(", ", hosts.Select(type => type.Name)), EditorStyles.wordWrappedLabel);
            if (info.Aliases.Length > 0) EditorGUILayout.LabelField("别名", string.Join(" / ", info.Aliases));
            if (info.Tag.Length > 0) EditorGUILayout.LabelField("帮助分类", info.Tag + "（/" + info.Tag + " Help）");
            if (info.Host != null)
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField("运行实例", info.Host, typeof(PMR_BaseSystem), true);
            EditorGUILayout.Space(8);
            if (!string.IsNullOrEmpty(info.Details)) EditorGUILayout.HelpBox(info.Details, MessageType.None);
            if (info.Command == null)
                EditorGUILayout.HelpBox("注册标签已声明。当前场景没有已初始化的对应宿主，暂不可执行。", MessageType.Info);
            if (GUILayout.Button("填入 CLI")) PMR_CliWindow.PrepareInput("/" + info.Name + " ");
        }

        protected override void DrawGroupEditor(PMR_SearchTreeNode<CliCommandInfo> group)
        {
            EditorGUILayout.LabelField(group.DisplayName, EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("选择命令查看提示、注册宿主与执行说明；点击“填入 CLI”可在独立控制台中输入参数后执行。", MessageType.Info);
        }
    }
}
