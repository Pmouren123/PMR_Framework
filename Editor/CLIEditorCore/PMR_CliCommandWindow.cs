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
        private EditorCommandPathMappingGUI pathMappingGUI;
        private readonly HashSet<string> favorites = new HashSet<string>(StringComparer.Ordinal);
        private CliCommandBrowserLayout layout = new CliCommandBrowserLayout();
        private readonly Dictionary<string, string> shortcutFolders = new Dictionary<string, string>();
        private const string FolderPrefix = "cli:folder:";

        [Serializable]
        private sealed class FavoritesData
        {
            public List<string> commands = new List<string>();
        }

        // Favorites belong to this project's local editor preferences, not a runtime asset.
        private static string FavoritesKey => "PMR.CLI.CommandFavorites:" + Application.dataPath.Replace('\\', '/');
        private static string LayoutKey => "PMR.CLI.CommandFolders:" + Application.dataPath.Replace('\\', '/');
        private static string CommandKey(CliCommandInfo info) =>
            info.CommandType.Assembly.GetName().Name + "::" + info.CommandType.FullName;

        protected override float WindowHeaderHeight => 62f;
        protected override float MinimumLeftPaneWidth => 235f;
        protected override float MinimumRightPaneWidth => 320f;
        protected override bool ShowPingButton => false;
        protected override bool ShowDeleteButton => false;
        protected override bool ShowCreateButton => false;
        protected override bool ShowDefaultContextItems => false;
        protected override bool EnableBackgroundContextMenu => true;

        [MenuItem("PMR_Framework/Debug/PMR CLI 命令查询")]
        public static void Open() => GetWindow<PMR_CliCommandWindow>("CLI 命令查询").Show();

        protected override void OnEnable()
        {
            core = CLIEditorCore.Shared;
            pathMappingGUI = new EditorCommandPathMappingGUI();
            core.Refresh();
            LoadFavorites();
            LoadLayout();
            base.OnEnable();
            minSize = new Vector2(680f, 360f);
            EditorApplication.playModeStateChanged += PlayModeChanged;
        }

        protected override void OnDisable()
        {
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            core = null;
            pathMappingGUI?.Dispose();
            pathMappingGUI = null;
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
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("新建", GUILayout.Width(52)))
                {
                    var menu = new GenericMenu();
                    AddCreateMenu(menu, SelectedNode);
                    menu.ShowAsContext();
                }
                if (GUILayout.Button("打开 CLI", GUILayout.Width(80))) PMR_CliWindow.Open();
            }
            GUILayout.Label(core?.RuntimeReady == true ? "EditorCommand 和宿主已就绪的 CLICommand" : "EditorCommand 可直接执行；Play 后显示系统命令", EditorStyles.miniLabel);
            GUILayout.EndArea();
        }

        protected override void OnItemDoubleClicked(CliCommandInfo info)
            => PMR_CliWindow.PrepareInput("/" + info.Name + " ");

        private void LoadFavorites()
        {
            favorites.Clear();
            string json = EditorPrefs.GetString(FavoritesKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                var data = JsonUtility.FromJson<FavoritesData>(json);
                if (data?.commands != null)
                    foreach (string key in data.commands)
                        if (!string.IsNullOrEmpty(key)) favorites.Add(key);
            }
            catch (ArgumentException)
            {
                Debug.LogWarning("CLI 常用命令配置无法读取，请重新设置常用命令。");
            }
        }

        protected override void BuildItemContextMenu(GenericMenu menu, PMR_SearchTreeNode<CliCommandInfo> node)
        {
            AddCreateMenu(menu, node);
            string folderId = GetFolderId(node);
            if (node?.IsGroup == true && folderId != null)
                menu.AddItem(new GUIContent("删除文件夹"), false, () => DeleteFolder(folderId));
            if (node == null || node.IsGroup || node.Value == null) return;
            string key = CommandKey(node.Value);
            bool isFavorite = favorites.Contains(key);
            menu.AddSeparator("");
            menu.AddItem(new GUIContent(isFavorite ? "取消常用" : "设为常用"), false, () =>
            {
                if (isFavorite) favorites.Remove(key);
                else favorites.Add(key);
                EditorPrefs.SetString(FavoritesKey, JsonUtility.ToJson(new FavoritesData
                {
                    commands = favorites.OrderBy(value => value, StringComparer.Ordinal).ToList()
                }));
                ReloadTree();
                Repaint();
            });
            foreach (var folder in layout.folders.OrderBy(folder => layout.GetPath(folder.id), StringComparer.OrdinalIgnoreCase))
            {
                string targetId = folder.id;
                bool contains = layout.shortcuts.Any(shortcut => shortcut.folderId == targetId && MatchesCommand(shortcut.commandKey, node.Value));
                menu.AddItem(new GUIContent("加入文件夹/" + layout.GetPath(targetId)), contains, () =>
                {
                    layout.RemoveCommand(targetId, "type:" + node.Value.CommandType.FullName);
                    layout.AddCommand(targetId, key);
                    SaveLayout();
                });
            }
            if (folderId != null)
                menu.AddItem(new GUIContent("从此文件夹移除"), false, () =>
                {
                    layout.RemoveCommand(folderId, key);
                    layout.RemoveCommand(folderId, "type:" + node.Value.CommandType.FullName);
                    SaveLayout();
                });
        }

        private static bool MatchesCommand(string key, CliCommandInfo info) =>
            key == CommandKey(info) || key == "type:" + info.CommandType.FullName;

        private void LoadLayout()
        {
            string json = EditorPrefs.GetString(LayoutKey, "");
            try { layout = string.IsNullOrEmpty(json) ? new CliCommandBrowserLayout() : JsonUtility.FromJson<CliCommandBrowserLayout>(json); }
            catch (ArgumentException) { layout = new CliCommandBrowserLayout(); }
            layout = layout ?? new CliCommandBrowserLayout();
            layout.folders = layout.folders ?? new List<CliCommandBrowserLayout.Folder>();
            layout.shortcuts = layout.shortcuts ?? new List<CliCommandBrowserLayout.Shortcut>();
        }

        private void SaveLayout()
        {
            EditorPrefs.SetString(LayoutKey, JsonUtility.ToJson(layout));
            ReloadTree();
            Repaint();
        }

        private string GetFolderId(PMR_SearchTreeNode<CliCommandInfo> node)
        {
            if (node == null) return null;
            if (node.IsGroup && node.Key.StartsWith(FolderPrefix, StringComparison.Ordinal)) return node.Key.Substring(FolderPrefix.Length);
            return shortcutFolders.TryGetValue(node.Key, out string id) ? id : null;
        }

        protected override bool CanCreateItem(PMR_SearchTreeNode<CliCommandInfo> node) => true;

        protected override void CreateItem(PMR_SearchTreeNode<CliCommandInfo> node)
        {
            string parentId = GetFolderId(node) ?? "";
            CliCommandFolderWindow.Open(name =>
            {
                if (this == null) return;
                layout.CreateFolder(name, parentId);
                SaveLayout();
            });
        }

        private void AddCreateMenu(GenericMenu menu, PMR_SearchTreeNode<CliCommandInfo> node)
        {
            menu.AddItem(new GUIContent("新建文件夹"), false, () => CreateItem(node));
            if (GetFolderId(node) != null)
                menu.AddItem(new GUIContent("新建顶层文件夹"), false, () => CreateItem(null));
            menu.AddItem(new GUIContent("新建 CLICommand（模板）"), false, () => OpenCommandCreator(false, node));
            menu.AddItem(new GUIContent("新建 EditorCommand（模板）"), false, () => OpenCommandCreator(true, node));
        }

        private void OpenCommandCreator(bool editorCommand, PMR_SearchTreeNode<CliCommandInfo> node)
        {
            string folderId = GetFolderId(node);
            CliCommandCreateWindow.Open(editorCommand, typeName =>
            {
                if (this == null || folderId == null || layout.Find(folderId) == null) return;
                layout.AddCommand(folderId, "type:" + typeName);
                SaveLayout();
            });
        }

        private void DeleteFolder(string id)
        {
            var folder = layout.Find(id);
            if (folder == null) return;
            if (!EditorUtility.DisplayDialog("删除命令文件夹", "删除“" + layout.GetPath(id) + "”及其子文件夹？\n其中的快捷入口会移除，命令脚本、注册分组和常用列表会保留。", "删除", "取消")) return;
            layout.DeleteFolder(id);
            SaveLayout();
        }

        protected override IEnumerable<PMR_SearchTreeNode<CliCommandInfo>> BuildTree()
        {
            if (core == null) yield break;
            var root = PMR_SearchTreeNode<CliCommandInfo>.Group("cli", "CLI");
            var favoriteGroup = PMR_SearchTreeNode<CliCommandInfo>.Group("cli:favorites", "常用");
            var commands = core.GetCatalog().ToArray();
            shortcutFolders.Clear();
            var customFolders = layout.folders.ToDictionary(folder => folder.id,
                folder => PMR_SearchTreeNode<CliCommandInfo>.Group(FolderPrefix + folder.id, folder.name));
            foreach (var folder in layout.folders)
                if (!string.IsNullOrEmpty(folder.parentId) && customFolders.TryGetValue(folder.parentId, out var parent))
                    parent.Add(customFolders[folder.id]);
            foreach (var info in commands)
            {
                PMR_RegistrationMetadata metadata = PMR_RegistrationMetadata.Get(info.CommandType);
                string[] folders = info.Command is EditorCommand ? new[] { "EditorCommand" }.Concat(metadata.Tags).ToArray() : metadata.Tags.Length > 0 ? metadata.Tags :
                    new[] { info.Command is CliInputCommand ? "CLI 内置" : "未分类" };
                var item = PMR_SearchTreeNode<CliCommandInfo>.Item(info.CommandType.AssemblyQualifiedName +
                    ":" + (info.Host != null ? PMR_DebugPanelUtility.GetObjectId(info.Host) : "-"),
                    metadata.Alias.Length > 0 ? metadata.Alias : "/" + info.Name, info);
                item.SearchText = info.CommandType.FullName + " " + info.Usage + " " + string.Join(" ", folders) + " " + info.Description + " " + string.Join(" ", info.Aliases);
                item.StatusText = info.Host != null ? info.Host.gameObject.scene.name : "";
                PMR_RegistrationMetadata.AddItem(root, folders, item);
                if (favorites.Contains(CommandKey(info)))
                {
                    var favorite = PMR_SearchTreeNode<CliCommandInfo>.Item("favorite:" + item.Key, item.DisplayName, info);
                    favorite.SearchText = "常用 " + item.SearchText;
                    favorite.StatusText = item.StatusText;
                    favoriteGroup.Add(favorite);
                }
                foreach (var folder in layout.folders.Where(folder => layout.shortcuts.Any(shortcut =>
                    shortcut.folderId == folder.id && MatchesCommand(shortcut.commandKey, info))))
                {
                    var shortcut = PMR_SearchTreeNode<CliCommandInfo>.Item("shortcut:" + folder.id + ":" + item.Key, item.DisplayName, info);
                    shortcut.SearchText = layout.GetPath(folder.id) + " " + item.SearchText;
                    shortcut.StatusText = item.StatusText;
                    customFolders[folder.id].Add(shortcut);
                    shortcutFolders[shortcut.Key] = folder.id;
                }
            }
            yield return favoriteGroup;
            foreach (var folder in layout.folders.Where(folder => string.IsNullOrEmpty(folder.parentId) || !customFolders.ContainsKey(folder.parentId)))
                yield return customFolders[folder.id];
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
            if (!(info.Command is EditorCommand))
                EditorGUILayout.LabelField("注册宿主", string.Join(", ", hosts.Select(type => type.Name)), EditorStyles.wordWrappedLabel);
            else
                EditorGUILayout.LabelField("命令通道", "EditorCommand（仅 Editor，不注册到 System）", EditorStyles.wordWrappedLabel);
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
            if (EditorCommandPathMappingStore.IsEnabled(info.CommandType)) pathMappingGUI?.Draw(info.CommandType);
        }

        protected override void DrawGroupEditor(PMR_SearchTreeNode<CliCommandInfo> group)
        {
            EditorGUILayout.LabelField(group.DisplayName, EditorStyles.boldLabel);
            string folderId = GetFolderId(group);
            if (folderId != null)
            {
                EditorGUILayout.HelpBox("右键新建子文件夹、从模板创建命令或删除文件夹。可在命令的右键菜单中加入此文件夹；这里只保存快捷入口，删除文件夹不会删除脚本。", MessageType.Info);
                if (GUILayout.Button("新建子文件夹")) CreateItem(group);
                if (GUILayout.Button("删除文件夹")) DeleteFolder(folderId);
                return;
            }
            if (group.Key == "cli:favorites")
            {
                EditorGUILayout.HelpBox("右键命令选择“设为常用”即可加入此分组；右键常用命令可取消。常用列表保存在当前项目的本机编辑器设置中，仅显示当前可用命令。", MessageType.Info);
                return;
            }
            EditorGUILayout.HelpBox("选择命令查看提示、注册宿主与执行说明；点击“填入 CLI”可在独立控制台中输入参数后执行。", MessageType.Info);
        }
    }
}
