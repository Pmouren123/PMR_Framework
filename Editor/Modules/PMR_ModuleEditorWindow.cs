using System;
using System.Collections.Generic;
using System.IO;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public sealed class PMR_ModuleEditorWindow : PMR_SearchTreeEditorWindow<PMR_ModuleEditorWindow.Target>
    {
        public enum TargetKind
        {
            ModuleConfig,
            Official,
            Bundle
        }

        public sealed class Target
        {
            public TargetKind Kind;
            public bool IsBundle => Kind == TargetKind.Bundle;
            public bool IsModuleConfig => Kind == TargetKind.ModuleConfig;
            public string WorkspacePath;
            public string ConfigPath;
            public PMR_ModuleJsonDocument Document;
            public string FilePath;
            public PMR_ModulePackageRegistryDocument Registry;
            public PMR_ModulePackageRegistrySource Source;
            public PMR_ModuleBundleDocument Bundle;
        }

        [Serializable]
        private sealed class OfficialDraft
        {
            public string MinUnityVersion;
            public string FilePath;
            public string SourceId;
            public string Id;
            public string DisplayName;
            public string Summary;
            public string Description;
            public string GitUrl;
        }

        [Serializable]
        private sealed class BundleDraft
        {
            public string FilePath;
            public string Id;
            public string PackageName;
            public List<PMR_ModuleBundleModule> Modules = new List<PMR_ModuleBundleModule>();
        }

        [Serializable]
        private sealed class ConfigDraft
        {
            public string ConfigPath;
            public string DisplayName;
            public string Version;
            public string FrameworkVersion;
            public string MinUnityVersion;
            public string GitUrl;
            public string Summary;
            public string Description;

            /// <summary>Authored dependency rows for this module.</summary>
            public List<PMR_ModuleJsonDependency> Dependencies = new List<PMR_ModuleJsonDependency>();
        }

        private const int ConfigTab = 0;
        private const int OfficialTab = 1;
        private const int BundleTab = 2;

        [SerializeField] private int selectedTab;
        [SerializeField] private List<OfficialDraft> officialDrafts = new List<OfficialDraft>();
        [SerializeField] private List<BundleDraft> bundleDrafts = new List<BundleDraft>();
        [SerializeField] private List<ConfigDraft> configDrafts = new List<ConfigDraft>();
        [SerializeField] private string status = string.Empty;
        [SerializeField] private bool statusIsError;
        [SerializeField] private bool identityExpanded = true;
        [SerializeField] private bool sourceExpanded = true;
        [SerializeField] private bool introExpanded = true;
        [SerializeField] private bool modulesExpanded = true;
        [SerializeField] private bool moduleSectionExpanded = true;
        [SerializeField] private bool packageSectionExpanded = true;
        [SerializeField] private bool dependencySectionExpanded = true;

        private readonly List<Target> builtTargets = new List<Target>();
        private string pendingKey;
        private string operationStatus;
        private GUIStyle itemTitleStyle;

        [MenuItem(PMR_Text.MenuModuleEditor, false, 10002)]
        private static void OpenChinese()
        {
            OpenWindow();
        }

        public static PMR_ModuleEditorWindow OpenWindow()
        {
            return GetWindow<PMR_ModuleEditorWindow>(PMR_Text.ModuleEditorWindowTitle);
        }

        public static void OpenWorkspace(string workspacePath, string configPath = null)
        {
            PMR_ModuleEditorWindow window = OpenWindow();
            window.SelectWorkspace(workspacePath, configPath);
            window.Focus();
        }

        public void SelectWorkspace(string workspacePath, string configPath = null)
        {
            selectedTab = ConfigTab;
            pendingKey = !string.IsNullOrWhiteSpace(configPath)
                ? MakeConfigKey(configPath)
                : MakeWorkspaceKey(workspacePath);
            titleContent = new GUIContent(PMR_Text.ModuleEditorWindowTitle);
            ReloadTree();
            ApplyPendingSelection();
        }

        protected override float WindowHeaderHeight => 23f;
        protected override bool ShowPingButton => false;
        protected override bool ShowDeleteButton => selectedTab != ConfigTab;

        protected override void OnEnable()
        {
            minSize = new Vector2(780f, 460f);
            titleContent = new GUIContent(PMR_Text.ModuleEditorWindowTitle);
            base.OnEnable();
            ApplyPendingSelection();
        }

        protected override void DrawWindowHeader(Rect rect)
        {
            var tabs = new[]
            {
                new PMR_InspectorTab(PMR_Text.ModuleEditorTabConfig),
                new PMR_InspectorTab(PMR_Text.ModuleSourceEditorTabOfficial),
                new PMR_InspectorTab(PMR_Text.ModuleSourceEditorTabBundle)
            };
            int next = PMR_InspectorGUI.TabBar(rect, selectedTab, tabs);
            if (next == selectedTab)
                return;

            selectedTab = next;
            pendingKey = string.Empty;
            ReloadTree();
        }

        protected override IEnumerable<PMR_SearchTreeNode<Target>> BuildTree()
        {
            builtTargets.Clear();
            if (selectedTab == ConfigTab)
                return BuildConfigTree();
            if (selectedTab == BundleTab)
                return BuildBundleTree();
            return BuildOfficialTree();
        }

        protected override bool CanCreateItem(PMR_SearchTreeNode<Target> contextNode)
        {
            if (selectedTab == ConfigTab || selectedTab == BundleTab)
                return true;
            if (selectedTab != OfficialTab)
                return false;
            return ResolveRegistryFile(GetEditingTarget(contextNode)) != null;
        }

        protected override void CreateItem(PMR_SearchTreeNode<Target> contextNode)
        {
            if (selectedTab == ConfigTab)
                PMR_ModuleCreatorWindow.OpenWindow();
            else if (selectedTab == BundleTab)
                CreateBundle();
            else if (selectedTab == OfficialTab)
                CreateOfficialSource(contextNode);
        }

        protected override bool CanDeleteItem(Target item)
        {
            if (item == null || item.IsModuleConfig)
                return false;
            if (string.IsNullOrWhiteSpace(item.FilePath))
                return false;
            if (item.IsBundle)
                return item.Bundle != null;
            return item.Source != null && item.Registry != null;
        }

        protected override bool ConfirmDeleteItem(Target item)
        {
            if (item == null)
                return false;

            if (item.IsBundle)
            {
                return EditorUtility.DisplayDialog(
                    PMR_Text.ModuleSourceEditorDeleteBundleTitle,
                    PMR_Text.ModuleSourceEditorDeleteBundleConfirm + GetBundleLabel(item),
                    PMR_Text.PackageManagerDeleteLocal,
                    PMR_Text.PackageManagerCancel);
            }

            return EditorUtility.DisplayDialog(
                PMR_Text.ModuleSourceEditorDeleteOfficialTitle,
                PMR_Text.ModuleSourceEditorDeleteOfficialConfirm + GetOfficialLabel(item),
                PMR_Text.PackageManagerDeleteLocal,
                PMR_Text.PackageManagerCancel);
        }

        protected override void DeleteItem(Target item)
        {
            if (!CanDeleteItem(item))
                return;

            if (item.IsBundle)
            {
                if (!PMR_ModuleBundleStore.TryDelete(item.FilePath, out string error))
                {
                    SetStatus(PMR_Text.ModuleSourceEditorDeleteFailed + error, true);
                    return;
                }

                ClearBundleDraft(item.FilePath);
                SetStatus(PMR_Text.PackageManagerDeleteLocalSuccessPrefix + GetBundleLabel(item), false);
                AssetDatabase.Refresh();
                return;
            }

            int index = FindSourceIndex(item.Registry, item.Source);
            if (index < 0)
                return;

            string sourceId = item.Source.id;
            item.Registry.sources.RemoveAt(index);
            if (!PMR_ModulePackageRegistry.TryWrite(item.FilePath, item.Registry, out string writeError))
            {
                SetStatus(PMR_Text.ModuleSourceEditorDeleteFailed + writeError, true);
                return;
            }

            ClearOfficialDraft(item.FilePath, sourceId);
            SetStatus(PMR_Text.PackageManagerDeleteLocalSuccessPrefix + GetOfficialLabel(item), false);
            AssetDatabase.Refresh();
        }

        protected override void DrawDetailsToolbar(PMR_SearchTreeNode<Target> node)
        {
            if (selectedTab == ConfigTab)
            {
                DrawConfigToolbar(node);
                return;
            }

            Target target = node != null && !node.IsGroup ? node.Value : GetSingleChildTarget(node);

            using (new EditorGUI.DisabledScope(target == null || string.IsNullOrWhiteSpace(target.FilePath)))
            {
                if (GUILayout.Button(PMR_Text.ModuleSourceEditorLocate, EditorStyles.toolbarButton,
                        GUILayout.Width(80f)))
                    RevealAsset(target != null ? target.FilePath : null);
            }

            if (selectedTab == BundleTab)
            {
                using (new EditorGUI.DisabledScope(target == null || !target.IsBundle))
                {
                    if (GUILayout.Button(PMR_Text.ModuleSourceEditorImportBundle, EditorStyles.toolbarButton,
                            GUILayout.Width(88f)))
                        ImportBundle(target);
                }
            }

            using (new EditorGUI.DisabledScope(!CanSave(target)))
            {
                if (GUILayout.Button(PMR_Text.ModuleSourceEditorSave, EditorStyles.toolbarButton,
                        GUILayout.Width(54f)))
                    SaveTarget(target);
            }
        }

        protected override void DrawGroupEditor(PMR_SearchTreeNode<Target> group)
        {
            if (group == null)
                return;

            if (selectedTab == ConfigTab)
            {
                DrawConfigGroupEditor(group);
                return;
            }

            EditorGUILayout.LabelField(group.DisplayName, EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                selectedTab == BundleTab
                    ? PMR_Text.ModuleSourceEditorBundleHelp
                    : PMR_Text.ModuleSourceEditorOfficialHelp,
                MessageType.Info);

            Target single = GetSingleChildTarget(group);
            if (single != null && !single.IsBundle && single.Source == null)
            {
                EditorGUILayout.LabelField(
                    PMR_Text.ModuleSourceEditorSourceCountPrefix + CountItems(group),
                    EditorStyles.miniLabel);
            }
            else if (selectedTab == BundleTab)
            {
                EditorGUILayout.LabelField(
                    PMR_Text.ModuleSourceEditorModuleCountPrefix + CountItems(group),
                    EditorStyles.miniLabel);
            }

            DrawStatus();
        }

        protected override void DrawItemEditor(Target item)
        {
            if (item == null)
            {
                EditorGUILayout.HelpBox(PMR_Text.ModuleSourceEditorNoSelection, MessageType.Info);
                DrawStatus();
                return;
            }

            if (item.IsModuleConfig)
                DrawConfigEditor(item);
            else if (item.IsBundle)
                DrawBundleEditor(item);
            else
                DrawOfficialEditor(item);
        }

        protected override void OnItemDoubleClicked(Target item)
        {
            if (item == null)
                return;
            RevealAsset(item.IsModuleConfig ? item.ConfigPath : item.FilePath);
        }

        protected override void BuildItemContextMenu(GenericMenu menu, PMR_SearchTreeNode<Target> node)
        {
            if (selectedTab == ConfigTab)
            {
                BuildConfigContextMenu(menu, node);
                return;
            }

            Target target = node != null && !node.IsGroup ? node.Value : null;
            if (target == null)
                return;

            if (!string.IsNullOrWhiteSpace(target.FilePath))
                menu.AddItem(new GUIContent(PMR_Text.ModuleSourceEditorLocate), false,
                    () => RevealAsset(target.FilePath));
            else
                menu.AddDisabledItem(new GUIContent(PMR_Text.ModuleSourceEditorLocate));

            if (target.IsBundle)
            {
                menu.AddItem(new GUIContent(PMR_Text.ModuleSourceEditorImportBundle), false,
                    () => ImportBundle(target));
            }
        }

        private IEnumerable<PMR_SearchTreeNode<Target>> BuildConfigTree()
        {
            var root = PMR_SearchTreeNode<Target>.Group("workspaces", PMR_Text.ModuleConfigModifierWorkspaces);
            root.SearchText = PMR_Text.ModuleConfigModifierIntro;

            List<PMR_ModuleJsonGenerator.ModuleWorkspaceInfo> workspaces =
                PMR_ModuleJsonGenerator.DiscoverWorkspaces();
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
                        Kind = TargetKind.ModuleConfig,
                        WorkspacePath = workspace.WorkspacePath,
                        ConfigPath = jsonFile.ConfigPath,
                        Document = jsonFile.Document
                    };
                    builtTargets.Add(target);

                    var node = PMR_SearchTreeNode<Target>.Item(
                        "config:" + NormalizeKey(jsonFile.ConfigPath),
                        GetConfigLabel(target),
                        target);
                    node.SearchText = group.SearchText + " " + jsonFile.ConfigPath;
                    string relativePath = GetRelativeConfigPath(workspace.WorkspacePath, jsonFile.ConfigPath);
                    node.StatusText = relativePath.IndexOf('/') >= 0
                        ? relativePath
                        : target.Document != null && target.Document.module != null
                            ? target.Document.module.version
                            : string.Empty;
                    node.Icon = EditorGUIUtility.FindTexture("TextAsset Icon");
                    group.Add(node);
                }
            }

            yield return root;
        }

        private IEnumerable<PMR_SearchTreeNode<Target>> BuildOfficialTree()
        {
            var root = PMR_SearchTreeNode<Target>.Group("official-root", PMR_Text.ModuleSourceEditorOfficialsRoot);
            root.SearchText = PMR_Text.ModuleSourceEditorOfficialHelp;

            List<PMR_ModulePackageRegistryFile> files = PMR_ModulePackageRegistry.LoadRegistryFiles();
            for (int i = 0; i < files.Count; i++)
            {
                PMR_ModulePackageRegistryFile file = files[i];
                if (file == null || file.Document == null)
                    continue;

                var fileTarget = new Target
                {
                    Kind = TargetKind.Official,
                    FilePath = file.AssetPath,
                    Registry = file.Document
                };
                builtTargets.Add(fileTarget);

                var group = PMR_SearchTreeNode<Target>.Group(
                    "registry:" + NormalizeKey(file.AssetPath),
                    PMR_ModulePackageRegistry.GetRegistryLabel(file));
                group.SearchText = file.AssetPath + " " + file.Document.displayName;
                group.StatusText = PMR_Text.ModuleSourceEditorSourceCountPrefix +
                                   (file.Document.sources != null ? file.Document.sources.Count : 0);
                root.Add(group);

                if (file.Document.sources == null)
                    continue;

                for (int j = 0; j < file.Document.sources.Count; j++)
                {
                    PMR_ModulePackageRegistrySource source = file.Document.sources[j];
                    if (source == null)
                        continue;

                    var target = new Target
                    {
                        Kind = TargetKind.Official,
                        FilePath = file.AssetPath,
                        Registry = file.Document,
                        Source = source
                    };
                    builtTargets.Add(target);

                    string sourceKey = string.IsNullOrWhiteSpace(source.id) ? "index-" + j : source.id;
                    var node = PMR_SearchTreeNode<Target>.Item(
                        "official:" + NormalizeKey(file.AssetPath) + ":" + sourceKey,
                        GetOfficialLabel(target),
                        target);
                    node.SearchText = string.Join(" ",
                        source.id, source.moduleId, source.registryId, source.displayName,
                        source.gitUrl, source.path, source.summary, file.AssetPath);
                    node.StatusText = source.enabled ? source.type : source.type + " / off";
                    group.Add(node);
                }
            }

            yield return root;
        }

        private IEnumerable<PMR_SearchTreeNode<Target>> BuildBundleTree()
        {
            var root = PMR_SearchTreeNode<Target>.Group("bundle-root", PMR_Text.ModuleSourceEditorBundlesRoot);
            root.SearchText = PMR_Text.ModuleSourceEditorBundleHelp;

            List<PMR_ModuleBundleFile> files = PMR_ModuleBundleStore.LoadAll();
            for (int i = 0; i < files.Count; i++)
            {
                PMR_ModuleBundleFile file = files[i];
                if (file == null || file.Document == null)
                    continue;

                var target = new Target
                {
                    Kind = TargetKind.Bundle,
                    FilePath = file.AssetPath,
                    Bundle = file.Document
                };
                builtTargets.Add(target);

                var node = PMR_SearchTreeNode<Target>.Item(
                    "bundle:" + NormalizeKey(file.AssetPath),
                    GetBundleLabel(target),
                    target);
                node.SearchText = string.Join(" ",
                    file.Document.id, file.Document.packageName, file.AssetPath,
                    BuildBundleSearchText(file.Document));
                node.StatusText = PMR_Text.ModuleSourceEditorModuleCountPrefix +
                                  (file.Document.modules != null ? file.Document.modules.Count : 0);
                root.Add(node);
            }

            yield return root;
        }

        private void DrawConfigToolbar(PMR_SearchTreeNode<Target> node)
        {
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
                if (GUILayout.Button(PMR_Text.ModuleSourceEditorSave, EditorStyles.toolbarButton,
                        GUILayout.Width(54f)))
                    SaveTarget(target);
            }
        }

        private void DrawConfigGroupEditor(PMR_SearchTreeNode<Target> group)
        {
            EnsureStyles();
            if (string.Equals(group.Key, "workspaces", StringComparison.Ordinal))
            {
                EditorGUILayout.HelpBox(PMR_Text.ModuleConfigModifierNoSelection, MessageType.Info);
                EditorGUILayout.LabelField(
                    PMR_Text.ModuleConfigModifierJsonCountPrefix + CountItems(group),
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

            EditorGUILayout.LabelField(group.DisplayName, ItemTitleStyle());
            if (CountItems(group) == 0)
                EditorGUILayout.HelpBox(PMR_Text.ModuleConfigModifierNoJson, MessageType.Warning);
            else
                EditorGUILayout.HelpBox(PMR_Text.ModuleConfigModifierMultipleJson, MessageType.Info);
            DrawStatus();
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

            ConfigDraft draft = GetConfigDraft(target);
            PMR_ModuleJsonModule module = target.Document.module;
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField(PMR_Text.ModuleCreatorModuleId,
                    string.IsNullOrWhiteSpace(module.id) ? module.registryId : module.id);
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
                    draft.MinUnityVersion = EditorGUILayout.TextField(PMR_Text.PackageManagerMinUnityVersion, draft.MinUnityVersion);
                    if (!PMR_ModuleUnityCompatibility.ValidateDeclaration(draft.MinUnityVersion, out string versionError))
                        EditorGUILayout.HelpBox(versionError, MessageType.Warning);
                    EditorGUILayout.BeginHorizontal();
                    draft.FrameworkVersion = EditorGUILayout.TextField(
                        PMR_Text.PackageManagerFrameworkVersion, draft.FrameworkVersion);
                    if (GUILayout.Button(PMR_Text.ModuleConfigModifierUseFrameworkVersion, GUILayout.Width(148f)))
                    {
                        draft.FrameworkVersion = PMR_Framework.Version;
                        StoreConfigDraft(draft);
                    }

                    EditorGUILayout.EndHorizontal();
                    draft.GitUrl = EditorGUILayout.TextField(PMR_Text.ModuleCreatorGitUrl, draft.GitUrl);
                    if (EditorGUI.EndChangeCheck())
                        StoreConfigDraft(draft);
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
                        StoreConfigDraft(draft);
                });
            }

            EditorGUILayout.Space(4f);
            dependencySectionExpanded = PMR_InspectorGUI.SectionBar(
                dependencySectionExpanded,
                PMR_Text.PackageManagerSectionDependencies,
                PMR_InspectorSectionLevel.Primary);
            if (dependencySectionExpanded)
                DrawIndented(() => DrawDependencyEditor(draft, module));

            DrawEditorFooter(target, HasConfigDraft(target.ConfigPath));
        }

        /// <summary>
        /// Editable dependency list: module id, minimum version, and optional flag per row.
        /// </summary>
        private void DrawDependencyEditor(ConfigDraft draft, PMR_ModuleJsonModule module)
        {
            if (draft == null)
                return;

            if (draft.Dependencies == null)
                draft.Dependencies = new List<PMR_ModuleJsonDependency>();

            EditorGUILayout.HelpBox(PMR_Text.ModuleConfigModifierDependencyHelp, MessageType.None);

            int removeIndex = -1;
            for (int i = 0; i < draft.Dependencies.Count; i++)
            {
                PMR_ModuleJsonDependency dependency = draft.Dependencies[i];
                if (dependency == null)
                    continue;

                EditorGUILayout.BeginHorizontal();

                EditorGUI.BeginChangeCheck();
                dependency.id = EditorGUILayout.TextField(dependency.id ?? string.Empty);
                dependency.version = EditorGUILayout.TextField(
                    dependency.version ?? string.Empty, GUILayout.Width(96f));
                dependency.optional = EditorGUILayout.ToggleLeft(
                    PMR_Text.PackageManagerDependencyOptional, dependency.optional, GUILayout.Width(64f));
                if (EditorGUI.EndChangeCheck())
                    StoreConfigDraft(draft);

                if (GUILayout.Button("\u2212", EditorStyles.miniButton, GUILayout.Width(24f)))
                    removeIndex = i;

                EditorGUILayout.EndHorizontal();
            }

            if (removeIndex >= 0)
            {
                draft.Dependencies.RemoveAt(removeIndex);
                StoreConfigDraft(draft);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(PMR_Text.ModuleConfigModifierAddDependency, GUILayout.Width(112f)))
            {
                draft.Dependencies.Add(new PMR_ModuleJsonDependency
                {
                    id = string.Empty,
                    version = string.Empty,
                    optional = false
                });
                StoreConfigDraft(draft);
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            DrawDependencyValidation(draft, module);
        }

        /// <summary>Live validation of the draft's dependency rows against the current project.</summary>
        private void DrawDependencyValidation(ConfigDraft draft, PMR_ModuleJsonModule module)
        {
            List<string> problems = ValidateDependencies(draft, module);
            for (int i = 0; i < problems.Count; i++)
                EditorGUILayout.HelpBox(problems[i], MessageType.Warning);
        }

        /// <summary>
        /// Reports self-references, duplicates, and ids that resolve to no known module.
        /// These are authoring mistakes that would otherwise surface only at install time.
        /// </summary>
        private static List<string> ValidateDependencies(ConfigDraft draft, PMR_ModuleJsonModule module)
        {
            var problems = new List<string>();
            if (draft?.Dependencies == null || draft.Dependencies.Count == 0)
                return problems;

            string ownerId = module != null && !string.IsNullOrWhiteSpace(module.id)
                ? module.id.Trim()
                : null;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < draft.Dependencies.Count; i++)
            {
                PMR_ModuleJsonDependency dependency = draft.Dependencies[i];
                if (dependency == null || string.IsNullOrWhiteSpace(dependency.id))
                    continue;

                string id = dependency.id.Trim();
                if (ownerId != null && string.Equals(id, ownerId, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add(PMR_Text.ModuleConfigModifierDependencySelfPrefix + id);
                    continue;
                }

                if (!seen.Add(id))
                    problems.Add(PMR_Text.ModuleConfigModifierDependencyDuplicatePrefix + id);
            }

            return problems;
        }

        private void BuildConfigContextMenu(GenericMenu menu, PMR_SearchTreeNode<Target> node)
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

        private void SaveConfigDraft(Target target, ConfigDraft draft)
        {
            if (!CanSave(target) || draft == null)
                return;

            var edit = new PMR_ModuleJsonGenerator.ModuleJsonEdit
            {
                DisplayName = draft.DisplayName,
                Version = draft.Version,
                FrameworkVersion = draft.FrameworkVersion,
                MinUnityVersion = draft.MinUnityVersion,
                GitUrl = draft.GitUrl,
                Summary = draft.Summary,
                Description = draft.Description,
                Dependencies = draft.Dependencies
            };

            if (!PMR_ModuleJsonGenerator.TryApplyModuleJsonEdit(target.ConfigPath, edit, out string error))
            {
                SetStatus(string.IsNullOrWhiteSpace(error)
                    ? PMR_Text.ModuleConfigModifierFailed
                    : PMR_Text.ModuleConfigModifierFailed + error, true);
                return;
            }

            ClearConfigDraft(target.ConfigPath);
            pendingKey = MakeConfigKey(target.ConfigPath);
            SetStatus(PMR_Text.ModuleConfigModifierSaved + target.ConfigPath, false);
            QueuePendingSelection();
        }

        private ConfigDraft GetConfigDraft(Target target)
        {
            ConfigDraft existing = FindConfigDraft(target.ConfigPath);
            return existing ?? CreateConfigDraft(target);
        }

        private static ConfigDraft CreateConfigDraft(Target target)
        {
            PMR_ModuleJsonModule module = target.Document.module;
            PMR_ModuleJsonPackageManager packageManager = target.Document.packageManager ??
                                                          new PMR_ModuleJsonPackageManager();
            return new ConfigDraft
            {
                ConfigPath = target.ConfigPath,
                DisplayName = module.displayName ?? string.Empty,
                Version = module.version ?? string.Empty,
                FrameworkVersion = module.frameworkVersion ?? string.Empty,
                MinUnityVersion = module.minUnityVersion ?? string.Empty,
                GitUrl = module.gitUrl ?? string.Empty,
                Summary = packageManager.summary ?? string.Empty,
                Description = packageManager.description ?? string.Empty,
                Dependencies = CloneDependencies(module.dependencies)
            };
        }

        /// <summary>Copies dependency rows so the draft never aliases the loaded document.</summary>
        private static List<PMR_ModuleJsonDependency> CloneDependencies(
            List<PMR_ModuleJsonDependency> source)
        {
            var result = new List<PMR_ModuleJsonDependency>();
            if (source == null)
                return result;

            for (int i = 0; i < source.Count; i++)
            {
                PMR_ModuleJsonDependency dependency = source[i];
                if (dependency == null) continue;

                result.Add(new PMR_ModuleJsonDependency
                {
                    id = dependency.id ?? string.Empty,
                    version = dependency.version ?? string.Empty,
                    optional = dependency.optional
                });
            }

            return result;
        }

        private void StoreConfigDraft(ConfigDraft draft)
        {
            if (draft == null || string.IsNullOrWhiteSpace(draft.ConfigPath))
                return;
            if (configDrafts == null)
                configDrafts = new List<ConfigDraft>();
            for (int i = 0; i < configDrafts.Count; i++)
            {
                if (configDrafts[i] != null &&
                    string.Equals(configDrafts[i].ConfigPath, draft.ConfigPath, StringComparison.OrdinalIgnoreCase))
                {
                    configDrafts[i] = draft;
                    return;
                }
            }

            configDrafts.Add(draft);
        }

        private ConfigDraft FindConfigDraft(string configPath)
        {
            if (configDrafts == null || string.IsNullOrWhiteSpace(configPath))
                return null;
            for (int i = 0; i < configDrafts.Count; i++)
            {
                if (configDrafts[i] != null &&
                    string.Equals(configDrafts[i].ConfigPath, configPath, StringComparison.OrdinalIgnoreCase))
                    return configDrafts[i];
            }

            return null;
        }

        private bool HasConfigDraft(string configPath)
        {
            return FindConfigDraft(configPath) != null;
        }

        private void ClearConfigDraft(string configPath)
        {
            if (configDrafts == null || string.IsNullOrWhiteSpace(configPath))
                return;
            configDrafts.RemoveAll(draft =>
                draft != null &&
                string.Equals(draft.ConfigPath, configPath, StringComparison.OrdinalIgnoreCase));
        }

        private static void CollectConfigTargets(PMR_SearchTreeNode<Target> node, ref Target single, ref int count)
        {
            if (node == null)
                return;
            if (!node.IsGroup && node.Value != null && node.Value.IsModuleConfig)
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

        private static string GetWorkspacePath(PMR_SearchTreeNode<Target> node)
        {
            if (node != null && !node.IsGroup && node.Value != null)
                return node.Value.WorkspacePath;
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
                parts.Add(module.minUnityVersion);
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

        private static string GetRelativeConfigPath(string workspacePath, string configPath)
        {
            string workspace = NormalizeKey(workspacePath);
            string config = NormalizeKey(configPath);
            if (string.IsNullOrWhiteSpace(config))
                return string.Empty;
            if (!string.IsNullOrWhiteSpace(workspace) &&
                config.StartsWith(workspace + "/", StringComparison.OrdinalIgnoreCase))
                return config.Substring(workspace.Length + 1);
            return Path.GetFileName(config);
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
        }

        private GUIStyle ItemTitleStyle()
        {
            EnsureStyles();
            return itemTitleStyle;
        }

        private void DrawOfficialEditor(Target target)
        {
            if (target.Source == null)
            {
                EditorGUILayout.HelpBox(PMR_Text.ModuleSourceEditorNoSelection, MessageType.Info);
                DrawStatus();
                return;
            }

            OfficialDraft draft = GetOfficialDraft(target);

            identityExpanded = PMR_InspectorGUI.SectionBar(
                identityExpanded, PMR_Text.ModuleCreatorModuleSection, PMR_InspectorSectionLevel.Primary);
            if (identityExpanded)
            {
                DrawIndented(() =>
                {
                    EditorGUI.BeginChangeCheck();
                    draft.DisplayName = EditorGUILayout.TextField(
                        PMR_Text.ModuleConfigModifierDisplayName, draft.DisplayName);
                    draft.Id = EditorGUILayout.TextField(PMR_Text.ModuleCreatorModuleId, draft.Id);
                    draft.MinUnityVersion = EditorGUILayout.TextField(PMR_Text.PackageManagerMinUnityVersion, draft.MinUnityVersion);
                    if (!PMR_ModuleUnityCompatibility.ValidateDeclaration(draft.MinUnityVersion, out string versionError))
                        EditorGUILayout.HelpBox(versionError, MessageType.Warning);
                    if (EditorGUI.EndChangeCheck())
                        StoreOfficialDraft(draft);
                });
            }

            EditorGUILayout.Space(4f);
            sourceExpanded = PMR_InspectorGUI.SectionBar(
                sourceExpanded, PMR_Text.PackageManagerSourceTitle, PMR_InspectorSectionLevel.Primary);
            if (sourceExpanded)
            {
                DrawIndented(() =>
                {
                    EditorGUI.BeginChangeCheck();
                    draft.GitUrl = EditorGUILayout.TextField(PMR_Text.ModuleCreatorGitUrl, draft.GitUrl);
                    if (EditorGUI.EndChangeCheck())
                        StoreOfficialDraft(draft);
                });
            }

            EditorGUILayout.Space(4f);
            introExpanded = PMR_InspectorGUI.SectionBar(
                introExpanded, PMR_Text.ModuleCreatorPackageSection, PMR_InspectorSectionLevel.Primary);
            if (introExpanded)
            {
                DrawIndented(() =>
                {
                    EditorGUI.BeginChangeCheck();
                    draft.Summary = EditorGUILayout.TextField(PMR_Text.ModuleCreatorSummary, draft.Summary);
                    EditorGUILayout.LabelField(PMR_Text.ModuleSourceEditorDescription);
                    draft.Description = EditorGUILayout.TextArea(draft.Description, GUILayout.MinHeight(72f));
                    if (EditorGUI.EndChangeCheck())
                        StoreOfficialDraft(draft);
                });
            }

            DrawEditorFooter(target, HasOfficialDraft(target.FilePath, GetSourceId(target.Source)));
        }

        private void DrawBundleEditor(Target target)
        {
            if (target.Bundle == null)
            {
                EditorGUILayout.HelpBox(PMR_Text.ModuleSourceEditorNoSelection, MessageType.Info);
                DrawStatus();
                return;
            }

            BundleDraft draft = GetBundleDraft(target);

            EditorGUI.BeginChangeCheck();
            draft.PackageName = EditorGUILayout.TextField(PMR_Text.ModuleSourceEditorPackageName, draft.PackageName);
            if (EditorGUI.EndChangeCheck())
                StoreBundleDraft(draft);

            EditorGUILayout.Space(8f);
            modulesExpanded = PMR_InspectorGUI.SectionBar(
                modulesExpanded,
                PMR_Text.ModuleSourceEditorTabBundle,
                PMR_InspectorSectionLevel.Primary,
                PMR_Text.ModuleSourceEditorModuleCountPrefix + draft.Modules.Count);
            if (modulesExpanded)
            {
                DrawIndented(() =>
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(PMR_Text.ModuleSourceEditorModuleName, GUILayout.MinWidth(80f));
                    EditorGUILayout.LabelField(PMR_Text.ModuleSourceEditorGitUrl, GUILayout.MinWidth(120f));
                    GUILayout.Space(24f);
                    EditorGUILayout.EndHorizontal();

                    int removeIndex = -1;
                    for (int i = 0; i < draft.Modules.Count; i++)
                    {
                        PMR_ModuleBundleModule module = draft.Modules[i];
                        if (module == null)
                            module = new PMR_ModuleBundleModule();

                        EditorGUILayout.BeginHorizontal();
                        EditorGUI.BeginChangeCheck();
                        module.displayName = EditorGUILayout.TextField(module.displayName ?? string.Empty);
                        module.gitUrl = EditorGUILayout.TextField(module.gitUrl ?? string.Empty);
                        if (EditorGUI.EndChangeCheck())
                        {
                            draft.Modules[i] = module;
                            StoreBundleDraft(draft);
                        }

                        if (GUILayout.Button("-", GUILayout.Width(22f)))
                            removeIndex = i;
                        EditorGUILayout.EndHorizontal();
                    }

                    if (removeIndex >= 0)
                    {
                        draft.Modules.RemoveAt(removeIndex);
                        StoreBundleDraft(draft);
                    }

                    EditorGUILayout.Space(4f);
                    if (GUILayout.Button(PMR_Text.ModuleSourceEditorAddModule, GUILayout.Height(22f)))
                    {
                        draft.Modules.Add(new PMR_ModuleBundleModule
                        {
                            displayName = string.Empty,
                            gitUrl = string.Empty
                        });
                        StoreBundleDraft(draft);
                    }
                });
            }

            DrawEditorFooter(target, HasBundleDraft(target.FilePath));
        }

        private void DrawEditorFooter(Target target, bool dirty)
        {
            if (dirty)
            {
                EditorGUILayout.Space(6f);
                EditorGUILayout.HelpBox(PMR_Text.ModuleSourceEditorDirty, MessageType.Warning);
            }

            EditorGUILayout.Space(10f);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!dirty))
            {
                if (GUILayout.Button(PMR_Text.ModuleSourceEditorRevert, GUILayout.Height(28f)))
                    RevertTarget(target);
            }

            GUILayout.FlexibleSpace();
            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = EditorGUIUtility.isProSkin
                ? new Color(0.20f, 0.63f, 0.92f, 1f)
                : new Color(0.20f, 0.54f, 0.80f, 1f);
            if (GUILayout.Button(PMR_Text.ModuleSourceEditorSave, GUILayout.Width(160f), GUILayout.Height(28f)))
                SaveTarget(target);
            GUI.backgroundColor = previous;
            EditorGUILayout.EndHorizontal();
            DrawStatus();
        }

        private void CreateOfficialSource(PMR_SearchTreeNode<Target> contextNode)
        {
            Target context = GetEditingTarget(contextNode);
            PMR_ModulePackageRegistryFile file = ResolveRegistryFile(context);
            if (file == null || file.Document == null)
            {
                SetStatus(PMR_Text.ModuleSourceEditorOfficialHelp, true);
                return;
            }

            PMR_ModulePackageRegistrySource source = PMR_ModulePackageRegistry.CreateSourceTemplate();
            source.id = UniqueSourceId(file.Document, source.id);
            if (file.Document.sources == null)
                file.Document.sources = new List<PMR_ModulePackageRegistrySource>();
            file.Document.sources.Add(source);

            if (!PMR_ModulePackageRegistry.TryWrite(file.AssetPath, file.Document, out string error))
            {
                SetStatus(PMR_Text.ModuleSourceEditorSaveFailed + error, true);
                return;
            }

            pendingKey = MakeOfficialKey(file.AssetPath, source.id);
            SetStatus(PMR_Text.ModuleSourceEditorSaved + file.AssetPath, false);
            AssetDatabase.Refresh();
            QueuePendingSelection();
        }

        private void CreateBundle()
        {
            PMR_ModulePackageConfigPaths.EnsureBundlesFolder();
            string path = EditorUtility.SaveFilePanelInProject(
                PMR_Text.ModuleSourceEditorCreateBundle,
                PMR_ModulePackageConfigPaths.SanitizeFileName(PMR_Text.ModuleSourceEditorNewBundleName),
                "json",
                PMR_Text.ModuleSourceEditorCreateBundleHelp,
                PMR_ModulePackageConfigPaths.BundlesFolderAssetPath);
            if (string.IsNullOrWhiteSpace(path))
                return;

            string packageName = Path.GetFileNameWithoutExtension(path);
            if (!PMR_ModuleBundleStore.TryWrite(path, PMR_ModuleBundleStore.CreateDocument(packageName),
                    out string error))
            {
                SetStatus(PMR_Text.ModuleSourceEditorSaveFailed + error, true);
                return;
            }

            pendingKey = MakeBundleKey(path);
            SetStatus(PMR_Text.ModuleSourceEditorSaved + path, false);
            AssetDatabase.Refresh();
            QueuePendingSelection();
        }

        private void SaveTarget(Target target)
        {
            if (!CanSave(target))
                return;

            GUI.FocusControl(null);
            if (target.IsModuleConfig)
            {
                SaveConfigDraft(target, GetConfigDraft(target));
                return;
            }

            if (target.IsBundle)
            {
                BundleDraft draft = GetBundleDraft(target);
                target.Bundle.id = draft.Id;
                target.Bundle.packageName = draft.PackageName ?? string.Empty;
                target.Bundle.modules = CloneModules(draft.Modules);
                if (!PMR_ModuleBundleStore.TryWrite(target.FilePath, target.Bundle, out string error))
                {
                    SetStatus(PMR_Text.ModuleSourceEditorSaveFailed + error, true);
                    return;
                }

                ClearBundleDraft(target.FilePath);
                pendingKey = MakeBundleKey(target.FilePath);
            }
            else
            {
                OfficialDraft draft = GetOfficialDraft(target);
                if (!PMR_ModuleUnityCompatibility.ValidateDeclaration(draft.MinUnityVersion, out string versionError))
                {
                    SetStatus(versionError, true);
                    return;
                }
                ApplyOfficialDraft(target.Source, draft);
                if (!PMR_ModulePackageRegistry.TryWrite(target.FilePath, target.Registry, out string error))
                {
                    SetStatus(PMR_Text.ModuleSourceEditorSaveFailed + error, true);
                    return;
                }

                ClearOfficialDraft(target.FilePath, draft.SourceId);
                pendingKey = MakeOfficialKey(target.FilePath, draft.Id);
            }

            SetStatus(PMR_Text.ModuleSourceEditorSaved + target.FilePath, false);
            AssetDatabase.Refresh();
            QueuePendingSelection();
        }

        private void RevertTarget(Target target)
        {
            if (target == null)
                return;

            if (target.IsModuleConfig)
                ClearConfigDraft(target.ConfigPath);
            else if (target.IsBundle)
                ClearBundleDraft(target.FilePath);
            else
                ClearOfficialDraft(target.FilePath, GetSourceId(target.Source));

            status = string.Empty;
            statusIsError = false;
            GUI.FocusControl(null);
        }

        private void ImportBundle(Target target)
        {
            if (target == null || !target.IsBundle)
                return;

            if (HasBundleDraft(target.FilePath) &&
                !EditorUtility.DisplayDialog(
                    PMR_Text.ModuleSourceEditorImportBundle,
                    PMR_Text.ModuleSourceEditorDirty,
                    PMR_Text.ModuleSourceEditorImportBundle,
                    PMR_Text.PackageManagerCancel))
            {
                return;
            }

            RunBundleImport(target.FilePath);
        }

        private void RunBundleImport(string path)
        {
            PMR_ModulePackageImportResult result = PMR_ModulePackageImporter.ImportFromBundle(path, false);
            if (result.RequiresOverwrite)
            {
                string conflicts = string.Join(Environment.NewLine, result.ConflictingWorkspacePaths.ToArray());
                if (!EditorUtility.DisplayDialog(
                        PMR_Text.PackageManagerImportOverwriteTitle,
                        PMR_Text.PackageManagerImportOverwriteMessage + Environment.NewLine + conflicts,
                        PMR_Text.PackageManagerImportOverwrite,
                        PMR_Text.PackageManagerCancel))
                {
                    return;
                }

                result = PMR_ModulePackageImporter.ImportFromBundle(path, true);
            }

            if (!result.Succeeded)
            {
                string detail = string.IsNullOrWhiteSpace(result.GitOutput)
                    ? result.Error
                    : result.Error + Environment.NewLine + result.GitOutput;
                SetStatus(PMR_Text.PackageManagerImportFailedPrefix + detail, true);
                return;
            }

            PMR_ModuleCatalogStore.SyncFromCurrentProject();
            SetStatus(
                PMR_Text.PackageManagerImportSuccessPrefix + result.ImportedWorkspacePaths.Count +
                PMR_Text.PackageManagerImportSuccessSuffix, false);
            AssetDatabase.Refresh();
        }

        private static bool CanSave(Target target)
        {
            if (target == null)
                return false;
            if (target.IsModuleConfig)
            {
                return !string.IsNullOrWhiteSpace(target.ConfigPath) &&
                       target.Document != null &&
                       target.Document.module != null;
            }

            if (string.IsNullOrWhiteSpace(target.FilePath))
                return false;
            if (target.IsBundle)
                return target.Bundle != null;
            return target.Source != null && target.Registry != null;
        }

        private OfficialDraft GetOfficialDraft(Target target)
        {
            OfficialDraft existing = FindOfficialDraft(target.FilePath, GetSourceId(target.Source));
            if (existing != null)
                return existing;
            return CreateOfficialDraft(target);
        }

        private OfficialDraft CreateOfficialDraft(Target target)
        {
            PMR_ModulePackageRegistrySource source = target.Source;
            return new OfficialDraft
            {
                FilePath = target.FilePath,
                SourceId = GetSourceId(source),
                Id = GetDisplayId(source),
                DisplayName = source.displayName ?? string.Empty,
                MinUnityVersion = source.minUnityVersion ?? string.Empty,
                Summary = source.summary ?? string.Empty,
                Description = JoinParagraphs(source),
                GitUrl = source.gitUrl ?? string.Empty
            };
        }

        private void StoreOfficialDraft(OfficialDraft draft)
        {
            if (draft == null)
                return;
            if (officialDrafts == null)
                officialDrafts = new List<OfficialDraft>();

            for (int i = 0; i < officialDrafts.Count; i++)
            {
                if (SameOfficialDraft(officialDrafts[i], draft.FilePath, draft.SourceId))
                {
                    officialDrafts[i] = draft;
                    return;
                }
            }

            officialDrafts.Add(draft);
        }

        private OfficialDraft FindOfficialDraft(string filePath, string sourceId)
        {
            if (officialDrafts == null)
                return null;
            for (int i = 0; i < officialDrafts.Count; i++)
            {
                if (SameOfficialDraft(officialDrafts[i], filePath, sourceId))
                    return officialDrafts[i];
            }

            return null;
        }

        private bool HasOfficialDraft(string filePath, string sourceId)
        {
            return FindOfficialDraft(filePath, sourceId) != null;
        }

        private void ClearOfficialDraft(string filePath, string sourceId)
        {
            if (officialDrafts == null)
                return;
            officialDrafts.RemoveAll(draft => SameOfficialDraft(draft, filePath, sourceId));
        }

        private static bool SameOfficialDraft(OfficialDraft draft, string filePath, string sourceId)
        {
            return draft != null &&
                   string.Equals(draft.FilePath, filePath, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(draft.SourceId, sourceId, StringComparison.Ordinal);
        }

        private static void ApplyOfficialDraft(PMR_ModulePackageRegistrySource source, OfficialDraft draft)
        {
            string id = (draft.Id ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(source.id))
                source.id = id;
            source.moduleId = id;
            source.registryId = id;
            source.displayName = (draft.DisplayName ?? string.Empty).Trim();
            source.minUnityVersion = (draft.MinUnityVersion ?? string.Empty).Trim();
            source.summary = (draft.Summary ?? string.Empty).Trim();
            source.gitUrl = (draft.GitUrl ?? string.Empty).Trim();
            source.descriptionParagraphs = SplitParagraphs(draft.Description);
            source.description = source.descriptionParagraphs.Count == 1
                ? source.descriptionParagraphs[0]
                : string.Empty;
        }

        private static string GetDisplayId(PMR_ModulePackageRegistrySource source)
        {
            if (source == null)
                return string.Empty;
            if (!string.IsNullOrWhiteSpace(source.moduleId))
                return source.moduleId;
            if (!string.IsNullOrWhiteSpace(source.registryId))
                return source.registryId;
            return source.id ?? string.Empty;
        }

        private BundleDraft GetBundleDraft(Target target)
        {
            BundleDraft existing = FindBundleDraft(target.FilePath);
            if (existing != null)
                return existing;
            return CreateBundleDraft(target);
        }

        private static BundleDraft CreateBundleDraft(Target target)
        {
            return new BundleDraft
            {
                FilePath = target.FilePath,
                Id = target.Bundle.id ?? string.Empty,
                PackageName = target.Bundle.packageName ?? string.Empty,
                Modules = CloneModules(target.Bundle.modules)
            };
        }

        private void StoreBundleDraft(BundleDraft draft)
        {
            if (draft == null)
                return;
            if (bundleDrafts == null)
                bundleDrafts = new List<BundleDraft>();

            for (int i = 0; i < bundleDrafts.Count; i++)
            {
                if (bundleDrafts[i] != null &&
                    string.Equals(bundleDrafts[i].FilePath, draft.FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    bundleDrafts[i] = draft;
                    return;
                }
            }

            bundleDrafts.Add(draft);
        }

        private BundleDraft FindBundleDraft(string filePath)
        {
            if (bundleDrafts == null)
                return null;
            for (int i = 0; i < bundleDrafts.Count; i++)
            {
                if (bundleDrafts[i] != null &&
                    string.Equals(bundleDrafts[i].FilePath, filePath, StringComparison.OrdinalIgnoreCase))
                    return bundleDrafts[i];
            }

            return null;
        }

        private bool HasBundleDraft(string filePath)
        {
            return FindBundleDraft(filePath) != null;
        }

        private void ClearBundleDraft(string filePath)
        {
            if (bundleDrafts == null)
                return;
            bundleDrafts.RemoveAll(draft =>
                draft != null && string.Equals(draft.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
        }

        private PMR_ModulePackageRegistryFile ResolveRegistryFile(Target context)
        {
            List<PMR_ModulePackageRegistryFile> files = PMR_ModulePackageRegistry.LoadRegistryFiles();
            string path = context != null ? context.FilePath : null;
            if (!string.IsNullOrWhiteSpace(path))
            {
                for (int i = 0; i < files.Count; i++)
                {
                    if (files[i] != null &&
                        string.Equals(files[i].AssetPath, path, StringComparison.OrdinalIgnoreCase))
                        return files[i];
                }
            }

            if (context != null && context.Registry != null)
            {
                return new PMR_ModulePackageRegistryFile
                {
                    AssetPath = context.FilePath,
                    Document = context.Registry
                };
            }

            return files.Count > 0 ? files[0] : null;
        }

        private Target GetEditingTarget(PMR_SearchTreeNode<Target> node)
        {
            if (node == null)
                return null;
            if (!node.IsGroup)
                return node.Value;

            if (selectedTab == ConfigTab)
            {
                Target single = null;
                int count = 0;
                CollectConfigTargets(node, ref single, ref count);
                return count == 1 ? single : null;
            }

            return GetSingleChildTarget(node);
        }

        private static Target GetSingleChildTarget(PMR_SearchTreeNode<Target> node)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.Key))
                return null;
            if (node.Key.StartsWith("registry:", StringComparison.Ordinal))
            {
                return new Target
                {
                    Kind = TargetKind.Official,
                    FilePath = node.Key.Substring("registry:".Length)
                };
            }

            return null;
        }

        private void QueuePendingSelection()
        {
            EditorApplication.delayCall += ApplyPendingSelection;
        }

        private void ApplyPendingSelection()
        {
            if (this == null || string.IsNullOrWhiteSpace(pendingKey))
                return;

            ReloadTree();
            for (int i = 0; i < builtTargets.Count; i++)
            {
                Target target = builtTargets[i];
                if (target == null)
                    continue;
                string key = target.IsModuleConfig
                    ? MakeConfigKey(target.ConfigPath)
                    : target.IsBundle
                        ? MakeBundleKey(target.FilePath)
                        : MakeOfficialKey(target.FilePath, GetSourceId(target.Source));
                if (target.IsModuleConfig &&
                    !string.Equals(key, pendingKey, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(MakeWorkspaceKey(target.WorkspacePath), pendingKey,
                        StringComparison.OrdinalIgnoreCase))
                {
                    pendingKey = string.Empty;
                    SelectItem(target);
                    return;
                }
                if (!string.Equals(key, pendingKey, StringComparison.OrdinalIgnoreCase))
                    continue;
                pendingKey = string.Empty;
                SelectItem(target);
                return;
            }
        }

        private void SetStatus(string message, bool isError)
        {
            status = message ?? string.Empty;
            statusIsError = isError;
            operationStatus = status;
            if (isError && !string.IsNullOrWhiteSpace(message))
                Debug.LogWarning(message);
            Repaint();
        }

        private void DrawStatus()
        {
            string text = string.IsNullOrWhiteSpace(status) ? operationStatus : status;
            if (string.IsNullOrWhiteSpace(text))
                return;
            EditorGUILayout.Space(8f);
            EditorGUILayout.HelpBox(text, statusIsError ? MessageType.Error : MessageType.Info);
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

        private static void RevealAsset(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (asset == null)
            {
                EditorUtility.RevealInFinder(PMR_ModulePackagePathUtility.ToAbsolutePath(path));
                return;
            }

            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        private static int CountItems(PMR_SearchTreeNode<Target> node)
        {
            if (node == null)
                return 0;
            int count = node.IsGroup ? 0 : 1;
            IReadOnlyList<PMR_SearchTreeNode<Target>> children = node.Children;
            for (int i = 0; i < children.Count; i++)
                count += CountItems(children[i]);
            return count;
        }

        private static string GetOfficialLabel(Target target)
        {
            if (target == null || target.Source == null)
                return string.Empty;
            if (!string.IsNullOrWhiteSpace(target.Source.displayName))
                return target.Source.displayName;
            if (!string.IsNullOrWhiteSpace(target.Source.moduleId))
                return target.Source.moduleId;
            return target.Source.id ?? Path.GetFileName(target.FilePath);
        }

        private static string GetBundleLabel(Target target)
        {
            if (target == null)
                return string.Empty;
            if (target.Bundle != null && !string.IsNullOrWhiteSpace(target.Bundle.packageName))
                return target.Bundle.packageName;
            return Path.GetFileNameWithoutExtension(target.FilePath);
        }

        private static string BuildBundleSearchText(PMR_ModuleBundleDocument document)
        {
            if (document == null || document.modules == null)
                return string.Empty;
            var parts = new List<string>();
            for (int i = 0; i < document.modules.Count; i++)
            {
                PMR_ModuleBundleModule module = document.modules[i];
                if (module == null)
                    continue;
                parts.Add(module.displayName);
                parts.Add(module.gitUrl);
            }

            return string.Join(" ", parts);
        }

        private static string GetSourceId(PMR_ModulePackageRegistrySource source)
        {
            return source == null ? string.Empty : source.id ?? string.Empty;
        }

        private static int FindSourceIndex(
            PMR_ModulePackageRegistryDocument document, PMR_ModulePackageRegistrySource source)
        {
            if (document == null || document.sources == null || source == null)
                return -1;
            for (int i = 0; i < document.sources.Count; i++)
            {
                if (ReferenceEquals(document.sources[i], source))
                    return i;
                if (document.sources[i] != null &&
                    !string.IsNullOrWhiteSpace(source.id) &&
                    string.Equals(document.sources[i].id, source.id, StringComparison.Ordinal))
                    return i;
            }

            return -1;
        }

        private static string UniqueSourceId(PMR_ModulePackageRegistryDocument document, string desired)
        {
            desired = string.IsNullOrWhiteSpace(desired) ? "new-module" : desired.Trim();
            if (document == null || document.sources == null)
                return desired;

            string candidate = desired;
            int suffix = 2;
            while (ContainsSourceId(document, candidate))
            {
                candidate = desired + "-" + suffix;
                suffix++;
            }

            return candidate;
        }

        private static bool ContainsSourceId(PMR_ModulePackageRegistryDocument document, string id)
        {
            for (int i = 0; i < document.sources.Count; i++)
            {
                if (document.sources[i] != null &&
                    string.Equals(document.sources[i].id, id, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static List<PMR_ModuleBundleModule> CloneModules(IReadOnlyList<PMR_ModuleBundleModule> modules)
        {
            var result = new List<PMR_ModuleBundleModule>();
            if (modules == null)
                return result;
            for (int i = 0; i < modules.Count; i++)
            {
                PMR_ModuleBundleModule module = modules[i];
                result.Add(new PMR_ModuleBundleModule
                {
                    displayName = module != null ? module.displayName ?? string.Empty : string.Empty,
                    gitUrl = module != null ? module.gitUrl ?? string.Empty : string.Empty
                });
            }

            return result;
        }

        private static string JoinParagraphs(PMR_ModulePackageRegistrySource source)
        {
            if (source == null)
                return string.Empty;
            if (source.descriptionParagraphs != null && source.descriptionParagraphs.Count > 0)
                return string.Join("\n\n", source.descriptionParagraphs.ToArray());
            return source.description ?? string.Empty;
        }

        private static List<string> SplitParagraphs(string text)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(text))
                return result;

            string[] parts = text.Replace("\r\n", "\n").Split(new[] { "\n\n" }, StringSplitOptions.None);
            for (int i = 0; i < parts.Length; i++)
            {
                string paragraph = parts[i].Trim();
                if (!string.IsNullOrWhiteSpace(paragraph))
                    result.Add(paragraph);
            }

            return result;
        }

        private static string MakeOfficialKey(string filePath, string sourceId)
        {
            return "official:" + NormalizeKey(filePath) + ":" + (sourceId ?? string.Empty);
        }

        private static string MakeBundleKey(string filePath)
        {
            return "bundle:" + NormalizeKey(filePath);
        }

        private static string MakeConfigKey(string configPath)
        {
            return "config:" + NormalizeKey(configPath);
        }

        private static string MakeWorkspaceKey(string workspacePath)
        {
            return "workspace:" + NormalizeKey(workspacePath);
        }

        private static string NormalizeKey(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? string.Empty : path.Replace('\\', '/').Trim().TrimEnd('/');
        }
    }
}
