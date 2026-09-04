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
        private const string PendingImportSyncKey = "PMR.ModulePackageManager.PendingImportSync";
        private const string LocalOfficialGroupKey = "category:local:official";
        private const string LocalUserGroupKey = "category:local:user";
        private const string LocalOfficialLabel = "\u5B98\u65B9";
        private const string LocalUserLabel = "\u81EA\u6709";
        private const string LocalOfficialCategoryLabel = "\u672C\u5730 / \u5B98\u65B9";
        private const string LocalUserCategoryLabel = "\u672C\u5730 / \u81EA\u6709";

        private static readonly Dictionary<string, Texture2D> packageImageCache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        private string operationStatus;
        private GUIStyle headerTitleStyle;
        private GUIStyle headerSubTitleStyle;
        private GUIStyle sectionTitleStyle;
        private GUIStyle chipStyle;
        private readonly Queue<PackageQueueOperation> packageQueue = new Queue<PackageQueueOperation>();
        private bool packageQueueRunning;
        private bool packageQueueRefreshPending;

        [MenuItem(PMR_Text.MenuPackageManager)]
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
            localGroup.Add(localOfficialGroup);
            localGroup.Add(localUserGroup);
            var myGroup = PMR_SearchTreeNode<PMR_ModulePackageInfo>.Group(
                "category:my",
                PMR_Text.PackageManagerCategoryMy);

            List<PMR_ModulePackageInfo> officialRegistrations =
                PMR_ModulePackageRegistry.LoadOfficialRegistrations();
            for (int i = 0; i < officialRegistrations.Count; i++)
                AddPackageToGroup(officialGroup, officialRegistrations[i]);

            List<PMR_ModulePackageInfo> packages = PMR_ModulePackageReader.ReadAll();
            for (int i = 0; i < packages.Count; i++)
            {
                PMR_ModulePackageInfo package = packages[i];
                if (package == null || package.Source == null) continue;

                PMR_ModulePackageSource source = package.Source;
                if (!source.BuiltIn)
                    AddPackageToGroup(myGroup, package);
            }

            List<PMR_ModulePackageInfo> localPackages = PMR_ModulePackageReader.ReadLocalPackages();
            for (int i = 0; i < localPackages.Count; i++)
            {
                PMR_ModulePackageInfo package = localPackages[i];
                PMR_SearchTreeNode<PMR_ModulePackageInfo> target =
                    package.LocalOwnership == PMR_ModulePackageOwnership.Official
                        ? localOfficialGroup
                        : localUserGroup;
                AddPackageToGroup(target, package);
            }

            return new[] { officialGroup, localGroup, myGroup };
        }

        protected override void DrawDetailsToolbar(PMR_SearchTreeNode<PMR_ModulePackageInfo> node)
        {
            if (GUILayout.Button(PMR_Text.PackageManagerImportDisk, EditorStyles.toolbarButton, GUILayout.Width(72f)))
                SelectAndImportFromDisk();

            if (GUILayout.Button(PMR_Text.PackageManagerImportGit, EditorStyles.toolbarButton, GUILayout.Width(72f)))
                PMR_ModulePackageGitImportWindow.Open(ImportFromGit);

            if (GUILayout.Button(PMR_Text.PackageManagerSync, EditorStyles.toolbarButton, GUILayout.Width(54f)))
                SyncCatalog(true);

            if (GUILayout.Button(PMR_Text.PackageManagerCheckUpdates, EditorStyles.toolbarButton, GUILayout.Width(72f)))
                CheckForUpdates(GetSelectedPackageItems(SelectedNodes));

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

        protected override void DrawGroupEditor(PMR_SearchTreeNode<PMR_ModulePackageInfo> group)
        {
            DrawHeaderCard(
                group.DisplayName,
                GetGroupSubtitle(group.Key),
                CreateBadge(PMR_Text.PackageManagerModuleCountPrefix + CountItems(group),
                    GetGroupBadgeBackground(group.Key)));

            EditorGUILayout.HelpBox(GetGroupHelp(group.Key), MessageType.Info);

            if (!string.IsNullOrWhiteSpace(operationStatus))
                EditorGUILayout.HelpBox(operationStatus, MessageType.Info);
        }

        protected override void DrawItemEditor(PMR_ModulePackageInfo item)
        {
            if (item == null) return;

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
                        : GetWarningBadgeBackground()));

            EditorGUILayout.HelpBox(item.IsRegistryRegistration
                ? PMR_Text.PackageManagerRegistrationEditHelp
                : PMR_Text.PackageManagerBaseHidden, MessageType.None);
            DrawPackageManagerInfo(item);

            if (!string.IsNullOrWhiteSpace(operationStatus))
                EditorGUILayout.HelpBox(operationStatus, MessageType.Info);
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
            menu.AddItem(new GUIContent(PMR_Text.PackageManagerCopyConfigPath), false,
                () => EditorGUIUtility.systemCopyBuffer = item.ConfigPath);

            if (!string.IsNullOrWhiteSpace(item.GitPath))
                menu.AddItem(new GUIContent(PMR_Text.PackageManagerCopyGitPath), false,
                    () => EditorGUIUtility.systemCopyBuffer = item.GitPath);
            else
                menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerCopyGitPath));

            if (item.IsRegistryRegistration && !string.IsNullOrWhiteSpace(GetCloneGitUrl(item)))
                menu.AddItem(new GUIContent(PMR_Text.PackageManagerQuickClone), false, () => QuickClone(item));
            else
                menu.AddDisabledItem(new GUIContent(PMR_Text.PackageManagerQuickClone));

            if (item.Source != null && item.Source.IsOfficial && !string.IsNullOrWhiteSpace(item.GitPath))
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

            List<PMR_ModuleJsonImageReference> images = info.images;
            List<string> registryParagraphs = item.IsRegistryRegistration
                ? item.RegistryDescriptionParagraphs
                : null;
            bool hasRegistryParagraphs = registryParagraphs != null && registryParagraphs.Count > 0;
            bool hasText = !string.IsNullOrWhiteSpace(info.summary) ||
                           hasRegistryParagraphs ||
                           !string.IsNullOrWhiteSpace(info.description) ||
                           !string.IsNullOrWhiteSpace(info.documentationUrl);
            bool hasImages = images != null && images.Count > 0;
            if (!hasText && !hasImages)
                return;

            DrawSection(PMR_Text.PackageManagerPackageInfo);

            if (!string.IsNullOrWhiteSpace(info.summary))
                EditorGUILayout.LabelField(info.summary, EditorStyles.boldLabel);

            if (hasRegistryParagraphs)
                DrawDescriptionParagraphs(registryParagraphs);
            else if (!string.IsNullOrWhiteSpace(info.description))
                EditorGUILayout.HelpBox(info.description, MessageType.None);

            if (!string.IsNullOrWhiteSpace(info.documentationUrl))
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(PMR_Text.PackageManagerDocs, GUILayout.Width(104f));
                EditorGUILayout.SelectableLabel(info.documentationUrl, EditorStyles.textField, GUILayout.Height(18f));
                if (GUILayout.Button(PMR_Text.PackageManagerOpen, EditorStyles.miniButton, GUILayout.Width(54f)))
                    Application.OpenURL(info.documentationUrl);
                EditorGUILayout.EndHorizontal();
            }

            DrawPackageImages(item, images);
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

        private void DrawPackageImages(PMR_ModulePackageInfo item, List<PMR_ModuleJsonImageReference> images)
        {
            if (images == null || images.Count == 0)
                return;

            DrawSection(PMR_Text.PackageManagerImages);

            for (int i = 0; i < images.Count; i++)
            {
                PMR_ModuleJsonImageReference image = images[i];
                if (image == null) continue;

                string title = !string.IsNullOrWhiteSpace(image.caption)
                    ? image.caption
                    : (!string.IsNullOrWhiteSpace(image.alt) ? image.alt : image.id);
                if (!string.IsNullOrWhiteSpace(title))
                    EditorGUILayout.LabelField(title, EditorStyles.miniBoldLabel);

                Texture2D texture = TryLoadPackageImage(item, image);
                if (texture != null)
                {
                    Rect rect = GUILayoutUtility.GetAspectRect((float)texture.width / texture.height,
                        GUILayout.MaxHeight(140f));
                    GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit);
                }

                if (!string.IsNullOrWhiteSpace(image.path))
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(PMR_Text.PackageManagerPath, GUILayout.Width(104f));
                    EditorGUILayout.SelectableLabel(ResolvePackageImagePath(item, image.path),
                        EditorStyles.textField,
                        GUILayout.Height(18f));
                    EditorGUILayout.EndHorizontal();
                }

                if (!string.IsNullOrWhiteSpace(image.url))
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(PMR_Text.PackageManagerUrl, GUILayout.Width(104f));
                    EditorGUILayout.SelectableLabel(image.url, EditorStyles.textField, GUILayout.Height(18f));
                    EditorGUILayout.EndHorizontal();
                }
            }
        }

        private static Texture2D TryLoadPackageImage(PMR_ModulePackageInfo item, PMR_ModuleJsonImageReference image)
        {
            string path = ResolvePackageImagePath(item, image?.path);
            if (string.IsNullOrWhiteSpace(path))
                return null;

            string assetPath = PMR_ModulePath.ToAssetPath(path);
            if (!string.IsNullOrWhiteSpace(assetPath))
                return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);

            string absolutePath = PMR_ModulePath.ToAbsolutePath(path);
            if (string.IsNullOrWhiteSpace(absolutePath) || !File.Exists(absolutePath))
                return null;

            if (packageImageCache.TryGetValue(absolutePath, out Texture2D cached) && cached != null)
                return cached;

            try
            {
                byte[] bytes = File.ReadAllBytes(absolutePath);
                var texture = new Texture2D(2, 2)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };

                if (!ImageConversion.LoadImage(texture, bytes))
                    return null;

                packageImageCache[absolutePath] = texture;
                return texture;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModulePackageManagerWindow] Failed to load package image: " +
                                 exception.Message);
                return null;
            }
        }

        private static string ResolvePackageImagePath(PMR_ModulePackageInfo item, string imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath))
                return string.Empty;
            if (Path.IsPathRooted(imagePath) || imagePath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                return PMR_ModulePath.NormalizePath(imagePath);
            if (item != null && !string.IsNullOrWhiteSpace(item.WorkspacePath))
                return PMR_ModulePath.ResolvePath(item.WorkspacePath, imagePath);
            if (item != null && item.IsRegistryRegistration && item.Source != null &&
                !string.IsNullOrWhiteSpace(item.Source.RootPath))
                return PMR_ModulePath.ResolvePath(item.Source.RootPath, imagePath);

            return PMR_ModulePath.ResolveModulesPath(imagePath);
        }

        private static string GetPackageLabel(PMR_ModulePackageInfo item)
        {
            if (item == null) return string.Empty;
            return string.IsNullOrWhiteSpace(item.DisplayName) ? item.ModuleId : item.DisplayName;
        }

        private static void AddPackageToGroup(PMR_SearchTreeNode<PMR_ModulePackageInfo> group,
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
                package.PackageName,
                package.PackageSummary,
                package.PackageDescription,
                package.Version,
                package.GitPath,
                package.ConfigPath);
            node.RowBackground = GetListRowBackground(package);
            group.Add(node);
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
                return "\u5B98\u65B9\u6A21\u5757\u6765\u81EA PMR \u6838\u5FC3\u6A21\u5757\u6E90\u3002";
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

        private void QuickClone(PMR_ModulePackageInfo item)
        {
            string gitUrl = GetCloneGitUrl(item);
            if (string.IsNullOrWhiteSpace(gitUrl))
                return;

            RunImport(overwrite => PMR_ModulePackageImporter.ImportFromGit(gitUrl, overwrite));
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
                if (item == null || !item.IsRegistryRegistration) continue;
                string gitUrl = GetCloneGitUrl(item);
                if (!string.IsNullOrWhiteSpace(gitUrl))
                    packageQueue.Enqueue(PackageQueueOperation.Clone(gitUrl, item));
            }

            StartPackageQueue();
        }

        private void QueuePullGit(IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                if (item != null && item.Source != null && item.Source.IsOfficial &&
                    !string.IsNullOrWhiteSpace(item.GitPath))
                {
                    packageQueue.Enqueue(PackageQueueOperation.Pull(item));
                }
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
            if (!EditorUtility.DisplayDialog(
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

        private static List<PMR_ModulePackageInfo> GetQuickCloneItems(
            IReadOnlyList<PMR_ModulePackageInfo> items)
        {
            var result = new List<PMR_ModulePackageInfo>();
            if (items == null) return result;
            for (int i = 0; i < items.Count; i++)
            {
                PMR_ModulePackageInfo item = items[i];
                if (item != null && item.IsRegistryRegistration && !string.IsNullOrWhiteSpace(GetCloneGitUrl(item)))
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
                if (item != null && item.Source != null && item.Source.IsOfficial &&
                    !string.IsNullOrWhiteSpace(item.GitPath))
                {
                    result.Add(item);
                }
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
                string message = PMR_Text.PackageManagerUpdateAvailablePrefix + label +
                                 "\n" + currentVersion + " -> " + remoteVersion;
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
            PMR_ModulePackageImportResult result = PMR_ModulePackageImporter.ImportFromGit(
                operation.GitUrl, false);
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
            }
            else
            {
                packageQueueRefreshPending = true;
                operationStatus = PMR_Text.PackageManagerQuickClone + ": " + operation.GitUrl;
            }

            EditorApplication.delayCall += ProcessNextPackageQueueOperation;
        }

        private void ProcessQueuedPull(PMR_ModulePackageInfo item)
        {
            if (item == null) return;
            var source = new PMR_ModulePackageSourceStore.GitSource
            {
                gitUrl = item.GitPath,
                cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(item.GitPath)
            };

            if (!PMR_ModulePackageGit.PullOrClone(source, out string output))
            {
                operationStatus = PMR_Text.PackageManagerPullGitFailedPrefix + Environment.NewLine + output;
                Debug.LogWarning(operationStatus);
                return;
            }

            packageQueueRefreshPending = true;
            operationStatus = PMR_Text.PackageManagerPullGitSuccessPrefix + item.GitPath;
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

        private static string GetCloneGitUrl(PMR_ModulePackageInfo item)
        {
            if (item == null)
                return string.Empty;
            if (!string.IsNullOrWhiteSpace(item.ImportGitUrl))
                return item.ImportGitUrl;
            if (item.Source != null && !string.IsNullOrWhiteSpace(item.Source.GitUrl))
                return item.Source.GitUrl;
            return item.GitPath ?? string.Empty;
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

            if (string.IsNullOrWhiteSpace(item.GitPath))
            {
                Debug.LogWarning(PMR_Text.PackageManagerGitEmptyWarning);
                operationStatus = PMR_Text.PackageManagerGitEmptyWarning;
                Repaint();
                return;
            }

            var source = new PMR_ModulePackageSourceStore.GitSource
            {
                gitUrl = item.GitPath,
                cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(item.GitPath)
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
                operationStatus = PMR_Text.PackageManagerPullGitSuccessPrefix + item.GitPath;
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

            Rect rect = GUILayoutUtility.GetRect(0f, HeaderLineHeight, GUILayout.ExpandWidth(true));
            Color background = EditorGUIUtility.isProSkin
                ? new Color(0.17f, 0.18f, 0.19f, 1f)
                : new Color(0.87f, 0.88f, 0.90f, 1f);
            EditorGUI.DrawRect(rect, background);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3f, rect.height), GetAccentBadgeBackground());
            GUI.Label(new Rect(rect.x + HeaderPadding, rect.y + 1f, rect.width - HeaderPadding * 2f, rect.height - 2f),
                title, SectionTitleStyle());
        }

        private void DrawHeaderCard(string title, string subtitle, params Badge[] badges)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.Space(2f);

            EditorGUILayout.LabelField(title ?? string.Empty, HeaderTitleStyle());
            if (!string.IsNullOrWhiteSpace(subtitle))
                EditorGUILayout.LabelField(subtitle, HeaderSubTitleStyle());

            if (badges != null && badges.Length > 0)
                DrawBadgeRow(badges);

            GUILayout.Space(2f);
            EditorGUILayout.EndVertical();
        }

        private void DrawBadgeRow(IReadOnlyList<Badge> badges)
        {
            if (badges == null || badges.Count == 0) return;

            EditorGUILayout.BeginHorizontal();
            for (int i = 0; i < badges.Count; i++)
                DrawBadge(badges[i]);
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawBadge(Badge badge)
        {
            if (string.IsNullOrWhiteSpace(badge.Text)) return;

            GUIStyle style = ChipStyle();
            Vector2 size = style.CalcSize(new GUIContent(badge.Text));
            Rect rect = GUILayoutUtility.GetRect(size.x + 16f, 18f, GUILayout.ExpandWidth(false));
            EditorGUI.DrawRect(rect, badge.Background);
            GUI.Label(rect, badge.Text, style);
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
                    fontSize = 12,
                    fontStyle = FontStyle.Bold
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
                    wordWrap = false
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
