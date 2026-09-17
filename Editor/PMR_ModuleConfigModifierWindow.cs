using System;
using System.Collections.Generic;
using System.IO;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public sealed class PMR_ModuleConfigModifierWindow : PMR_SearchTreeEditorWindow<PMR_ModuleConfigModifierWindow.Target>
    {
        [Serializable]
        public sealed class Target
        {
            public string WorkspacePath;
            public string ConfigPath;
            public PMR_ModuleJsonDocument Document;
        }

        [Serializable]
        private sealed class Draft
        {
            public string ConfigPath;
            public string DisplayName;
            public string Version;
            public string FrameworkVersion;
            public string GitUrl;
            public string Summary;
            public string Description;
        }

        [SerializeField] private List<string> extraWorkspacePaths = new List<string>();
        [SerializeField] private List<Draft> dirtyDrafts = new List<Draft>();
        [SerializeField] private string status = string.Empty;
        [SerializeField] private bool statusIsError;
        [SerializeField] private bool moduleSectionExpanded = true;
        [SerializeField] private bool packageSectionExpanded = true;

        private readonly List<Target> builtTargets = new List<Target>();
        private Draft activeDraft;
        private string pendingWorkspacePath;
        private string pendingConfigPath;
        private GUIStyle itemTitleStyle;
        private GUIStyle pathStyle;

        [MenuItem(PMR_Text.MenuModuleConfigModifier)]
        private static void OpenChinese()
        {
            OpenWindow();
        }

        public static PMR_ModuleConfigModifierWindow OpenWindow()
        {
            return GetWindow<PMR_ModuleConfigModifierWindow>(PMR_Text.ModuleConfigModifierWindowTitle);
        }

        public static void OpenWorkspace(string workspacePath, string configPath = null)
        {
            PMR_ModuleConfigModifierWindow window = OpenWindow();
            window.SelectWorkspace(workspacePath, configPath);
            window.Focus();
        }

        protected override bool ShowPingButton => false;
        protected override bool ShowDeleteButton => false;

        protected override void OnEnable()
        {
            minSize = new Vector2(720f, 420f);
            titleContent = new GUIContent(PMR_Text.ModuleConfigModifierWindowTitle);
            base.OnEnable();
            ApplyPendingSelection();
        }

        protected override IEnumerable<PMR_SearchTreeNode<Target>> BuildTree()
        {
            builtTargets.Clear();
            var root = PMR_SearchTreeNode<Target>.Group("workspaces", PMR_Text.ModuleConfigModifierWorkspaces);
            root.SearchText = PMR_Text.ModuleConfigModifierIntro;

            List<PMR_ModuleJsonGenerator.ModuleWorkspaceInfo> workspaces =
                PMR_ModuleJsonGenerator.DiscoverWorkspaces(extraWorkspacePaths);
            for (int i = 0; i < workspaces.Count; i++)
            {
                PMR_ModuleJsonGenerator.ModuleWorkspaceInfo workspace = workspaces[i];
                if (workspace == null || string.IsNullOrWhiteSpace(workspace.WorkspacePath))
                    continue;

                var group = PMR_SearchTreeNode<Target>.Group(
                    "workspace:" + NormalizeKey(workspace.WorkspacePath),
                    workspace.DisplayName);
                group.SearchText = BuildWorkspaceSearchText(workspace);
                group.StatusText = PMR_Text.ModuleConfigModifierJsonCountPrefix + workspace.JsonFiles.Count;
                root.Add(group);

                for (int j = 0; j < workspace.JsonFiles.Count; j++)
                {
                    PMR_ModuleJsonGenerator.ModuleJsonFileInfo jsonFile = workspace.JsonFiles[j];
                    if (jsonFile == null || string.IsNullOrWhiteSpace(jsonFile.ConfigPath))
                        continue;

                    var target = new Target
                    {
                        WorkspacePath = workspace.WorkspacePath,
                        ConfigPath = jsonFile.ConfigPath,
                        Document = jsonFile.Document
                    };
                    builtTargets.Add(target);

                    string label = GetConfigLabel(target);
                    var node = PMR_SearchTreeNode<Target>.Item(
                        "config:" + NormalizeKey(jsonFile.ConfigPath),
                        label,
                        target);
                    node.SearchText = group.SearchText + " " + jsonFile.ConfigPath;
                    node.StatusText = target.Document != null && target.Document.module != null
                        ? target.Document.module.version
                        : string.Empty;
                    node.Icon = EditorGUIUtility.FindTexture("TextAsset Icon");
                    group.Add(node);
                }
            }

            yield return root;
        }

        protected override void DrawDetailsToolbar(PMR_SearchTreeNode<Target> node)
        {
            if (GUILayout.Button(PMR_Text.ModuleConfigModifierPickWorkspace, EditorStyles.toolbarButton,
                    GUILayout.Width(88f)))
            {
                PickWorkspace();
            }

            Target target = GetEditingTarget(node);
            using (new EditorGUI.DisabledScope(target == null || string.IsNullOrWhiteSpace(target.WorkspacePath)))
            {
                if (GUILayout.Button(PMR_Text.ModuleConfigModifierLocateWorkspace, EditorStyles.toolbarButton,
                        GUILayout.Width(88f)))
                    RevealAsset(target != null ? target.WorkspacePath : null);
            }

            using (new EditorGUI.DisabledScope(target == null || string.IsNullOrWhiteSpace(target.ConfigPath)))
            {
                if (GUILayout.Button(PMR_Text.ModuleConfigModifierLocateJson, EditorStyles.toolbarButton,
                        GUILayout.Width(72f)))
                    RevealAsset(target != null ? target.ConfigPath : null);
            }

            using (new EditorGUI.DisabledScope(!CanSave(target)))
            {
                if (GUILayout.Button(PMR_Text.ModuleConfigModifierSave, EditorStyles.toolbarButton,
                        GUILayout.Width(72f)))
                    SaveDraft(target, GetWorkingDraft(target));
            }
        }

        protected override void DrawGroupEditor(PMR_SearchTreeNode<Target> group)
        {
            EnsureStyles();
            if (group == null)
                return;

            if (string.Equals(group.Key, "workspaces", StringComparison.Ordinal))
            {
                EditorGUILayout.HelpBox(PMR_Text.ModuleConfigModifierNoSelection, MessageType.Info);
                EditorGUILayout.LabelField(
                    PMR_Text.ModuleConfigModifierJsonCountPrefix + CountConfigItems(group),
                    EditorStyles.miniLabel);
                DrawStatus();
                return;
            }

            Target single = GetEditingTarget(group);
            if (single != null)
            {
                DrawConfigEditor(single);
                return;
            }

            EditorGUILayout.LabelField(group.DisplayName, itemTitleStyle);
            EditorGUILayout.LabelField(GetWorkspacePath(group), pathStyle);
            if (CountConfigItems(group) == 0)
                EditorGUILayout.HelpBox(PMR_Text.ModuleConfigModifierNoJson, MessageType.Warning);
            else
                EditorGUILayout.HelpBox(PMR_Text.ModuleConfigModifierMultipleJson, MessageType.Info);
            DrawStatus();
        }

        protected override void DrawItemEditor(Target item)
        {
            DrawConfigEditor(item);
        }

        protected override void OnItemDoubleClicked(Target item)
        {
            if (item != null)
                RevealAsset(item.ConfigPath);
        }

        protected override void OnNodeSelected(PMR_SearchTreeNode<Target> node)
        {
            Target target = GetEditingTarget(node);
            string configPath = target != null ? target.ConfigPath : string.Empty;
            if (activeDraft != null &&
                !string.Equals(activeDraft.ConfigPath, configPath, StringComparison.OrdinalIgnoreCase))
            {
                activeDraft = null;
            }
        }

        protected override void BuildItemContextMenu(GenericMenu menu, PMR_SearchTreeNode<Target> node)
        {
            Target target = GetEditingTarget(node);
            string workspacePath = target != null ? target.WorkspacePath : GetWorkspacePath(node);
            string configPath = target != null ? target.ConfigPath : string.Empty;

            if (!string.IsNullOrWhiteSpace(workspacePath))
                menu.AddItem(new GUIContent(PMR_Text.ModuleConfigModifierLocateWorkspace), false,
                    () => RevealAsset(workspacePath));
            else
                menu.AddDisabledItem(new GUIContent(PMR_Text.ModuleConfigModifierLocateWorkspace));

            if (!string.IsNullOrWhiteSpace(configPath))
                menu.AddItem(new GUIContent(PMR_Text.ModuleConfigModifierLocateJson), false,
                    () => RevealAsset(configPath));
            else
                menu.AddDisabledItem(new GUIContent(PMR_Text.ModuleConfigModifierLocateJson));
        }

        public void SelectWorkspace(string workspacePath, string configPath = null)
        {
            pendingWorkspacePath = NormalizeKey(workspacePath);
            pendingConfigPath = NormalizeKey(configPath);
            if (!string.IsNullOrWhiteSpace(pendingWorkspacePath))
                RememberExtraWorkspace(pendingWorkspacePath);

            ReloadTree();
            ApplyPendingSelection();
        }

        private void DrawConfigEditor(Target target)
        {
            EnsureStyles();
            if (target == null || target.Document == null || target.Document.module == null)
            {
                EditorGUILayout.HelpBox(PMR_Text.ModuleConfigModifierNoJson, MessageType.Warning);
                DrawStatus();
                return;
            }

            Draft draft = GetWorkingDraft(target);
            PMR_ModuleJsonModule module = target.Document.module;
            bool dirty = HasDraft(target.ConfigPath);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField(PMR_Text.ModuleConfigModifierWorkspaces, target.WorkspacePath);
                EditorGUILayout.TextField(PMR_Text.ModuleConfigModifierConfigPath, target.ConfigPath);
                EditorGUILayout.TextField(PMR_Text.ModuleCreatorModuleId, module.id ?? string.Empty);
                EditorGUILayout.TextField(PMR_Text.ModuleCreatorRegistryId, module.registryId ?? string.Empty);
                EditorGUILayout.TextField(PMR_Text.ModuleConfigModifierCodeType, module.codeType ?? string.Empty);
                EditorGUILayout.TextField(PMR_Text.ModuleConfigModifierCodeAssembly, module.codeAssembly ?? string.Empty);
            }

            EditorGUILayout.Space(8f);
            moduleSectionExpanded = PMR_InspectorGUI.SectionBar(
                moduleSectionExpanded,
                PMR_Text.ModuleCreatorModuleSection,
                PMR_InspectorSectionLevel.Primary);
            if (moduleSectionExpanded)
            {
                DrawIndented(() =>
                {
                    EditorGUI.BeginChangeCheck();
                    draft.DisplayName = EditorGUILayout.TextField(
                        PMR_Text.ModuleConfigModifierDisplayName, draft.DisplayName);
                    draft.Version = EditorGUILayout.TextField(PMR_Text.ModuleCreatorVersion, draft.Version);
                    EditorGUILayout.BeginHorizontal();
                    draft.FrameworkVersion = EditorGUILayout.TextField(
                        PMR_Text.PackageManagerFrameworkVersion, draft.FrameworkVersion);
                    if (GUILayout.Button(PMR_Text.ModuleConfigModifierUseFrameworkVersion, GUILayout.Width(148f)))
                    {
                        draft.FrameworkVersion = PMR_Framework.Version;
                        StoreDraft(draft);
                    }

                    EditorGUILayout.EndHorizontal();
                    draft.GitUrl = EditorGUILayout.TextField(PMR_Text.ModuleCreatorGitUrl, draft.GitUrl);
                    if (EditorGUI.EndChangeCheck())
                        StoreDraft(draft);
                });
            }

            EditorGUILayout.Space(4f);
            packageSectionExpanded = PMR_InspectorGUI.SectionBar(
                packageSectionExpanded,
                PMR_Text.ModuleCreatorPackageSection,
                PMR_InspectorSectionLevel.Primary);
            if (packageSectionExpanded)
            {
                DrawIndented(() =>
                {
                    EditorGUI.BeginChangeCheck();
                    draft.Summary = EditorGUILayout.TextField(PMR_Text.ModuleCreatorSummary, draft.Summary);
                    EditorGUILayout.LabelField(PMR_Text.ModuleCreatorDescription);
                    draft.Description = EditorGUILayout.TextArea(draft.Description, GUILayout.MinHeight(72f));
                    if (EditorGUI.EndChangeCheck())
                        StoreDraft(draft);
                });
            }

            if (dirty)
            {
                EditorGUILayout.Space(6f);
                EditorGUILayout.HelpBox(PMR_Text.ModuleConfigModifierDirty, MessageType.Warning);
            }

            EditorGUILayout.Space(10f);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!dirty))
            {
                if (GUILayout.Button(PMR_Text.ModuleConfigModifierRevert, GUILayout.Height(30f)))
                {
                    ClearDraft(target.ConfigPath);
                    activeDraft = CreateDraft(target);
                    status = string.Empty;
                    statusIsError = false;
                    GUI.FocusControl(null);
                }
            }

            GUILayout.FlexibleSpace();
            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = EditorGUIUtility.isProSkin
                ? new Color(0.20f, 0.63f, 0.92f, 1f)
                : new Color(0.20f, 0.54f, 0.80f, 1f);
            if (GUILayout.Button(PMR_Text.ModuleConfigModifierSave, GUILayout.Width(176f), GUILayout.Height(30f)))
                SaveDraft(target, draft);
            GUI.backgroundColor = previous;
            EditorGUILayout.EndHorizontal();
            DrawStatus();
        }

        private static bool CanSave(Target target)
        {
            return target != null &&
                   !string.IsNullOrWhiteSpace(target.ConfigPath) &&
                   target.Document != null &&
                   target.Document.module != null;
        }

        private void SaveDraft(Target target, Draft draft)
        {
            if (!CanSave(target))
                return;

            GUI.FocusControl(null);
            if (draft == null)
                draft = GetWorkingDraft(target);
            if (draft == null)
                return;

            var edit = new PMR_ModuleJsonGenerator.ModuleJsonEdit
            {
                DisplayName = draft.DisplayName,
                Version = draft.Version,
                FrameworkVersion = draft.FrameworkVersion,
                GitUrl = draft.GitUrl,
                Summary = draft.Summary,
                Description = draft.Description
            };

            if (!PMR_ModuleJsonGenerator.TryApplyModuleJsonEdit(target.ConfigPath, edit, out string error))
            {
                statusIsError = true;
                status = string.IsNullOrWhiteSpace(error)
                    ? PMR_Text.ModuleConfigModifierFailed
                    : PMR_Text.ModuleConfigModifierFailed + error;
                return;
            }

            ClearDraft(target.ConfigPath);
            statusIsError = false;
            status = PMR_Text.ModuleConfigModifierSaved + target.ConfigPath;
            pendingConfigPath = target.ConfigPath;
            pendingWorkspacePath = target.WorkspacePath;
            ReloadTree();
            ApplyPendingSelection();
        }

        private void PickWorkspace()
        {
            string start = PMR_ModulePath.ModulesRootPath;
            string selected = EditorUtility.OpenFolderPanel(
                PMR_Text.ModuleConfigModifierPickWorkspace,
                Directory.Exists(start) ? start : PMR_ModulePath.AssetsRootPath,
                string.Empty);
            if (string.IsNullOrWhiteSpace(selected))
                return;

            string assetPath = PMR_ModulePath.ToAssetPath(selected);
            if (string.IsNullOrWhiteSpace(assetPath) || !AssetDatabase.IsValidFolder(assetPath))
            {
                statusIsError = true;
                status = PMR_Text.ModuleConfigModifierInvalidWorkspace;
                return;
            }

            SelectWorkspace(assetPath);
        }

        private void ApplyPendingSelection()
        {
            Target match = FindBuiltTarget(pendingConfigPath, pendingWorkspacePath);
            if (match != null)
                SelectItem(match);
        }

        private Target FindBuiltTarget(string configPath, string workspacePath)
        {
            string configKey = NormalizeKey(configPath);
            if (!string.IsNullOrWhiteSpace(configKey))
            {
                for (int i = 0; i < builtTargets.Count; i++)
                {
                    if (string.Equals(NormalizeKey(builtTargets[i].ConfigPath), configKey,
                            StringComparison.OrdinalIgnoreCase))
                        return builtTargets[i];
                }
            }

            string workspaceKey = NormalizeKey(workspacePath);
            if (string.IsNullOrWhiteSpace(workspaceKey))
                return null;

            Target nested = null;
            for (int i = 0; i < builtTargets.Count; i++)
            {
                if (string.Equals(NormalizeKey(builtTargets[i].WorkspacePath), workspaceKey,
                        StringComparison.OrdinalIgnoreCase))
                    return builtTargets[i];

                string candidateConfigPath = NormalizeKey(builtTargets[i].ConfigPath);
                if (nested == null &&
                    (string.Equals(candidateConfigPath, workspaceKey, StringComparison.OrdinalIgnoreCase) ||
                     candidateConfigPath.StartsWith(workspaceKey + "/", StringComparison.OrdinalIgnoreCase)))
                {
                    nested = builtTargets[i];
                }
            }

            return nested;
        }

        private void RememberExtraWorkspace(string workspacePath)
        {
            string key = NormalizeKey(workspacePath);
            if (string.IsNullOrWhiteSpace(key))
                return;

            if (extraWorkspacePaths == null)
                extraWorkspacePaths = new List<string>();

            for (int i = 0; i < extraWorkspacePaths.Count; i++)
            {
                if (string.Equals(NormalizeKey(extraWorkspacePaths[i]), key, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            extraWorkspacePaths.Add(workspacePath);
        }

        private Draft GetWorkingDraft(Target target)
        {
            Draft existing = FindDraft(target.ConfigPath);
            if (existing != null)
            {
                activeDraft = existing;
                return existing;
            }

            if (activeDraft == null ||
                !string.Equals(activeDraft.ConfigPath, target.ConfigPath, StringComparison.OrdinalIgnoreCase))
            {
                activeDraft = CreateDraft(target);
            }

            return activeDraft;
        }

        private Draft CreateDraft(Target target)
        {
            PMR_ModuleJsonModule module = target.Document.module;
            PMR_ModuleJsonPackageManager packageManager = target.Document.packageManager ??
                                                          new PMR_ModuleJsonPackageManager();
            return new Draft
            {
                ConfigPath = target.ConfigPath,
                DisplayName = module.displayName ?? string.Empty,
                Version = module.version ?? string.Empty,
                FrameworkVersion = module.frameworkVersion ?? string.Empty,
                GitUrl = module.gitUrl ?? string.Empty,
                Summary = packageManager.summary ?? string.Empty,
                Description = packageManager.description ?? string.Empty
            };
        }

        private void StoreDraft(Draft draft)
        {
            if (draft == null || string.IsNullOrWhiteSpace(draft.ConfigPath))
                return;

            if (dirtyDrafts == null)
                dirtyDrafts = new List<Draft>();

            for (int i = 0; i < dirtyDrafts.Count; i++)
            {
                if (string.Equals(dirtyDrafts[i].ConfigPath, draft.ConfigPath, StringComparison.OrdinalIgnoreCase))
                {
                    dirtyDrafts[i] = draft;
                    return;
                }
            }

            dirtyDrafts.Add(draft);
        }

        private Draft FindDraft(string configPath)
        {
            if (dirtyDrafts == null || string.IsNullOrWhiteSpace(configPath))
                return null;

            for (int i = 0; i < dirtyDrafts.Count; i++)
            {
                if (dirtyDrafts[i] != null &&
                    string.Equals(dirtyDrafts[i].ConfigPath, configPath, StringComparison.OrdinalIgnoreCase))
                    return dirtyDrafts[i];
            }

            return null;
        }

        private bool HasDraft(string configPath)
        {
            return FindDraft(configPath) != null;
        }

        private void ClearDraft(string configPath)
        {
            if (dirtyDrafts == null || string.IsNullOrWhiteSpace(configPath))
                return;

            dirtyDrafts.RemoveAll(draft =>
                draft != null &&
                string.Equals(draft.ConfigPath, configPath, StringComparison.OrdinalIgnoreCase));

            if (activeDraft != null &&
                string.Equals(activeDraft.ConfigPath, configPath, StringComparison.OrdinalIgnoreCase))
            {
                activeDraft = null;
            }
        }

        private static Target GetEditingTarget(PMR_SearchTreeNode<Target> node)
        {
            if (node == null)
                return null;
            if (!node.IsGroup)
                return node.Value;

            Target single = null;
            int count = 0;
            CollectConfigTargets(node, ref single, ref count);
            return count == 1 ? single : null;
        }

        private static void CollectConfigTargets(PMR_SearchTreeNode<Target> node, ref Target single, ref int count)
        {
            if (node == null)
                return;

            if (!node.IsGroup && node.Value != null)
            {
                count++;
                if (count == 1)
                    single = node.Value;
                return;
            }

            IReadOnlyList<PMR_SearchTreeNode<Target>> children = node.Children;
            for (int i = 0; i < children.Count; i++)
                CollectConfigTargets(children[i], ref single, ref count);
        }

        private static int CountConfigItems(PMR_SearchTreeNode<Target> node)
        {
            Target unused = null;
            int count = 0;
            CollectConfigTargets(node, ref unused, ref count);
            return count;
        }

        private static string GetWorkspacePath(PMR_SearchTreeNode<Target> node)
        {
            Target target = GetEditingTarget(node);
            if (target != null)
                return target.WorkspacePath;
            if (node == null || string.IsNullOrWhiteSpace(node.Key) ||
                !node.Key.StartsWith("workspace:", StringComparison.Ordinal))
                return string.Empty;
            return node.Key.Substring("workspace:".Length);
        }

        private static string BuildWorkspaceSearchText(PMR_ModuleJsonGenerator.ModuleWorkspaceInfo workspace)
        {
            var parts = new List<string>
            {
                workspace.DisplayName,
                workspace.WorkspacePath
            };

            for (int i = 0; i < workspace.JsonFiles.Count; i++)
            {
                PMR_ModuleJsonGenerator.ModuleJsonFileInfo jsonFile = workspace.JsonFiles[i];
                PMR_ModuleJsonModule module = jsonFile != null && jsonFile.Document != null
                    ? jsonFile.Document.module
                    : null;
                if (module == null)
                    continue;

                parts.Add(module.id);
                parts.Add(module.registryId);
                parts.Add(module.displayName);
                parts.Add(module.version);
                parts.Add(jsonFile.ConfigPath);
                if (jsonFile.Document.packageManager != null)
                {
                    parts.Add(jsonFile.Document.packageManager.summary);
                    parts.Add(jsonFile.Document.packageManager.description);
                }
            }

            return string.Join(" ", parts);
        }

        private static string GetConfigLabel(Target target)
        {
            if (target == null)
                return string.Empty;
            if (target.Document != null && target.Document.module != null &&
                !string.IsNullOrWhiteSpace(target.Document.module.displayName))
                return target.Document.module.displayName;
            return Path.GetFileName(target.ConfigPath);
        }

        private static void RevealAsset(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (asset == null)
                return;

            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        private static void DrawIndented(Action drawContent)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(7f);
            EditorGUILayout.BeginVertical();
            GUILayout.Space(4f);
            drawContent();
            GUILayout.Space(3f);
            EditorGUILayout.EndVertical();
            GUILayout.Space(3f);
            EditorGUILayout.EndHorizontal();
        }

        private void DrawStatus()
        {
            if (string.IsNullOrWhiteSpace(status))
                return;

            EditorGUILayout.Space(8f);
            EditorGUILayout.HelpBox(status, statusIsError ? MessageType.Error : MessageType.Info);
        }

        private void EnsureStyles()
        {
            if (itemTitleStyle == null)
            {
                itemTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 11,
                    alignment = TextAnchor.MiddleLeft
                };
            }

            if (pathStyle == null)
            {
                pathStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    wordWrap = true,
                    clipping = TextClipping.Clip
                };
            }
        }

        private static string NormalizeKey(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? string.Empty : path.Replace('\\', '/').Trim().TrimEnd('/');
        }
    }
}
