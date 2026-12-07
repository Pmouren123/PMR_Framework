using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public sealed class PMR_ModulePackageManagerWindow : PMR_SearchTreeEditorWindow<PMR_ModulePackageInfo>
    {
        private const float HeaderPadding = 8f;
        private const float HeaderLineHeight = 20f;
        private const string RevealInExplorerLabel = "在资源管理器中定位";
        private const string PendingImportSyncKey = "PMR.ModulePackageManager.PendingImportSync";
        private const string LocalOfficialGroupKey = "category:local:official";
        private const string LocalUserGroupKey = "category:local:user";
        private const string LocalOfficialLabel = "\u5B98\u65B9";
        private const string LocalUserLabel = "\u81EA\u6709";
        private const string LocalOfficialCategoryLabel = "\u672C\u5730 / \u5B98\u65B9";
        private const string LocalUserCategoryLabel = "\u672C\u5730 / \u81EA\u6709";

        private string operationStatus;
        private GUIStyle headerTitleStyle;
        private GUIStyle headerSubTitleStyle;
        private GUIStyle sectionTitleStyle;
        private GUIStyle chipStyle;
        private GUIStyle metricLabelStyle;
        private GUIStyle cardStyle;
        private GUIStyle actionStyle;
        private GUIStyle filterStyle;
        private readonly Queue<PackageQueueOperation> packageQueue = new Queue<PackageQueueOperation>();
        private bool packageQueueRunning;
        private bool packageQueueRefreshPending;

        /// <summary>Filter applied to the tree: all packages, installed only, installable only, or dependency problems.</summary>
        private PackageFilter packageFilter = PackageFilter.All;

        /// <summary>Universe of packages the current tree was built from, reused for dependency resolution.</summary>
        private readonly List<PMR_ModulePackageInfo> packageUniverse = new List<PMR_ModulePackageInfo>();

        /// <summary>Resolution cache keyed by package identity, rebuilt with the tree.</summary>
        private readonly Dictionary<string, PMR_ModuleDependencyReport> dependencyReports =
            new Dictionary<string, PMR_ModuleDependencyReport>(StringComparer.OrdinalIgnoreCase);

        private enum PackageFilter
        {
            All,
            Installed,
            Available,
            Issues
        }

        [MenuItem(PMR_Text.MenuPackageManager, false, 10000)]
        private static void OpenChinese()
        {
            OpenWindow();
        }

        private static void OpenWindow()
        {
            GetWindow<PMR_ModulePackageManagerWindow>(PMR_Text.PackageManagerWindowTitle);
        }

        protected override void OnEnable()
        {
            bool pendingImportSync = SessionState.GetBool(PendingImportSyncKey, false);
            SyncCatalog(false, false);
            base.OnEnable();
            minSize = new Vector2(780f, 480f);
            if (pendingImportSync)
            {
                SessionState.SetBool(PendingImportSyncKey, false);
                operationStatus = PMR_Text.PackageManagerImportRefreshCompleted;
            }
        }

        protected override void OnDisable()
        {
            packageQueue.Clear();
            packageQueueRunning = false;
            packageQueueRefreshPending = false;
            base.OnDisable();
        }

        protected override bool ShowPingButton => false;
        protected override bool ShowDeleteButton => false;
        protected override bool ShowDeleteForMultiSelection => false;
        protected override bool ShowDefaultContextItemsForMultiSelection => false;
        protected override float MinimumLeftPaneWidth => 220f;
        protected override float MinimumRightPaneWidth => 460f;
        protected override float WindowHeaderHeight => 110f;

        protected override void DrawWindowHeader(Rect rect)
        {
            EditorGUI.DrawRect(rect, GetWindowSurfaceColor());
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 3f), GetAccentColor());
            Rect mark = new Rect(rect.x + 18f, rect.y + 18f, 46f, 40f);
            EditorGUI.DrawRect(mark, GetAccentBadgeBackground());
            GUI.Label(mark, "PMR", ChipStyle());
            GUI.Label(new Rect(rect.x + 76f, rect.y + 14f, 320f, 26f),
                PMR_Text.PackageManagerWindowTitle, HeaderTitleStyle());
            GUI.Label(new Rect(rect.x + 76f, rect.y + 43f, rect.width - 390f, 20f),
                "发现模块 · 管理安装 · 追踪依赖", HeaderSubTitleStyle());
            if (GUI.Button(new Rect(rect.xMax - 260f, rect.y + 24f, 94f, 28f),
                    PMR_Text.PackageManagerImport + "  ▾", ActionStyle()))
                ShowImportMenu();
            if (GUI.Button(new Rect(rect.xMax - 158f, rect.y + 24f, 62f, 28f),
                    "更新", ActionStyle()))
                UpdateSelectedPackages();
            if (GUI.Button(new Rect(rect.xMax - 88f, rect.y + 24f, 70f, 28f),
                    "更多  ▾", ActionStyle()))
                ShowMaintenanceMenu();
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + 74f, rect.width, 1f), GetBorderColor());
            GUILayout.BeginArea(new Rect(rect.x + 18f, rect.y + 80f, rect.width - 36f, 26f));
            DrawFilterBar();
            GUILayout.EndArea();
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), GetBorderColor());
        }

        private void ShowImportMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent(PMR_Text.PackageManagerImportDisk), false, SelectAndImportFromDisk);
            menu.AddItem(new GUIContent(PMR_Text.PackageManagerImportGit), false,
                () => PMR_ModulePackageGitImportWindow.Open(ImportFromGit));
            AddBundleMenuItems(menu, PMR_Text.PackageManagerImportBundle + "/");
            menu.ShowAsContext();
        }

        private void ShowMaintenanceMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent(PMR_Text.PackageManagerCheckUpdates), false,
                () => CheckForUpdates(GetSelectedPackageItems(SelectedNodes)));
            if (string.IsNullOrWhiteSpace(PMR_Framework.GitUrl))
                menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerUpdateFramework));
            else
                menu.AddItem(new GUIContent(PMR_Text.PackageManagerUpdateFramework), false, UpdateFramework);
            menu.ShowAsContext();
        }

        private void UpdateSelectedPackages()
        {
            if (packageQueueRunning) return;
            var items = new List<PMR_ModulePackageInfo>();
            foreach (PMR_SearchTreeNode<PMR_ModulePackageInfo> node in SelectedNodes)
                CollectUpdatePackages(node, items);
            if (items.Count == 0)
            {
                operationStatus = "请先选择需要更新的模块或分类（模块需配置 Git 地址）。";
                EditorUtility.DisplayDialog("更新模块", operationStatus, "确定");
                return;
            }

            string message = "将重新克隆以下模块并覆盖本地文件，本地修改会丢失：\n\n" +
                             string.Join(Environment.NewLine, GetPackageLabels(items).ToArray());
            if (!EditorUtility.DisplayDialog("更新模块", message, "克隆并覆盖", PMR_Text.PackageManagerCancel))
                return;
            var urls = new HashSet<string>(StringComparer.Ordinal);
            foreach (PMR_ModulePackageInfo item in items)
            {
                string url = GetCloneGitUrl(item);
                if (!urls.Add(url)) continue;
                PackageQueueOperation operation = PackageQueueOperation.Clone(url, item);
                operation.ForceOverwrite = true;
                packageQueue.Enqueue(operation);
            }
            StartPackageQueue();
        }

        private static void CollectUpdatePackages(PMR_SearchTreeNode<PMR_ModulePackageInfo> node,
            List<PMR_ModulePackageInfo> items)
        {
            if (node == null) return;
            if (node.IsGroup)
            {
                foreach (PMR_SearchTreeNode<PMR_ModulePackageInfo> child in node.Children)
                    CollectUpdatePackages(child, items);
            }
            else if (CanQuickClone(node.Value) && !items.Contains(node.Value))
                items.Add(node.Value);
        }

        protected override bool CanDeleteItem(PMR_ModulePackageInfo item)
        {
            return item != null &&
                   item.Source != null &&
                   item.Source.BuiltIn &&
                   !item.Source.IsOfficial &&
                   !string.IsNullOrWhiteSpace(item.WorkspacePath);
        }

        protected override bool ConfirmDeleteItem(PMR_ModulePackageInfo item)
        {
            if (item == null)
                return false;

            string label = string.IsNullOrWhiteSpace(item.DisplayName) ? item.ModuleId : item.DisplayName;
            return EditorUtility.DisplayDialog(
                PMR_Text.PackageManagerDeleteLocalTitle,
                PMR_Text.PackageManagerDeleteLocalConfirmPrefix + label,
                PMR_Text.PackageManagerDeleteLocal,
                "取消");
        }

        protected override void DeleteItem(PMR_ModulePackageInfo item)
        {
            if (!CanDeleteItem(item))
                return;

            string deletePath = item.WorkspacePath;
            bool deleted = !string.IsNullOrWhiteSpace(deletePath) && AssetDatabase.DeleteAsset(deletePath);
            if (!deleted && !string.IsNullOrWhiteSpace(item.ConfigPath))
                deleted = AssetDatabase.DeleteAsset(item.ConfigPath);

            if (!deleted)
            {
                operationStatus = PMR_Text.PackageManagerDeleteLocalFailedPrefix + (item.DisplayName ?? item.ModuleId);
                Debug.LogWarning(operationStatus);
                return;
            }

            PMR_ModulePackageImportOriginStore.Remove(deletePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            SyncCatalog(false, false);
            operationStatus = PMR_Text.PackageManagerDeleteLocalSuccessPrefix + (item.DisplayName ?? item.ModuleId);
        }

        protected override IEnumerable<PMR_SearchTreeNode<PMR_ModulePackageInfo>> BuildTree()
        {
            RefreshDependencyModel();

            var officialGroup = PMR_SearchTreeNode<PMR_ModulePackageInfo>.Group(
                "category:official",
                PMR_Text.PackageManagerCategoryOfficial);
            var localGroup = PMR_SearchTreeNode<PMR_ModulePackageInfo>.Group(
                "category:local",
                PMR_Text.PackageManagerCategoryLocal);
            var localOfficialGroup = PMR_SearchTreeNode<PMR_ModulePackageInfo>.Group(
                LocalOfficialGroupKey,
                LocalOfficialLabel);
            var localUserGroup = PMR_SearchTreeNode<PMR_ModulePackageInfo>.Group(
                LocalUserGroupKey,
                LocalUserLabel);
            var myGroup = PMR_SearchTreeNode<PMR_ModulePackageInfo>.Group(
                "category:my",
                PMR_Text.PackageManagerCategoryMy);

            List<PMR_ModulePackageInfo> officialRegistrations =
                PMR_ModulePackageRegistry.LoadOfficialRegistrations();
            for (int i = 0; i < officialRegistrations.Count; i++)
            {
                if (MatchesFilter(officialRegistrations[i]))
                    AddPackageToGroup(officialGroup, officialRegistrations[i]);
            }

            List<PMR_ModulePackageInfo> packages = PMR_ModulePackageReader.ReadAll();
            for (int i = 0; i < packages.Count; i++)
            {
                PMR_ModulePackageInfo package = packages[i];
                if (package == null || package.Source == null) continue;
                if (package.Source.BuiltIn) continue;
                if (!MatchesFilter(package)) continue;

                AddPackageToGroup(myGroup, package);
            }

            List<PMR_ModulePackageInfo> localPackages = PMR_ModulePackageReader.ReadLocalPackages();
            for (int i = 0; i < localPackages.Count; i++)
            {
                PMR_ModulePackageInfo package = localPackages[i];
                if (!MatchesFilter(package)) continue;

                PMR_SearchTreeNode<PMR_ModulePackageInfo> target =
                    package.LocalOwnership == PMR_ModulePackageOwnership.Official
                        ? localOfficialGroup
                        : localUserGroup;
                AddPackageToGroup(target, package);
            }

            // Attach sub-groups only when the active filter left something inside them.
            if (HasAnyItem(localOfficialGroup)) localGroup.Add(localOfficialGroup);
            if (HasAnyItem(localUserGroup)) localGroup.Add(localUserGroup);

            var roots = new List<PMR_SearchTreeNode<PMR_ModulePackageInfo>>();
            if (HasAnyItem(officialGroup)) roots.Add(officialGroup);
            if (HasAnyItem(localGroup)) roots.Add(localGroup);
            if (HasAnyItem(myGroup)) roots.Add(myGroup);
            return roots;
        }

        /// <summary>
        /// Rebuilds the package universe and dependency resolution cache used by the tree,
        /// the filter, and the details pane.
        /// </summary>
        private void RefreshDependencyModel()
        {
            packageUniverse.Clear();
            dependencyReports.Clear();

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddToUniverse(PMR_ModulePackageReader.ReadLocalPackages(), seen);
            AddToUniverse(PMR_ModulePackageRegistry.LoadOfficialRegistrations(), seen);
            AddToUniverse(PMR_ModulePackageReader.ReadAll(), seen);

            Dictionary<string, PMR_ModuleDependencyReport> reports =
                PMR_ModuleDependencyResolver.ResolveAll(packageUniverse);
            foreach (KeyValuePair<string, PMR_ModuleDependencyReport> pair in reports)
                dependencyReports[pair.Key] = pair.Value;
        }

        private void AddToUniverse(
            List<PMR_ModulePackageInfo> incoming,
            HashSet<string> seen)
        {
            if (incoming == null) return;
            for (int i = 0; i < incoming.Count; i++)
            {
                PMR_ModulePackageInfo package = incoming[i];
                if (package == null) continue;

                string key = PMR_ModuleDependencyResolver.GetPackageKey(package);
                if (string.IsNullOrWhiteSpace(key) || !seen.Add(key))
                    continue;

                packageUniverse.Add(package);
            }
        }

        private PMR_ModuleDependencyReport GetDependencyReport(PMR_ModulePackageInfo package)
        {
            if (package == null)
                return null;

            string key = PMR_ModuleDependencyResolver.GetPackageKey(package);
            if (string.IsNullOrWhiteSpace(key))
                return null;

            dependencyReports.TryGetValue(key, out PMR_ModuleDependencyReport report);
            return report;
        }

        private bool MatchesFilter(PMR_ModulePackageInfo package)
        {
            if (package == null) return false;

            switch (packageFilter)
            {
                case PackageFilter.Installed:
                    return PMR_ModuleDependencyResolver.IsInstalled(package);
                case PackageFilter.Available:
                    return !PMR_ModuleDependencyResolver.IsInstalled(package) &&
                           !string.IsNullOrWhiteSpace(GetCloneGitUrl(package));
                case PackageFilter.Issues:
                    PMR_ModuleDependencyReport report = GetDependencyReport(package);
                    return report != null && report.HasBlockingIssue;
                default:
                    return true;
            }
        }

        /// <summary>Drops groups whose subtree holds no package rows, so filtering never leaves empty headers.</summary>
        private static bool HasAnyItem(PMR_SearchTreeNode<PMR_ModulePackageInfo> node)
        {
            if (node == null)
                return false;
            if (!node.IsGroup)
                return true;

            for (int i = 0; i < node.Children.Count; i++)
            {
                if (HasAnyItem(node.Children[i]))
                    return true;
            }

            return false;
        }

        protected override void DrawDetailsToolbar(PMR_SearchTreeNode<PMR_ModulePackageInfo> node)
        {
            // Dependency-aware install for the whole selection.
            List<PMR_ModulePackageInfo> selectedItems = GetSelectedPackageItems(SelectedNodes);
            if (selectedItems.Count > 0)
            {
                using (new EditorGUI.DisabledScope(!HasInstallableSelection(selectedItems)))
                {
                    GUIContent installContent = new GUIContent(
                        PMR_Text.PackageManagerInstallWithDependencies,
                        PMR_Text.PackageManagerInstallWithDependencies);
                    if (GUILayout.Button(installContent, EditorStyles.toolbarButton, GUILayout.Width(104f)))
                        InstallWithDependencies(selectedItems);
                }
            }

            if (SelectedNodes.Count <= 1)
            {
                PMR_ModulePackageInfo item = node != null && !node.IsGroup ? node.Value : null;
                using (new EditorGUI.DisabledScope(!CanLocateConfig(item)))
                {
                    GUIContent locateContent = EditorGUIUtility.IconContent("d_Search Icon");
                    locateContent.tooltip = PMR_Text.PackageManagerLocate;
                    if (GUILayout.Button(locateContent, EditorStyles.toolbarButton, GUILayout.Width(26f)))
                        RevealConfig(item);
                }
            }
        }

        private bool HasInstallableSelection(IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                if (item != null && !string.IsNullOrWhiteSpace(GetCloneGitUrl(item)))
                    return true;
            }

            return false;
        }

        protected override void DrawGroupEditor(PMR_SearchTreeNode<PMR_ModulePackageInfo> group)
        {
            DrawHeaderCard(
                group.DisplayName,
                GetGroupSubtitle(group.Key),
                CreateBadge(PMR_Text.PackageManagerModuleCountPrefix + CountItems(group),
                    GetGroupBadgeBackground(group.Key)),
                CreateBadge(PMR_Text.PackageManagerFilterInstalled + " " + CountInstalled(group),
                    GetPositiveBadgeBackground()),
                CreateBadge(PMR_Text.PackageManagerStatusBlocked + " " + CountIssues(group),
                    CountIssues(group) > 0 ? GetWarningBadgeBackground() : GetNeutralBadgeBackground()));

            BeginCard();
            EditorGUILayout.LabelField(GetGroupHelp(group.Key), EditorStyles.wordWrappedLabel);
            EndCard();

            if (!string.IsNullOrWhiteSpace(operationStatus))
                EditorGUILayout.HelpBox(operationStatus, MessageType.Info);
        }

        /// <summary>Filter chips shared by every group view, so filtering is reachable from any selection.</summary>
        private void DrawFilterBar()
        {
            EditorGUILayout.BeginHorizontal();

            DrawFilterButton(PackageFilter.All, PMR_Text.PackageManagerFilterAll);
            DrawFilterButton(PackageFilter.Installed, PMR_Text.PackageManagerFilterInstalled);
            DrawFilterButton(PackageFilter.Available, PMR_Text.PackageManagerFilterAvailable);
            DrawFilterButton(PackageFilter.Issues, PMR_Text.PackageManagerFilterIssues);

            GUILayout.FlexibleSpace();
            GUILayout.Label(packageQueueRunning ? "正在处理模块…" : "选择模块查看详情", HeaderSubTitleStyle());
            EditorGUILayout.EndHorizontal();
        }

        private void DrawFilterButton(PackageFilter filter, string label)
        {
            bool active = packageFilter == filter;
            GUIStyle style = FilterStyle();
            Color previous = GUI.backgroundColor;
            if (active)
                GUI.backgroundColor = GetAccentBadgeBackground();

            if (GUILayout.Button(label, style, GUILayout.Width(92f), GUILayout.Height(25f)) && !active)
            {
                packageFilter = filter;
                ReloadTree();
                Repaint();
            }

            GUI.backgroundColor = previous;
        }

        private int CountInstalled(PMR_SearchTreeNode<PMR_ModulePackageInfo> group)
        {
            int count = 0;
            CollectGroupStats(group, ref count, false);
            return count;
        }

        private int CountIssues(PMR_SearchTreeNode<PMR_ModulePackageInfo> group)
        {
            int count = 0;
            CollectGroupStats(group, ref count, true);
            return count;
        }

        private void CollectGroupStats(
            PMR_SearchTreeNode<PMR_ModulePackageInfo> group,
            ref int count,
            bool issuesOnly)
        {
            if (group == null)
                return;

            if (!group.IsGroup && group.Value != null)
            {
                if (issuesOnly)
                {
                    PMR_ModuleDependencyReport report = GetDependencyReport(group.Value);
                    if (report != null && report.HasBlockingIssue)
                        count++;
                }
                else if (PMR_ModuleDependencyResolver.IsInstalled(group.Value))
                {
                    count++;
                }

                return;
            }

            for (int i = 0; i < group.Children.Count; i++)
                CollectGroupStats(group.Children[i], ref count, issuesOnly);
        }

        protected override void DrawItemEditor(PMR_ModulePackageInfo item)
        {
            if (item == null) return;

            DrawItemHeader(item);
            DrawOverviewSection(item);
            DrawItemFooter(item);
            DrawPackageManagerInfo(item);
            BeginCard();
            DrawDependencySection(item);
            EndCard();

            if (!string.IsNullOrWhiteSpace(operationStatus))
                EditorGUILayout.HelpBox(operationStatus, MessageType.Info);

        }

        private void DrawItemHeader(PMR_ModulePackageInfo item)
        {
            DrawHeaderCard(
                string.IsNullOrWhiteSpace(item.DisplayName) ? item.ModuleId : item.DisplayName,
                item.IsRegistryRegistration
                    ? PMR_Text.PackageManagerRegistrationHelp
                    : PMR_Text.PackageManagerConfigHelp,
                CreateBadge(GetCategoryLabel(item), GetCategoryBackground(item)),
                CreateBadge(item.IsRegistryRegistration
                        ? PMR_Text.PackageManagerRegistration
                        : (item.HasCode ? PMR_Text.PackageManagerCode : PMR_Text.PackageManagerNoCode),
                    item.IsRegistryRegistration || item.HasCode
                        ? GetAccentBadgeBackground()
                        : GetWarningBadgeBackground()),
                CreateBadge(
                    PMR_Text.PackageManagerModuleVersion + " " +
                    (string.IsNullOrWhiteSpace(item.Version) ? "-" : item.Version),
                    GetAccentBadgeBackground()),
                CreateBadge(
                    PMR_Text.PackageManagerFrameworkVersion + " " +
                    (string.IsNullOrWhiteSpace(item.FrameworkVersion) ? "-" : item.FrameworkVersion),
                    GetAccentBadgeBackground()));
        }

        /// <summary>Install state and identity at a glance, replacing the old explanatory HelpBox.</summary>
        private void DrawOverviewSection(PMR_ModulePackageInfo item)
        {
            BeginCard();
            DrawSection(PMR_Text.PackageManagerSectionOverview);

            bool installed = PMR_ModuleDependencyResolver.IsInstalled(item);
            string gitUrl = GetCloneGitUrl(item);
            PMR_ModuleUnityCompatibilityState unityState = PMR_ModuleUnityCompatibility.Evaluate(item.MinUnityVersion);
            EditorGUILayout.LabelField(PMR_Text.PackageManagerMinUnityVersion,
                string.IsNullOrWhiteSpace(item.MinUnityVersion) ? PMR_Text.PackageManagerUnityUndeclared : item.MinUnityVersion);
            EditorGUILayout.HelpBox(PMR_ModuleUnityCompatibility.Describe(item.MinUnityVersion),
                !PMR_ModuleUnityCompatibility.CanInstall(item.MinUnityVersion) ? MessageType.Error :
                unityState == PMR_ModuleUnityCompatibilityState.Undeclared ? MessageType.Warning : MessageType.Info);
            PMR_ModuleDependencyReport unityReport = GetDependencyReport(item);
            if (unityReport != null)
                foreach (PMR_ModulePackageInfo dependency in unityReport.FullClosure)
                    if (!PMR_ModuleUnityCompatibility.CanInstall(dependency.MinUnityVersion))
                        EditorGUILayout.HelpBox(dependency.DisplayName + ": " +
                            PMR_ModuleUnityCompatibility.Describe(dependency.MinUnityVersion), MessageType.Error);

            BeginMetricGrid();
            DrawMetric(installed ? PMR_Text.PackageManagerFilterInstalled : PMR_Text.PackageManagerStatusUnavailable,
                installed ? GetPositiveBadgeBackground() : GetNeutralBadgeBackground());
            DrawMetric(GetCategoryLabel(item), GetCategoryBackground(item));
            DrawMetric(string.IsNullOrWhiteSpace(gitUrl)
                    ? "无 Git 源"
                    : PMR_Text.PackageManagerGit,
                string.IsNullOrWhiteSpace(gitUrl) ? GetWarningBadgeBackground() : GetMyBadgeBackground());
            EndMetricGrid();

            if (item.IsRegistryRegistration)
                EditorGUILayout.HelpBox(PMR_Text.PackageManagerRegistrationEditHelp, MessageType.None);

            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(item.ConfigPath)))
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button(PMR_Text.PackageManagerLocate, EditorStyles.miniButton, GUILayout.Width(96f)))
                    RevealConfig(item);
                if (!string.IsNullOrWhiteSpace(gitUrl) &&
                    GUILayout.Button(PMR_Text.PackageManagerCopyGitPath, EditorStyles.miniButton, GUILayout.Width(120f)))
                    EditorGUIUtility.systemCopyBuffer = gitUrl;
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
            }

            string localDirectory = GetLocalDirectory(item);
            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(localDirectory)))
            {
                if (GUILayout.Button(new GUIContent(RevealInExplorerLabel, localDirectory),
                        ActionStyle(), GUILayout.Height(28f), GUILayout.ExpandWidth(false)))
                    RevealLocalDirectory(item);
            }

            if (!string.IsNullOrWhiteSpace(item.ConfigPath))
                EditorGUILayout.LabelField(new GUIContent(
                    PMR_Text.ModuleConfigModifierConfigPath + "\uFF1A" + item.ConfigPath, item.ConfigPath),
                    HeaderSubTitleStyle());
            EndCard();
        }

        private void DrawItemFooter(PMR_ModulePackageInfo item)
        {
            BeginCard();
            DrawSection(PMR_Text.PackageManagerSectionActions);
            EditorGUILayout.BeginHorizontal();

            bool installed = PMR_ModuleDependencyResolver.IsInstalled(item);
            string gitUrl = GetCloneGitUrl(item);

            using (new EditorGUI.DisabledScope(installed || string.IsNullOrWhiteSpace(gitUrl) ||
                !PMR_ModuleUnityCompatibility.CanInstall(item.MinUnityVersion)))
            {
                if (GUILayout.Button(PMR_Text.PackageManagerQuickClone, ActionStyle(), GUILayout.Height(30f)))
                    InstallWithDependencies(new[] { item });
            }

            using (new EditorGUI.DisabledScope(!installed || string.IsNullOrWhiteSpace(gitUrl)))
            {
                if (GUILayout.Button(PMR_Text.PackageManagerPullGit, ActionStyle(), GUILayout.Height(30f)))
                    PullGit(item);
            }

            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(gitUrl)))
            {
                if (GUILayout.Button(PMR_Text.PackageManagerCheckUpdates, ActionStyle(), GUILayout.Height(30f)))
                    CheckForUpdates(new[] { item });
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            EndCard();
        }

        /// <summary>Dependency zone: declared edges, their state, and the missing install closure.</summary>
        private void DrawDependencySection(PMR_ModulePackageInfo item)
        {
            DrawSection(PMR_Text.PackageManagerSectionDependencies);

            List<PMR_ModuleJsonDependency> declared =
                PMR_ModuleDependencyResolver.GetDeclaredDependencies(item);
            if (declared.Count == 0)
            {
                EditorGUILayout.HelpBox(PMR_Text.PackageManagerDependencyNone, MessageType.None);
                return;
            }

            PMR_ModuleDependencyReport report = GetDependencyReport(item);

            // Summary strip: declared count, satisfied count, and whether anything blocks.
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(
                PMR_Text.PackageManagerDependencyCountPrefix + declared.Count,
                EditorStyles.miniBoldLabel, GUILayout.Width(84f));

            if (report != null)
            {
                DrawInlineBadge(
                    report.SatisfiedCount + "/" + report.Links.Count + " \u5DF2\u6EE1\u8DB3",
                    report.HasBlockingIssue ? GetWarningBadgeBackground() : GetPositiveBadgeBackground());

                if (report.MissingClosure.Count > 0)
                {
                    DrawInlineBadge(
                        PMR_Text.PackageManagerDependencyClosurePrefix + report.MissingClosure.Count,
                        GetWarningBadgeBackground());
                }
            }

            GUILayout.FlexibleSpace();

            using (new EditorGUI.DisabledScope(report == null || report.MissingClosure.Count == 0))
            {
                if (GUILayout.Button(PMR_Text.PackageManagerInstallDependenciesOnly,
                        EditorStyles.miniButton, GUILayout.Width(136f)))
                    InstallWithDependencies(new[] { item }, dependenciesOnly: true);
            }

            EditorGUILayout.EndHorizontal();

            DrawDependencyMessages(report);
            DrawDependencyRows(report);
        }

        /// <summary>
        /// One row per declared dependency edge: kind, target, required version and resolved state.
        /// </summary>
        private void DrawDependencyRows(PMR_ModuleDependencyReport report)
        {
            if (report == null || report.Links.Count == 0)
                return;

            EditorGUILayout.Space(4f);

            for (int i = 0; i < report.Links.Count; i++)
            {
                PMR_ModuleDependencyLink link = report.Links[i];

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();

                DrawInlineBadge(
                    link.Optional
                        ? PMR_Text.PackageManagerDependencyOptional
                        : PMR_Text.PackageManagerDependencyRequired,
                    link.Optional ? GetNeutralBadgeBackground() : GetAccentBadgeBackground());

                GUILayout.Label(link.DependencyLabel, EditorStyles.boldLabel, GUILayout.MinWidth(80f));

                if (!string.IsNullOrWhiteSpace(link.RequiredVersion))
                {
                    GUILayout.Label(
                        PMR_Text.PackageManagerDependencyMinVersionPrefix + link.RequiredVersion,
                        EditorStyles.miniLabel, GUILayout.Width(96f));
                }

                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.BeginHorizontal();
                GUILayout.Space(4f);
                DrawInlineBadge(GetDependencyStateLabel(link.State), GetDependencyStateBackground(link.State));

                if (!string.IsNullOrWhiteSpace(link.Detail))
                    GUILayout.Label(link.Detail, EditorStyles.miniLabel);

                GUILayout.FlexibleSpace();

                // Jump straight to the dependency row when it is present in the tree.
                if (link.Dependency != null && GUILayout.Button("定位", EditorStyles.miniButton, GUILayout.Width(52f)))
                    SelectItem(link.Dependency);

                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }
        }

        private static string GetDependencyStateLabel(PMR_ModuleDependencyState state)
        {
            switch (state)
            {
                case PMR_ModuleDependencyState.Satisfied:
                    return PMR_Text.PackageManagerDependencyInstalled;
                case PMR_ModuleDependencyState.Missing:
                    return PMR_Text.PackageManagerDependencyMissing;
                case PMR_ModuleDependencyState.OptionalMissing:
                    return PMR_Text.PackageManagerStatusOptionalGap;
                case PMR_ModuleDependencyState.UnityVersionMismatch:
                    return "Unity 版本不兼容";
                case PMR_ModuleDependencyState.VersionMismatch:
                    return PMR_Text.PackageManagerDependencyVersionMismatch;
                default:
                    return PMR_Text.PackageManagerStatusUnavailable;
            }
        }

        private static Color GetDependencyStateBackground(PMR_ModuleDependencyState state)
        {
            switch (state)
            {
                case PMR_ModuleDependencyState.Satisfied:
                    return GetPositiveBadgeBackground();
                case PMR_ModuleDependencyState.Missing:
                case PMR_ModuleDependencyState.UnityVersionMismatch:
                case PMR_ModuleDependencyState.VersionMismatch:
                    return GetWarningBadgeBackground();
                case PMR_ModuleDependencyState.OptionalMissing:
                    return GetMyBadgeBackground();
                default:
                    return GetNeutralBadgeBackground();
            }
        }

        private void DrawDependencyMessages(PMR_ModuleDependencyReport report)
        {
            if (report == null)
                return;

            if (report.HasCycle)
            {
                EditorGUILayout.HelpBox(
                    PMR_Text.PackageManagerDependencyCyclePrefix +
                    string.Join(", ", report.Cycles.ToArray()),
                    MessageType.Warning);
            }

            if (report.Unresolved.Count > 0)
            {
                EditorGUILayout.HelpBox(
                    PMR_Text.PackageManagerDependencyUnresolvedPrefix +
                    string.Join(", ", report.Unresolved.ToArray()),
                    MessageType.Warning);
            }
        }

        private void BeginMetricGrid()
        {
            EditorGUILayout.BeginHorizontal();
        }

        private void EndMetricGrid()
        {
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawMetric(string text, Color background)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            GUIStyle style = MetricLabelStyle();
            Vector2 size = style.CalcSize(new GUIContent(text));
            Rect rect = GUILayoutUtility.GetRect(size.x + 18f, 20f, GUILayout.ExpandWidth(false));
            EditorGUI.DrawRect(rect, background);
            GUI.Label(rect, text, style);
        }

        private void DrawInlineBadge(string text, Color background)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            GUIStyle style = ChipStyle();
            Vector2 size = style.CalcSize(new GUIContent(text));
            Rect rect = GUILayoutUtility.GetRect(size.x + 14f, 16f, GUILayout.ExpandWidth(false));
            EditorGUI.DrawRect(rect, background);
            GUI.Label(rect, text, style);
        }

        protected override void BuildItemContextMenu(GenericMenu menu, PMR_SearchTreeNode<PMR_ModulePackageInfo> node)
        {
            PMR_ModulePackageInfo item = node?.Value;
            if (item == null) return;

            IReadOnlyList<PMR_SearchTreeNode<PMR_ModulePackageInfo>> selectedNodes = SelectedNodes;
            List<PMR_ModulePackageInfo> selectedItems = GetSelectedPackageItems(selectedNodes);
            bool hasMultiple = selectedNodes.Count > 1;

            if (hasMultiple)
            {
                List<PMR_ModulePackageInfo> cloneItems = GetQuickCloneItems(selectedItems);
                if (cloneItems.Count > 0)
                    menu.AddItem(new GUIContent(PMR_Text.PackageManagerQuickClone), false,
                        () => QueueQuickClone(cloneItems));
                else
                    menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerQuickClone));

                List<PMR_ModulePackageInfo> pullItems = GetPullItems(selectedItems);
                if (pullItems.Count > 0)
                    menu.AddItem(new GUIContent(PMR_Text.PackageManagerPullGit), false,
                        () => QueuePullGit(pullItems));
                else
                    menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerPullGit));

                List<PMR_ModulePackageInfo> updateItems = GetUpdateItems(selectedItems);
                if (updateItems.Count > 0)
                    menu.AddItem(new GUIContent(PMR_Text.PackageManagerCheckUpdates), false,
                        () => CheckForUpdates(updateItems));
                else
                    menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerCheckUpdates));

                List<PMR_ModulePackageInfo> deleteItems = GetDeletableItems(selectedItems);
                if (deleteItems.Count > 0)
                    menu.AddItem(new GUIContent(PMR_Text.PackageManagerDeleteLocal), false,
                        () => QueueDelete(deleteItems));
                else
                    menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerDeleteLocal));
                return;
            }

            menu.AddItem(new GUIContent(PMR_Text.PackageManagerCopyModuleId), false,
                () => EditorGUIUtility.systemCopyBuffer = item.ModuleId);
            if (!string.IsNullOrWhiteSpace(GetLocalDirectory(item)))
                menu.AddItem(new GUIContent(RevealInExplorerLabel), false, () => RevealLocalDirectory(item));
            else
                menu.AddDisabledItem(new GUIContent(RevealInExplorerLabel));
            menu.AddItem(new GUIContent(PMR_Text.PackageManagerCopyConfigPath), false,
                () => EditorGUIUtility.systemCopyBuffer = item.ConfigPath);

            string gitUrl = GetCloneGitUrl(item);
            if (!string.IsNullOrWhiteSpace(gitUrl))
                menu.AddItem(new GUIContent(PMR_Text.PackageManagerCopyGitPath), false,
                    () => EditorGUIUtility.systemCopyBuffer = gitUrl);
            else
                menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerCopyGitPath));

            if (CanQuickClone(item))
                menu.AddItem(new GUIContent(PMR_Text.PackageManagerQuickClone), false, () => QuickClone(item));
            else
                menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerQuickClone));

            if (CanPullGit(item))
                menu.AddItem(new GUIContent(PMR_Text.PackageManagerPullGit), false, () => PullGit(item));
            else
                menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerPullGit));

            if (GetUpdateItems(new[] { item }).Count > 0)
                menu.AddItem(new GUIContent(PMR_Text.PackageManagerCheckUpdates), false,
                    () => CheckForUpdates(new[] { item }));
            else
                menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerCheckUpdates));
        }

        protected override void OnItemDoubleClicked(PMR_ModulePackageInfo item)
        {
            RevealConfig(item);
        }

        private void DrawPackageManagerInfo(PMR_ModulePackageInfo item)
        {
            PMR_ModuleJsonPackageManager info = item?.Document?.packageManager;
            if (info == null)
                return;

            List<string> registryParagraphs = item.IsRegistryRegistration
                ? item.RegistryDescriptionParagraphs
                : null;
            bool hasRegistryParagraphs = registryParagraphs != null && registryParagraphs.Count > 0;
            bool hasText = !string.IsNullOrWhiteSpace(info.summary) ||
                           hasRegistryParagraphs ||
                           !string.IsNullOrWhiteSpace(info.description);
            if (!hasText)
                return;

            BeginCard();
            DrawSection(PMR_Text.PackageManagerPackageInfo);

            if (!string.IsNullOrWhiteSpace(info.summary))
                EditorGUILayout.LabelField(info.summary, EditorStyles.boldLabel);

            if (hasRegistryParagraphs)
                DrawDescriptionParagraphs(registryParagraphs);
            else if (!string.IsNullOrWhiteSpace(info.description))
                EditorGUILayout.LabelField(info.description, EditorStyles.wordWrappedLabel);
            EndCard();
        }

        private static void DrawDescriptionParagraphs(IReadOnlyList<string> paragraphs)
        {
            for (int i = 0; i < paragraphs.Count; i++)
            {
                string paragraph = paragraphs[i];
                if (string.IsNullOrWhiteSpace(paragraph)) continue;
                if (i > 0) EditorGUILayout.Space(4f);
                EditorGUILayout.LabelField(paragraph, EditorStyles.wordWrappedLabel);
            }
        }

        private static string GetPackageLabel(PMR_ModulePackageInfo item)
        {
            if (item == null) return string.Empty;
            return string.IsNullOrWhiteSpace(item.DisplayName) ? item.ModuleId : item.DisplayName;
        }

        private void AddPackageToGroup(PMR_SearchTreeNode<PMR_ModulePackageInfo> group,
            PMR_ModulePackageInfo package)
        {
            if (group == null || package == null) return;

            PMR_ModulePackageSource source = package.Source;
            string key = "package:" + (source != null ? source.Id : string.Empty) + ":" + package.ConfigPath;
            PMR_SearchTreeNode<PMR_ModulePackageInfo> node = PMR_SearchTreeNode<PMR_ModulePackageInfo>.Item(
                key,
                GetPackageLabel(package),
                package);
            node.SearchText = string.Join(" ",
                package.ModuleId,
                package.RegistryId,
                package.PackageSummary,
                package.PackageDescription,
                package.Version,
                package.FrameworkVersion,
                package.MinUnityVersion,
                GetCloneGitUrl(package),
                package.ConfigPath,
                GetDependencySearchText(package));
            node.RowBackground = GetListRowBackground(package);

            // Surface dependency health directly in the list so problems are visible without
            // opening every package.
            PMR_ModuleDependencyReport report = GetDependencyReport(package);
            if (!PMR_ModuleUnityCompatibility.CanInstall(package.MinUnityVersion))
            {
                node.StatusText = "Unity 版本不兼容";
                node.StatusBackground = GetWarningBadgeBackground();
            }
            else if (report != null && (report.HasDeclaredDependencies || report.HasUnityCompatibilityIssue))
            {
                node.StatusText = GetDependencyStatusLabel(report);
                node.StatusBackground = GetDependencyStatusBackground(report);
            }

            group.Add(node);
        }

        private static string GetDependencySearchText(PMR_ModulePackageInfo package)
        {
            List<PMR_ModuleJsonDependency> dependencies =
                PMR_ModuleDependencyResolver.GetDeclaredDependencies(package);
            if (dependencies.Count == 0)
                return string.Empty;

            var parts = new List<string>(dependencies.Count);
            for (int i = 0; i < dependencies.Count; i++)
                parts.Add(dependencies[i].id);

            return string.Join(" ", parts.ToArray());
        }

        /// <summary>Compact list-row label describing the dependency state.</summary>
        private static string GetDependencyStatusLabel(PMR_ModuleDependencyReport report)
        {
            if (report == null) return string.Empty;
            if (report.HasUnityCompatibilityIssue) return "Unity 版本不兼容";
            if (report.HasCycle) return PMR_Text.PackageManagerDependencyCyclePrefix.TrimEnd('\uFF1A');

            if (report.HasBlockingIssue)
            {
                int blocking = 0;
                for (int i = 0; i < report.Links.Count; i++)
                {
                    if (report.Links[i].IsBlocking) blocking++;
                }

                blocking += report.Unresolved.Count;
                return PMR_Text.PackageManagerDependencyMissing + " " + blocking;
            }

            return report.Links.Count + " \u4F9D\u8D56";
        }

        private static Color GetDependencyStatusBackground(PMR_ModuleDependencyReport report)
        {
            if (report == null)
                return GetNeutralBadgeBackground();
            if (report.HasCycle || report.HasBlockingIssue)
                return GetWarningBadgeBackground();
            return GetPositiveBadgeBackground();
        }

        private static Color GetListRowBackground(PMR_ModulePackageInfo package)
        {
            if (package != null && package.LocalAcquisition == PMR_ModulePackageAcquisition.ExternalImport)
            {
                return EditorGUIUtility.isProSkin
                    ? new Color(0.40f, 0.25f, 0.12f, 0.52f)
                    : new Color(0.98f, 0.89f, 0.72f, 1f);
            }

            if (package != null && package.LocalOwnership == PMR_ModulePackageOwnership.User)
            {
                return EditorGUIUtility.isProSkin
                    ? new Color(0.10f, 0.27f, 0.28f, 0.42f)
                    : new Color(0.78f, 0.93f, 0.91f, 1f);
            }

            PMR_ModulePackageSource source = package?.Source;
            if (source != null && !source.BuiltIn && !source.IsOfficial)
            {
                return EditorGUIUtility.isProSkin
                    ? new Color(0.10f, 0.27f, 0.28f, 0.42f)
                    : new Color(0.78f, 0.93f, 0.91f, 1f);
            }

            return EditorGUIUtility.isProSkin
                ? new Color(0.16f, 0.29f, 0.20f, 0.42f)
                : new Color(0.86f, 0.94f, 0.86f, 1f);
        }

        private static string GetCategoryLabel(PMR_ModulePackageInfo package)
        {
            if (package != null && package.LocalOwnership == PMR_ModulePackageOwnership.Official)
                return LocalOfficialCategoryLabel;
            if (package != null && package.LocalOwnership == PMR_ModulePackageOwnership.User)
                return LocalUserCategoryLabel;

            PMR_ModulePackageSource source = package?.Source;
            if (source == null || source.IsOfficial)
                return PMR_Text.PackageManagerCategoryOfficial;
            if (source.BuiltIn)
                return PMR_Text.PackageManagerCategoryLocal;
            return PMR_Text.PackageManagerCategoryMy;
        }

        private static Color GetCategoryBackground(PMR_ModulePackageInfo package)
        {
            if (package != null && package.LocalAcquisition == PMR_ModulePackageAcquisition.ExternalImport)
                return GetWarningBadgeBackground();
            if (package != null && package.LocalOwnership == PMR_ModulePackageOwnership.Official)
                return GetAccentBadgeBackground();
            if (package != null && package.LocalOwnership == PMR_ModulePackageOwnership.User)
                return GetMyBadgeBackground();

            PMR_ModulePackageSource source = package?.Source;
            if (source == null || source.IsOfficial)
                return GetAccentBadgeBackground();
            if (source.BuiltIn)
                return GetPositiveBadgeBackground();
            return GetMyBadgeBackground();
        }

        private static Color GetGroupBadgeBackground(string key)
        {
            if (string.Equals(key, "category:official", StringComparison.Ordinal))
                return GetAccentBadgeBackground();
            if (string.Equals(key, "category:local", StringComparison.Ordinal))
                return GetPositiveBadgeBackground();
            if (string.Equals(key, LocalOfficialGroupKey, StringComparison.Ordinal))
                return GetAccentBadgeBackground();
            return GetMyBadgeBackground();
        }

        private static string GetGroupSubtitle(string key)
        {
            if (string.Equals(key, "category:official", StringComparison.Ordinal))
                return "\u6765\u81EA\u5B98\u65B9\u6E90\u7684\u6A21\u5757";
            if (string.Equals(key, "category:local", StringComparison.Ordinal))
                return "\u9879\u76EE\u5185\u4F4D\u4E8E Modules \u76EE\u5F55\u7684\u6A21\u5757";
            if (string.Equals(key, LocalOfficialGroupKey, StringComparison.Ordinal))
                return "\u5DF2\u5B89\u88C5\u5230\u672C\u5730\u7684\u5B98\u65B9\u5F52\u5C5E\u6A21\u5757";
            if (string.Equals(key, LocalUserGroupKey, StringComparison.Ordinal))
                return "\u5DF2\u5B89\u88C5\u5230\u672C\u5730\u7684\u81EA\u6709\u6A21\u5757";
            return "\u81EA\u5B9A\u4E49\u8DEF\u5F84\u6216 Git \u6E90\u6A21\u5757";
        }

        private static string GetGroupHelp(string key)
        {
            if (string.Equals(key, "category:official", StringComparison.Ordinal))
                return "\u5B98\u65B9\u6A21\u5757\u6765\u81EA PMR \u6838\u5FC3\u6A21\u5757\u6E90\u3002\u6846\u67B6\u66F4\u65B0\u8BF7\u4F7F\u7528\u5DE5\u5177\u680F\u7684\u72EC\u7ACB\u6309\u94AE\u3002";
            if (string.Equals(key, "category:local", StringComparison.Ordinal))
                return "\u672C\u5730\u6A21\u5757\u6765\u81EA\u5F53\u524D\u9879\u76EE Modules \u76EE\u5F55\uFF0C\u5E76\u6309\u5B98\u65B9\u6216\u81EA\u6709\u5F52\u5C5E\u5206\u7C7B\u3002";
            if (string.Equals(key, LocalOfficialGroupKey, StringComparison.Ordinal))
                return "\u6A21\u5757 JSON \u81EA\u58F0\u660E\u6216\u5B98\u65B9\u6CE8\u518C\u8868\u6807\u8BC6\u4E3A\u5B98\u65B9\u5F52\u5C5E\u3002";
            if (string.Equals(key, LocalUserGroupKey, StringComparison.Ordinal))
                return "\u521B\u5EFA\u5668\u751F\u6210\u3001\u81EA\u58F0\u660E\u4E3A\u81EA\u6709\uFF0C\u6216\u672A\u5F52\u5165\u5B98\u65B9\u7684\u6A21\u5757\u3002";
            return "\u6211\u7684\u6A21\u5757\u6307\u901A\u8FC7\u81EA\u5B9A\u4E49\u8DEF\u5F84\u6216 Git \u63A5\u5165\u7684\u6A21\u5757\u3002";
        }

        private static int CountItems(PMR_SearchTreeNode<PMR_ModulePackageInfo> group)
        {
            if (group == null)
                return 0;

            int count = group.IsGroup ? 0 : 1;
            for (int i = 0; i < group.Children.Count; i++)
                count += CountItems(group.Children[i]);
            return count;
        }

        private void SyncCatalog(bool report, bool reloadAfterSync = true)
        {
            PMR_ModuleCatalogDocument catalog = PMR_ModuleCatalogStore.SyncFromCurrentProject();
            if (report)
            {
                operationStatus = PMR_Text.PackageManagerSyncedPrefix + catalog.modules.Count +
                                  PMR_Text.PackageManagerSyncedSuffix;
            }

            if (reloadAfterSync)
                ReloadTree();
        }

        private void SelectAndImportFromDisk()
        {
            string sourcePath = EditorUtility.OpenFolderPanel(
                PMR_Text.PackageManagerImportDiskDialogTitle,
                string.Empty,
                string.Empty);
            if (string.IsNullOrWhiteSpace(sourcePath))
                return;

            RunImport(overwrite => PMR_ModulePackageImporter.ImportFromDisk(sourcePath, overwrite));
        }

        private void ImportFromGit(string gitUrl)
        {
            RunImport(overwrite => PMR_ModulePackageImporter.ImportFromGit(gitUrl, overwrite));
        }

        private void AddBundleMenuItems(GenericMenu menu, string prefix)
        {
            List<PMR_ModuleBundleFile> files = PMR_ModuleBundleStore.LoadAll();
            for (int i = 0; i < files.Count; i++)
            {
                PMR_ModuleBundleFile file = files[i];
                if (file == null || string.IsNullOrWhiteSpace(file.AssetPath))
                    continue;

                string path = file.AssetPath;
                string label = PMR_ModuleBundleStore.GetPackageName(file).Replace('/', '／');
                menu.AddItem(new GUIContent(prefix + label), false,
                    () => EditorApplication.delayCall += () => ImportFromBundle(path));
            }

            if (files.Count > 0)
                menu.AddSeparator(prefix);

            menu.AddItem(new GUIContent(prefix + PMR_Text.PackageManagerImportBundleFromFile), false,
                () => EditorApplication.delayCall += SelectAndImportBundle);
        }

        private void SelectAndImportBundle()
        {
            PMR_ModulePackageConfigPaths.EnsureBundlesFolder();
            string start = PMR_ModulePackagePathUtility.ToAbsolutePath(
                PMR_ModulePackageConfigPaths.BundlesFolderAssetPath);
            string selected = EditorUtility.OpenFilePanel(
                PMR_Text.PackageManagerImportBundleDialogTitle,
                Directory.Exists(start) ? start : PMR_ModulePath.AssetsRootPath,
                "json");
            if (string.IsNullOrWhiteSpace(selected))
                return;

            ImportFromBundle(selected);
        }

        private void ImportFromBundle(string path)
        {
            if (packageQueueRunning) return;
            if (!PMR_ModuleBundleStore.TryLoad(path, out PMR_ModuleBundleDocument document, out string error))
            {
                EditorUtility.DisplayDialog(PMR_Text.PackageManagerImportBundle, error, "确定");
                return;
            }
            List<PMR_ModuleBundleModule> modules = PMR_ModuleBundleStore.GetImportableModules(document);
            if (modules.Count == 0)
            {
                EditorUtility.DisplayDialog(PMR_Text.PackageManagerImportBundle,
                    PMR_Text.PackageManagerImportBundleEmpty, "确定");
                return;
            }
            var urls = new HashSet<string>(StringComparer.Ordinal);
            foreach (PMR_ModuleBundleModule module in modules)
            {
                if (urls.Add(module.gitUrl))
                    packageQueue.Enqueue(PackageQueueOperation.Clone(module.gitUrl, null));
            }
            operationStatus = "正在导入整合包：" + document.packageName;
            StartPackageQueue();
        }

        private void QuickClone(PMR_ModulePackageInfo item)
        {
            InstallWithDependencies(new[] { item });
        }

        /// <summary>
        /// Builds a dependency-aware install plan, confirms it with the user, then enqueues one
        /// operation per package in dependency order so dependencies install before dependents.
        /// </summary>
        private void InstallWithDependencies(
            IReadOnlyList<PMR_ModulePackageInfo> requested,
            bool dependenciesOnly = false)
        {
            List<PMR_ModulePackageInfo> requestList = new List<PMR_ModulePackageInfo>();
            if (requested != null)
            {
                for (int i = 0; i < requested.Count; i++)
                {
                    if (requested[i] != null && !requestList.Contains(requested[i]))
                        requestList.Add(requested[i]);
                }
            }

            if (requestList.Count == 0)
                return;

            if (packageUniverse.Count == 0)
                RefreshDependencyModel();

            PMR_ModuleInstallPlan plan =
                PMR_ModuleInstallPlanner.BuildPlan(requestList, packageUniverse);

            if (plan.HasBlockingUnityIssue)
            {
                operationStatus = string.Join(Environment.NewLine, plan.UnityCompatibilityErrors);
                EditorUtility.DisplayDialog(PMR_Text.PackageManagerMinUnityVersion, operationStatus, "确定");
                Repaint();
                return;
            }

            if (dependenciesOnly)
                RemoveRequestedFromPlan(plan, requestList);

            if (!plan.HasWork)
            {
                operationStatus = BuildNoWorkStatus(plan);
                Repaint();
                return;
            }

            if (!ConfirmInstallPlan(plan))
                return;

            for (int i = 0; i < plan.Steps.Count; i++)
            {
                PMR_ModuleInstallStep step = plan.Steps[i];
                if (!step.CanInstall)
                    continue;

                packageQueue.Enqueue(PackageQueueOperation.Clone(step.GitUrl, step.Package));
            }

            StartPackageQueue();
        }

        /// <summary>Drops the explicitly requested packages, leaving only their dependencies.</summary>
        private static void RemoveRequestedFromPlan(
            PMR_ModuleInstallPlan plan,
            IReadOnlyList<PMR_ModulePackageInfo> requested)
        {
            var requestedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < requested.Count; i++)
            {
                string key = PMR_ModuleDependencyResolver.GetPackageKey(requested[i]);
                if (!string.IsNullOrWhiteSpace(key))
                    requestedKeys.Add(key);
            }

            for (int i = plan.Steps.Count - 1; i >= 0; i--)
            {
                string key = PMR_ModuleDependencyResolver.GetPackageKey(plan.Steps[i].Package);
                if (!string.IsNullOrWhiteSpace(key) && requestedKeys.Contains(key))
                    plan.Steps.RemoveAt(i);
            }
        }

        private static string BuildNoWorkStatus(PMR_ModuleInstallPlan plan)
        {
            if (plan.AlreadyInstalled.Count > 0 && plan.Steps.Count == 0)
                return PMR_Text.PackageManagerDependencyPlanNoWork;

            return PMR_Text.PackageManagerDependencyPlanNoWork;
        }

        /// <summary>
        /// Shows the ordered plan before installing. Dependencies are marked so the user can see
        /// exactly what will be pulled in beyond their selection.
        /// </summary>
        private bool ConfirmInstallPlan(PMR_ModuleInstallPlan plan)
        {
            var message = new StringBuilder();
            message.AppendLine(PMR_Text.PackageManagerDependencyPlanConfirm + "\uFF1A");

            int shown = 0;
            for (int i = 0; i < plan.Steps.Count; i++)
            {
                PMR_ModuleInstallStep step = plan.Steps[i];
                if (!step.CanInstall)
                    continue;

                message.Append("  ").Append(shown + 1).Append(". ").Append(step.Label);
                if (step.IsDependency)
                    message.Append("  [").Append(PMR_Text.PackageManagerDependencyRequired).Append("]");
                message.AppendLine();
                shown++;
            }

            AppendPlanList(message, PMR_Text.PackageManagerMinUnityVersion, plan.UnityCompatibilityWarnings);
            AppendPlanList(message, PMR_Text.PackageManagerDependencyPlanInstalledPrefix,
                plan.AlreadyInstalled);
            AppendPlanList(message, PMR_Text.PackageManagerDependencyPlanUnresolvedPrefix,
                plan.Unresolved);

            if (plan.Cycles.Count > 0)
            {
                message.AppendLine();
                message.AppendLine(PMR_Text.PackageManagerDependencyCyclePrefix +
                                   string.Join(", ", plan.Cycles.ToArray()));
            }

            return EditorUtility.DisplayDialog(
                PMR_Text.PackageManagerDependencyPlanTitle,
                message.ToString(),
                PMR_Text.PackageManagerDependencyPlanInstall,
                PMR_Text.PackageManagerCancel);
        }

        private static void AppendPlanList(StringBuilder message, string title,
            IReadOnlyList<string> values)
        {
            if (message == null || values == null || values.Count == 0)
                return;

            message.AppendLine();
            message.AppendLine(title);
            for (int i = 0; i < values.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(values[i])) continue;
                message.Append("  - ").AppendLine(values[i]);
            }
        }

        private void UpdateFramework()
        {
            string gitUrl = PMR_Framework.GitUrl;
            if (string.IsNullOrWhiteSpace(gitUrl))
            {
                operationStatus = PMR_Text.PackageManagerGitEmptyWarning;
                Repaint();
                return;
            }

            PMR_ModulePackageImportResult result = PMR_ModulePackageImporter.ImportFrameworkFromGit(gitUrl, false);
            if (result.RequiresOverwrite)
            {
                if (!EditorUtility.DisplayDialog(
                        PMR_Text.PackageManagerUpdateFrameworkTitle,
                        PMR_Text.PackageManagerFrameworkOverwriteMessage,
                        PMR_Text.PackageManagerUpdateFrameworkConfirm,
                        PMR_Text.PackageManagerCancel))
                {
                    return;
                }

                result = PMR_ModulePackageImporter.ImportFrameworkFromGit(gitUrl, true);
            }

            if (!result.Succeeded)
            {
                string detail = string.IsNullOrWhiteSpace(result.GitOutput)
                    ? result.Error
                    : result.Error + Environment.NewLine + result.GitOutput;
                operationStatus = PMR_Text.PackageManagerImportFailedPrefix + detail;
                Debug.LogWarning(operationStatus);
                Repaint();
                return;
            }

            operationStatus = PMR_Text.PackageManagerUpdateFrameworkSuccess;
            SessionState.SetBool(PendingImportSyncKey, true);
            AssetDatabase.Refresh();
            ReloadTree();
            Repaint();
        }

        private List<PMR_ModulePackageInfo> GetSelectedPackageItems(
            IReadOnlyList<PMR_SearchTreeNode<PMR_ModulePackageInfo>> nodes)
        {
            var result = new List<PMR_ModulePackageInfo>();
            if (nodes == null) return result;

            for (int i = 0; i < nodes.Count; i++)
            {
                PMR_SearchTreeNode<PMR_ModulePackageInfo> node = nodes[i];
                if (node == null || node.IsGroup || node.Value == null) continue;
                if (!result.Contains(node.Value)) result.Add(node.Value);
            }

            return result;
        }

        private void QueueQuickClone(IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                if (!CanQuickClone(item)) continue;
                packageQueue.Enqueue(PackageQueueOperation.Clone(GetCloneGitUrl(item), item));
            }

            StartPackageQueue();
        }

        private void QueuePullGit(IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                if (CanPullGit(item))
                    packageQueue.Enqueue(PackageQueueOperation.Pull(item));
            }

            StartPackageQueue();
        }

        private void QueueDelete(IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            if (items == null) return;
            List<PMR_ModulePackageInfo> deletable = GetDeletableItems(items);

            if (deletable.Count == 0) return;
            string message = PMR_Text.PackageManagerDeleteLocalConfirmPrefix +
                             string.Join(Environment.NewLine, GetPackageLabels(deletable).ToArray());

            // Warn when other installed modules declare the targets as dependencies.
            string impact = BuildDependentImpactNotice(deletable);
            if (!string.IsNullOrWhiteSpace(impact))
            {
                message += Environment.NewLine + Environment.NewLine + impact;
                if (!EditorUtility.DisplayDialog(
                        PMR_Text.PackageManagerDeleteLocalTitle,
                        message,
                        PMR_Text.PackageManagerDeleteLocal,
                        PMR_Text.PackageManagerCancel))
                {
                    return;
                }
            }
            else if (!EditorUtility.DisplayDialog(
                         PMR_Text.PackageManagerDeleteLocalTitle,
                         message,
                         PMR_Text.PackageManagerDeleteLocal,
                         PMR_Text.PackageManagerCancel))
            {
                return;
            }

            for (int i = 0; i < deletable.Count; i++)
                packageQueue.Enqueue(PackageQueueOperation.Delete(deletable[i]));
            StartPackageQueue();
        }

        /// <summary>
        /// Lists modules that declare any of the deletion targets as a dependency, so the user
        /// understands the breakage before confirming.
        /// </summary>
        private string BuildDependentImpactNotice(IReadOnlyList<PMR_ModulePackageInfo> targets)
        {
            if (targets == null || targets.Count == 0)
                return string.Empty;

            if (packageUniverse.Count == 0)
                RefreshDependencyModel();

            var lines = new List<string>();
            var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < targets.Count; i++)
            {
                PMR_ModulePackageInfo target = targets[i];
                if (target == null) continue;

                string targetKey = PMR_ModuleDependencyResolver.GetPackageKey(target);
                if (string.IsNullOrWhiteSpace(targetKey)) continue;

                List<PMR_ModulePackageInfo> dependents =
                    PMR_ModuleDependencyResolver.FindDependents(targetKey, packageUniverse);
                for (int j = 0; j < dependents.Count; j++)
                {
                    PMR_ModulePackageInfo dependent = dependents[j];
                    if (dependent == null || ContainsPackage(targets, dependent))
                        continue;

                    string dependentKey = PMR_ModuleDependencyResolver.GetPackageKey(dependent);
                    if (!reported.Add(targetKey + "->" + dependentKey))
                        continue;

                    lines.Add("  " + GetPackageLabel(target) + " \u2190 " + GetPackageLabel(dependent));
                }
            }

            if (lines.Count == 0)
                return string.Empty;

            var builder = new StringBuilder();
            builder.AppendLine(PMR_Text.PackageManagerDeleteBlockedPrefix);
            for (int i = 0; i < lines.Count; i++)
                builder.AppendLine(lines[i]);
            return builder.ToString().TrimEnd();
        }

        private static bool ContainsPackage(
            IReadOnlyList<PMR_ModulePackageInfo> packages,
            PMR_ModulePackageInfo candidate)
        {
            if (packages == null || candidate == null)
                return false;

            for (int i = 0; i < packages.Count; i++)
            {
                if (ReferenceEquals(packages[i], candidate))
                    return true;
            }

            return false;
        }

        private static List<PMR_ModulePackageInfo> GetQuickCloneItems(
            IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            var result = new List<PMR_ModulePackageInfo>();
            if (items == null) return result;
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                if (CanQuickClone(item))
                    result.Add(item);
            }
            return result;
        }

        private static List<PMR_ModulePackageInfo> GetPullItems(
            IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            var result = new List<PMR_ModulePackageInfo>();
            if (items == null) return result;
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                if (CanPullGit(item))
                    result.Add(item);
            }
            return result;
        }

        private static List<PMR_ModulePackageInfo> GetUpdateItems(
            IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            var result = new List<PMR_ModulePackageInfo>();
            if (items == null) return result;
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                if (item != null && !item.IsRegistryRegistration &&
                    !string.IsNullOrWhiteSpace(GetCloneGitUrl(item)))
                    result.Add(item);
            }
            return result;
        }

#if false

            operationStatus = PMR_Text.PackageManagerCheckUpdates + "：" + checkedCount +
                              "，" + PMR_Text.PackageManagerUpdate + "：" + updateCount;
#endif
        private void CheckForUpdates(IReadOnlyList<PMR_ModulePackageInfo> selectedItems)
        {
            List<PMR_ModulePackageInfo> items = GetUpdateItems(selectedItems);
            if (items.Count == 0)
                items = GetUpdateItems(PMR_ModulePackageReader.ReadLocalPackages());
            if (items.Count == 0)
            {
                operationStatus = PMR_Text.PackageManagerGitEmptyWarning;
                Repaint();
                return;
            }

            int checkedCount = 0;
            int updateCount = 0;
            var details = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                PMR_ModulePackageUpdateResult result = PMR_ModulePackageUpdater.Check(item);
                if (!result.Succeeded)
                {
                    AppendUpdateDetail(details, GetPackageLabel(item) + ": " +
                        PMR_Text.PackageManagerUpdateCheckFailed + " - " + result.Error);
                    continue;
                }

                checkedCount++;
                string label = GetPackageLabel(item);
                string currentVersion = string.IsNullOrWhiteSpace(result.LocalVersion)
                    ? "?"
                    : result.LocalVersion;
                string remoteVersion = string.IsNullOrWhiteSpace(result.RemoteVersion)
                    ? "?"
                    : result.RemoteVersion;
                if (!result.UpdateAvailable)
                {
                    AppendUpdateDetail(details, label + ": " + PMR_Text.PackageManagerUpdateUpToDate +
                        " (" + PMR_Text.PackageManagerUpdateCurrentPrefix + currentVersion +
                        ", " + PMR_Text.PackageManagerUpdateRemotePrefix + remoteVersion + ")");
                    continue;
                }

                updateCount++;
                AppendUpdateDetail(details, label + ": " + PMR_Text.PackageManagerUpdateAvailablePrefix +
                    " (" + PMR_Text.PackageManagerUpdateCurrentPrefix + currentVersion +
                    ", " + PMR_Text.PackageManagerUpdateRemotePrefix + remoteVersion + ")");
                string compatibility = PMR_ModuleUnityCompatibility.Describe(result.RemotePackage?.MinUnityVersion);
                if (!PMR_ModuleUnityCompatibility.CanInstall(result.RemotePackage?.MinUnityVersion))
                {
                    AppendUpdateDetail(details, label + ": " + compatibility);
                    continue;
                }
                string message = PMR_Text.PackageManagerUpdateAvailablePrefix + label +
                                 "\n" + currentVersion + " -> " + remoteVersion + "\n" + compatibility;
                if (EditorUtility.DisplayDialog(PMR_Text.PackageManagerUpdateTitle, message,
                        PMR_Text.PackageManagerUpdate, PMR_Text.PackageManagerSkipUpdate))
                {
                    if (ApplyUpdate(item, result))
                        AppendUpdateDetail(details, label + ": " + PMR_Text.PackageManagerUpdateSuccessPrefix +
                            remoteVersion);
                    else
                        AppendUpdateDetail(details, label + ": " + PMR_Text.PackageManagerUpdateCheckFailed);
                }
                else
                {
                    AppendUpdateDetail(details, label + ": " + PMR_Text.PackageManagerUpdateSkipped +
                        " (" + currentVersion + " -> " + remoteVersion + ")");
                }
            }

            operationStatus = PMR_Text.PackageManagerCheckUpdates + " (checked " + checkedCount +
                              ", updates " + updateCount + ")";
            if (details.Length > 0)
                operationStatus += "\n" + details;
            Repaint();
        }

        private static void AppendUpdateDetail(StringBuilder details, string value)
        {
            if (details == null || string.IsNullOrWhiteSpace(value))
                return;
            if (details.Length > 0)
                details.AppendLine();
            details.Append(value);
        }

        private bool ApplyUpdate(PMR_ModulePackageInfo item, PMR_ModulePackageUpdateResult update)
        {
            PMR_ModulePackageImportResult result = PMR_ModulePackageImporter.ImportFromGit(update.GitUrl, false);
            if (result.RequiresOverwrite)
            {
                string conflicts = string.Join(Environment.NewLine, result.ConflictingWorkspacePaths.ToArray());
                if (EditorUtility.DisplayDialog(
                        PMR_Text.PackageManagerImportOverwriteTitle,
                        PMR_Text.PackageManagerImportOverwriteMessage + Environment.NewLine + conflicts,
                        PMR_Text.PackageManagerImportOverwrite,
                        PMR_Text.PackageManagerCancel))
                    result = PMR_ModulePackageImporter.ImportFromGit(update.GitUrl, true);
            }

            if (!result.Succeeded)
            {
                operationStatus = PMR_Text.PackageManagerUpdateFailedPrefix +
                                  (string.IsNullOrWhiteSpace(result.Error) ? result.GitOutput : result.Error);
                Debug.LogWarning(operationStatus);
                return false;
            }

            PMR_ModuleCatalogStore.SyncFromCurrentProject();
            operationStatus = PMR_Text.PackageManagerUpdateSuccessPrefix + GetPackageLabel(item);
            SessionState.SetBool(PendingImportSyncKey, true);
            AssetDatabase.Refresh();
            ReloadTree();
            return true;
        }

        private List<PMR_ModulePackageInfo> GetDeletableItems(
            IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            var result = new List<PMR_ModulePackageInfo>();
            if (items == null) return result;
            for (int i = 0; i < items.Count; i++)
            {
                if (CanDeleteItem(items[i])) result.Add(items[i]);
            }
            return result;
        }

        private static List<string> GetPackageLabels(IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            var labels = new List<string>();
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                labels.Add(string.IsNullOrWhiteSpace(item.DisplayName) ? item.ModuleId : item.DisplayName);
            }

            return labels;
        }

        private void StartPackageQueue()
        {
            if (packageQueueRunning || packageQueue.Count == 0)
                return;

            packageQueueRunning = true;
            packageQueueRefreshPending = false;
            EditorApplication.delayCall += ProcessNextPackageQueueOperation;
        }

        private void ProcessNextPackageQueueOperation()
        {
            if (this == null) return;
            if (packageQueue.Count == 0)
            {
                FinishPackageQueue();
                return;
            }

            PackageQueueOperation operation = packageQueue.Dequeue();
            switch (operation.Kind)
            {
                case PackageQueueOperationKind.Delete:
                    ProcessQueuedDelete(operation.Item);
                    EditorApplication.delayCall += ProcessNextPackageQueueOperation;
                    break;
                case PackageQueueOperationKind.Clone:
                    ProcessQueuedClone(operation);
                    break;
                case PackageQueueOperationKind.Pull:
                    ProcessQueuedPull(operation.Item);
                    EditorApplication.delayCall += ProcessNextPackageQueueOperation;
                    break;
            }
        }

        private void ProcessQueuedDelete(PMR_ModulePackageInfo item)
        {
            if (item == null || !CanDeleteItem(item)) return;
            string deletePath = item.WorkspacePath;
            bool deleted = !string.IsNullOrWhiteSpace(deletePath) && AssetDatabase.DeleteAsset(deletePath);
            if (!deleted && !string.IsNullOrWhiteSpace(item.ConfigPath))
                deleted = AssetDatabase.DeleteAsset(item.ConfigPath);

            if (!deleted)
            {
                operationStatus = PMR_Text.PackageManagerDeleteLocalFailedPrefix +
                                  (item.DisplayName ?? item.ModuleId);
                Debug.LogWarning(operationStatus);
                return;
            }

            PMR_ModulePackageImportOriginStore.Remove(deletePath);
            packageQueueRefreshPending = true;
            operationStatus = PMR_Text.PackageManagerDeleteLocalSuccessPrefix +
                              (item.DisplayName ?? item.ModuleId);
        }

        private void ProcessQueuedClone(PackageQueueOperation operation)
        {
            PMR_ModulePackageImportResult result = operation.ForceOverwrite
                ? PMR_ModulePackageImporter.RecloneFromGit(operation.GitUrl)
                : PMR_ModulePackageImporter.ImportFromGit(operation.GitUrl, false);
            if (result.RequiresOverwrite)
            {
                string conflicts = string.Join(Environment.NewLine, result.ConflictingWorkspacePaths.ToArray());
                bool overwrite = EditorUtility.DisplayDialog(
                    PMR_Text.PackageManagerImportOverwriteTitle,
                    PMR_Text.PackageManagerImportOverwriteMessage + Environment.NewLine + conflicts,
                    PMR_Text.PackageManagerImportOverwrite,
                    PMR_Text.PackageManagerCancel);
                if (overwrite)
                    result = PMR_ModulePackageImporter.ImportFromGit(operation.GitUrl, true);
            }

            if (!result.Succeeded)
            {
                string detail = string.IsNullOrWhiteSpace(result.GitOutput)
                    ? result.Error
                    : result.Error + Environment.NewLine + result.GitOutput;
                operationStatus = PMR_Text.PackageManagerImportFailedPrefix + detail;
                Debug.LogWarning(operationStatus);
                EditorUtility.DisplayDialog(PMR_Text.PackageManagerImport,
                    operation.GitUrl + Environment.NewLine + detail, "确定");
            }
            else
            {
                packageQueueRefreshPending = true;
                operationStatus = (operation.ForceOverwrite ? "已覆盖更新" : PMR_Text.PackageManagerQuickClone) +
                                  ": " + operation.GitUrl;
            }

            EditorApplication.delayCall += ProcessNextPackageQueueOperation;
        }

        private void ProcessQueuedPull(PMR_ModulePackageInfo item)
        {
            if (item == null) return;
            string gitUrl = GetCloneGitUrl(item);
            if (string.IsNullOrWhiteSpace(gitUrl))
            {
                operationStatus = PMR_Text.PackageManagerGitEmptyWarning;
                return;
            }

            var source = new PMR_ModulePackageSourceStore.GitSource
            {
                gitUrl = gitUrl,
                cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(gitUrl)
            };

            if (!PMR_ModulePackageGit.PullOrClone(source, out string output))
            {
                operationStatus = PMR_Text.PackageManagerPullGitFailedPrefix + Environment.NewLine + output;
                Debug.LogWarning(operationStatus);
                return;
            }

            packageQueueRefreshPending = true;
            operationStatus = PMR_Text.PackageManagerPullGitSuccessPrefix + gitUrl;
        }

        private void FinishPackageQueue()
        {
            packageQueueRunning = false;
            if (packageQueueRefreshPending)
            {
                packageQueueRefreshPending = false;
                AssetDatabase.SaveAssets();
                PMR_ModuleCatalogStore.SyncFromCurrentProject();
                SessionState.SetBool(PendingImportSyncKey, true);
                AssetDatabase.Refresh();
            }

            ReloadTree();
            Repaint();
        }

        private enum PackageQueueOperationKind
        {
            Delete,
            Clone,
            Pull
        }

        private sealed class PackageQueueOperation
        {
            public PackageQueueOperationKind Kind;
            public PMR_ModulePackageInfo Item;
            public string GitUrl;
            public bool ForceOverwrite;

            public static PackageQueueOperation Delete(PMR_ModulePackageInfo item)
            {
                return new PackageQueueOperation { Kind = PackageQueueOperationKind.Delete, Item = item };
            }

            public static PackageQueueOperation Clone(string gitUrl, PMR_ModulePackageInfo item)
            {
                return new PackageQueueOperation
                {
                    Kind = PackageQueueOperationKind.Clone,
                    Item = item,
                    GitUrl = gitUrl
                };
            }

            public static PackageQueueOperation Pull(PMR_ModulePackageInfo item)
            {
                return new PackageQueueOperation { Kind = PackageQueueOperationKind.Pull, Item = item };
            }
        }

        private static bool CanQuickClone(PMR_ModulePackageInfo item)
        {
            return item != null && !string.IsNullOrWhiteSpace(GetCloneGitUrl(item));
        }

        private static bool CanPullGit(PMR_ModulePackageInfo item)
        {
            return item != null && !string.IsNullOrWhiteSpace(GetCloneGitUrl(item));
        }

        private static string GetCloneGitUrl(PMR_ModulePackageInfo item)
        {
            return item == null ? string.Empty : item.GitPath ?? string.Empty;
        }

        private void RunImport(Func<bool, PMR_ModulePackageImportResult> import)
        {
            if (import == null)
                return;

            PMR_ModulePackageImportResult result = import(false);
            if (result.RequiresOverwrite)
            {
                string conflicts = string.Join(Environment.NewLine, result.ConflictingWorkspacePaths.ToArray());
                bool overwrite = EditorUtility.DisplayDialog(
                    PMR_Text.PackageManagerImportOverwriteTitle,
                    PMR_Text.PackageManagerImportOverwriteMessage + Environment.NewLine + conflicts,
                    PMR_Text.PackageManagerImportOverwrite,
                    PMR_Text.PackageManagerCancel);
                if (!overwrite)
                    return;

                result = import(true);
            }

            if (!result.Succeeded)
            {
                string detail = string.IsNullOrWhiteSpace(result.GitOutput)
                    ? result.Error
                    : result.Error + Environment.NewLine + result.GitOutput;
                operationStatus = PMR_Text.PackageManagerImportFailedPrefix + detail;
                Debug.LogWarning(operationStatus);
                Repaint();
                return;
            }

            PMR_ModuleCatalogDocument catalog = PMR_ModuleCatalogStore.SyncFromCurrentProject();
            operationStatus = PMR_Text.PackageManagerImportSuccessPrefix +
                              result.ImportedWorkspacePaths.Count +
                              PMR_Text.PackageManagerImportSuccessSuffix +
                              PMR_Text.PackageManagerSyncedPrefix + catalog.modules.Count +
                              PMR_Text.PackageManagerSyncedSuffix;
            ReloadTree();
            Repaint();

            // Imported Editor scripts may trigger a domain reload inside Refresh. Mark the
            // catalog dirty first so OnEnable can repeat the sync after that reload.
            SessionState.SetBool(PendingImportSyncKey, true);
            AssetDatabase.Refresh();
        }

        private void PullGit(PMR_ModulePackageInfo item)
        {
            if (item == null)
                return;

            string gitUrl = GetCloneGitUrl(item);
            if (string.IsNullOrWhiteSpace(gitUrl))
            {
                Debug.LogWarning(PMR_Text.PackageManagerGitEmptyWarning);
                operationStatus = PMR_Text.PackageManagerGitEmptyWarning;
                Repaint();
                return;
            }

            var source = new PMR_ModulePackageSourceStore.GitSource
            {
                gitUrl = gitUrl,
                cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(gitUrl)
            };

            if (!PMR_ModulePackageGit.PullOrClone(source, out string output))
            {
                string message = PMR_Text.PackageManagerPullGitFailedPrefix + Environment.NewLine + output;
                Debug.LogWarning(message);
                operationStatus = message;
                Repaint();
                return;
            }

            bool updated = false;
            PMR_ModulePackageInfo local = FindLocalPackage(item);
            if (local != null)
            {
                PMR_ModulePackageUpdateResult update = PMR_ModulePackageUpdater.Check(local);
                if (update.Succeeded && update.UpdateAvailable)
                {
                    string message = PMR_Text.PackageManagerUpdateAvailablePrefix + GetPackageLabel(local) +
                                     "\n" + local.Version + " -> " + update.RemoteVersion;
                    if (EditorUtility.DisplayDialog(PMR_Text.PackageManagerUpdateTitle, message,
                            PMR_Text.PackageManagerUpdate, PMR_Text.PackageManagerSkipUpdate))
                    {
                        updated = ApplyUpdate(local, update);
                    }
                }
            }

            AssetDatabase.Refresh();
            if (!updated)
                operationStatus = PMR_Text.PackageManagerPullGitSuccessPrefix + gitUrl;
            ReloadTree();
        }

        private static PMR_ModulePackageInfo FindLocalPackage(PMR_ModulePackageInfo package)
        {
            if (package == null)
                return null;

            List<PMR_ModulePackageInfo> local = PMR_ModulePackageReader.ReadLocalPackages();
            for (int i = 0; i < local.Count; i++)
            {
                PMR_ModulePackageInfo candidate = local[i];
                if (string.Equals(candidate.ModuleId, package.ModuleId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(candidate.RegistryId, package.RegistryId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(candidate.PackageName, package.PackageName, StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }

            return null;
        }

        private void DrawSection(string title)
        {
            EditorGUILayout.Space(6f);

            Rect rect = GUILayoutUtility.GetRect(0f, HeaderLineHeight + 6f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + 6f, 3f, 12f), GetAccentColor());
            GUI.Label(new Rect(rect.x + HeaderPadding, rect.y + 1f, rect.width - HeaderPadding * 2f, rect.height - 2f),
                title, SectionTitleStyle());
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), GetBorderColor());
            EditorGUILayout.Space(6f);
        }

        private void BeginCard()
        {
            if (cardStyle == null)
            {
                cardStyle = new GUIStyle(EditorStyles.helpBox)
                {
                    padding = new RectOffset(14, 14, 12, 12),
                    margin = new RectOffset(0, 0, 6, 6)
                };
            }

            EditorGUILayout.BeginVertical(cardStyle);
        }

        private void EndCard()
        {
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(6f);
        }

        private GUIStyle ActionStyle()
        {
            if (actionStyle == null)
            {
                actionStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 11,
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(10, 10, 4, 4)
                };
            }

            return actionStyle;
        }

        private GUIStyle FilterStyle()
        {
            if (filterStyle == null)
            {
                filterStyle = new GUIStyle(EditorStyles.miniButton)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            return filterStyle;
        }

        private static Color GetWindowSurfaceColor()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.16f, 0.18f, 0.21f)
                : new Color(0.94f, 0.96f, 0.98f);
        }

        private static Color GetAccentColor()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.32f, 0.70f, 0.90f)
                : new Color(0.14f, 0.43f, 0.67f);
        }

        private static Color GetBorderColor()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(1f, 1f, 1f, 0.08f)
                : new Color(0.12f, 0.20f, 0.28f, 0.12f);
        }

        private void DrawHeaderCard(string title, string subtitle, params Badge[] badges)
        {
            EditorGUILayout.Space(10f);
            BeginCard();

            EditorGUILayout.LabelField(title ?? string.Empty, HeaderTitleStyle());
            if (!string.IsNullOrWhiteSpace(subtitle))
                EditorGUILayout.LabelField(subtitle, HeaderSubTitleStyle());

            EditorGUILayout.Space(8f);
            if (badges != null && badges.Length > 0)
                DrawBadgeRow(badges);

            EndCard();
        }

        private void DrawBadgeRow(IReadOnlyList<Badge> badges)
        {
            if (badges == null || badges.Count == 0) return;

            EditorGUILayout.BeginHorizontal();
            for (int i = 0; i < badges.Count; i++)
            {
                if (i > 0 && i % 2 == 0)
                {
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.Space(5f);
                    EditorGUILayout.BeginHorizontal();
                }
                DrawBadge(badges[i]);
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawBadge(Badge badge)
        {
            if (string.IsNullOrWhiteSpace(badge.Text)) return;

            GUIStyle style = ChipStyle();
            Vector2 size = style.CalcSize(new GUIContent(badge.Text));
            Rect rect = GUILayoutUtility.GetRect(size.x + 8f, 22f, GUILayout.ExpandWidth(false));
            EditorGUI.DrawRect(rect, badge.Background);
            GUI.Label(rect, badge.Text, style);
        }

        private string GetLocalDirectory(PMR_ModulePackageInfo item)
        {
            string directory = GetExistingPackageDirectory(item);
            if (!string.IsNullOrWhiteSpace(directory) || item == null)
                return directory;

            string key = PMR_ModuleDependencyResolver.GetPackageKey(item);
            if (string.IsNullOrWhiteSpace(key))
                return string.Empty;

            foreach (PMR_ModulePackageInfo candidate in packageUniverse)
            {
                if (!string.Equals(key, PMR_ModuleDependencyResolver.GetPackageKey(candidate),
                        StringComparison.OrdinalIgnoreCase))
                    continue;

                directory = GetExistingPackageDirectory(candidate);
                if (!string.IsNullOrWhiteSpace(directory))
                    return directory;
            }

            return string.Empty;
        }

        private static string GetExistingPackageDirectory(PMR_ModulePackageInfo item)
        {
            if (!PMR_ModuleDependencyResolver.IsInstalled(item))
                return string.Empty;

            string directory = PMR_ModulePackagePathUtility.ToAbsolutePath(item.WorkspacePath);
            if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
                return directory;

            string configPath = PMR_ModulePackagePathUtility.ToAbsolutePath(item.ConfigPath);
            return !string.IsNullOrWhiteSpace(configPath) && File.Exists(configPath)
                ? Path.GetDirectoryName(configPath)
                : string.Empty;
        }

        private void RevealLocalDirectory(PMR_ModulePackageInfo item)
        {
            string directory = GetLocalDirectory(item);
            if (!string.IsNullOrWhiteSpace(directory))
                EditorUtility.RevealInFinder(directory);
        }

        private static void RevealConfig(PMR_ModulePackageInfo item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.ConfigPath)) return;

            string assetPath = PMR_ModulePath.ToAssetPath(item.ConfigPath);
            if (!string.IsNullOrWhiteSpace(assetPath))
            {
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath);
                if (asset != null)
                {
                    Selection.activeObject = asset;
                    EditorGUIUtility.PingObject(asset);
                    return;
                }
            }

            EditorUtility.RevealInFinder(PMR_ModulePackagePathUtility.ToAbsolutePath(item.ConfigPath));
        }

        private static bool CanLocateConfig(PMR_ModulePackageInfo item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.ConfigPath))
                return false;

            string path = PMR_ModulePackagePathUtility.ToAbsolutePath(item.ConfigPath);
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
        }

        private GUIStyle HeaderTitleStyle()
        {
            if (headerTitleStyle == null)
            {
                headerTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 20,
                    fontStyle = FontStyle.Bold,
                    wordWrap = true
                };
            }

            return headerTitleStyle;
        }

        private GUIStyle HeaderSubTitleStyle()
        {
            if (headerSubTitleStyle == null)
            {
                headerSubTitleStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    wordWrap = true
                };
            }

            return headerSubTitleStyle;
        }

        private GUIStyle SectionTitleStyle()
        {
            if (sectionTitleStyle == null)
            {
                sectionTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = 11
                };
            }

            return sectionTitleStyle;
        }

        private GUIStyle MetricLabelStyle()
        {
            if (metricLabelStyle == null)
            {
                metricLabelStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontStyle = FontStyle.Bold,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(9, 9, 1, 1)
                };
            }

            metricLabelStyle.normal.textColor = GetBadgeTextColor();
            return metricLabelStyle;
        }

        private GUIStyle ChipStyle()
        {
            if (chipStyle == null)
            {
                chipStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(8, 8, 2, 2),
                };
            }

            chipStyle.normal.textColor = GetBadgeTextColor();
            return chipStyle;
        }

        private static Badge CreateBadge(string text, Color background)
        {
            return new Badge(text, background);
        }

        private static Color GetPositiveBadgeBackground()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.18f, 0.38f, 0.26f, 1f)
                : new Color(0.80f, 0.91f, 0.83f, 1f);
        }

        private static Color GetWarningBadgeBackground()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.42f, 0.31f, 0.16f, 1f)
                : new Color(0.96f, 0.90f, 0.76f, 1f);
        }

        private static Color GetNeutralBadgeBackground()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.24f, 0.25f, 0.27f, 1f)
                : new Color(0.86f, 0.88f, 0.90f, 1f);
        }

        private static Color GetMyBadgeBackground()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.13f, 0.36f, 0.38f, 1f)
                : new Color(0.78f, 0.91f, 0.90f, 1f);
        }

        private static Color GetAccentBadgeBackground()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.18f, 0.43f, 0.62f, 1f)
                : new Color(0.77f, 0.88f, 0.96f, 1f);
        }

        private static Color GetBadgeTextColor()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.94f, 0.96f, 0.98f, 1f)
                : new Color(0.16f, 0.17f, 0.18f, 1f);
        }

        private struct Badge
        {
            public Badge(string text, Color background)
            {
                Text = text;
                Background = background;
            }

            public string Text;
            public Color Background;
        }
    }
}
