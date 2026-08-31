using System;
using System.Collections.Generic;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public sealed class PMR_ModuleCreatorWindow : EditorWindow
    {
        private const string DefaultStem = "Sample";
        private const float ContentPadding = 14f;
        private const float HeaderHeight = 82f;
        private const float FooterHeight = 44f;

        private static readonly string[] OwnershipValues =
        {
            PMR_ModuleJsonProtocol.UserOwnership,
            PMR_ModuleJsonProtocol.OfficialOwnership
        };

        private static readonly string[] OwnershipLabels =
        {
            PMR_Text.ModuleCreatorOwnershipUser,
            PMR_Text.ModuleCreatorOwnershipOfficial
        };

        [SerializeField] private string moduleStem = DefaultStem;
        [SerializeField] private string moduleRootFolder = PMR_ModuleJsonGenerator.BuildDefaultModuleRootFolder(DefaultStem);
        [SerializeField] private PMR_ModuleJsonGenerator.ModuleCreationOptions options;
        [SerializeField] private bool overwriteExisting;
        [SerializeField] private string status = string.Empty;
        [SerializeField] private bool statusIsError;
        [SerializeField] private Vector2 scrollPosition;

        [SerializeField] private bool moduleSectionExpanded = true;
        [SerializeField] private bool packageSectionExpanded = true;
        [SerializeField] private bool dependencySectionExpanded;
        [SerializeField] private bool tagSectionExpanded;
        [SerializeField] private bool imageSectionExpanded;

        private GUIStyle headerTitleStyle;
        private GUIStyle headerSubtitleStyle;
        private GUIStyle itemTitleStyle;
        private GUIStyle plannedPathStyle;
        private GUIContent windowIcon;
        private GUIContent addIcon;
        private GUIContent removeIcon;

        [MenuItem(PMR_Text.MenuModuleCreator)]
        private static void OpenChinese()
        {
            GetWindow<PMR_ModuleCreatorWindow>(PMR_Text.ModuleCreatorWindowTitle);
        }

        private void OnEnable()
        {
            minSize = new Vector2(520f, 620f);
            NormalizeFields();
            EnsureStyles();
            titleContent = new GUIContent(PMR_Text.ModuleCreatorWindowTitle, windowIcon.image);
        }

        private void OnGUI()
        {
            NormalizeFields();
            EnsureStyles();
            DrawHeader();

            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(ContentPadding);
            EditorGUILayout.BeginVertical();

            DrawWorkspaceFields();
            EditorGUILayout.Space(10f);
            DrawModuleSection();
            EditorGUILayout.Space(4f);
            DrawPackageSection();
            EditorGUILayout.Space(4f);
            DrawDependenciesSection();
            EditorGUILayout.Space(4f);
            DrawTagsSection();
            EditorGUILayout.Space(4f);
            DrawImagesSection();
            EditorGUILayout.Space(12f);
            DrawPlannedFiles();

            if (!string.IsNullOrWhiteSpace(status))
            {
                EditorGUILayout.Space(8f);
                EditorGUILayout.HelpBox(status, statusIsError ? MessageType.Error : MessageType.Info);
            }

            GUILayout.Space(ContentPadding);
            EditorGUILayout.EndVertical();
            GUILayout.Space(ContentPadding);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndScrollView();

            DrawFooter();
        }

        private void DrawHeader()
        {
            Rect rect = GUILayoutUtility.GetRect(0f, HeaderHeight, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect, GetHeaderBackground());
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), GetAccentColor());

            const float iconSize = 38f;
            Rect iconRect = new Rect(rect.x + ContentPadding, rect.y + 15f, iconSize, iconSize);
            if (windowIcon.image != null)
                GUI.DrawTexture(iconRect, windowIcon.image, ScaleMode.ScaleToFit);

            float textX = iconRect.xMax + 12f;
            Rect titleRect = new Rect(textX, rect.y + 11f, rect.xMax - textX - ContentPadding, 26f);
            Rect subtitleRect = new Rect(textX, titleRect.yMax + 2f, titleRect.width, 38f);
            GUI.Label(titleRect, PMR_Text.ModuleCreatorTitle, headerTitleStyle);
            GUI.Label(subtitleRect, PMR_Text.ModuleCreatorIntro, headerSubtitleStyle);
        }

        private void DrawWorkspaceFields()
        {
            EditorGUILayout.LabelField(PMR_Text.ModuleCreatorModuleName, itemTitleStyle);
            string oldStem = moduleStem;
            moduleStem = EditorGUILayout.TextField(moduleStem);
            string newStem = PMR_ModuleJsonGenerator.NormalizeModuleName(moduleStem);
            if (!string.Equals(oldStem, newStem, StringComparison.Ordinal))
                ApplyStemDefaults(oldStem, newStem);

            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField(PMR_Text.ModuleCreatorRootPath, itemTitleStyle);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(PMR_Text.ModuleCreatorLockedRootPrefix, plannedPathStyle, GUILayout.Width(67f));
            moduleRootFolder = EditorGUILayout.TextField(moduleRootFolder);
            EditorGUILayout.EndHorizontal();
        }

        private void DrawModuleSection()
        {
            moduleSectionExpanded = PMR_InspectorGUI.SectionBar(
                moduleSectionExpanded,
                PMR_Text.ModuleCreatorModuleSection,
                PMR_InspectorSectionLevel.Primary);
            if (!moduleSectionExpanded)
                return;

            DrawIndented(() =>
            {
                options.ModuleId = EditorGUILayout.TextField(PMR_Text.ModuleCreatorModuleId, options.ModuleId);
                options.RegistryId = EditorGUILayout.TextField(PMR_Text.ModuleCreatorRegistryId, options.RegistryId);
                options.PackageName = EditorGUILayout.TextField(PMR_Text.ModuleCreatorPackageName, options.PackageName);
                options.DisplayName = EditorGUILayout.TextField(PMR_Text.ModuleCreatorDisplayName, options.DisplayName);
                options.Enabled = EditorGUILayout.Toggle(PMR_Text.ModuleCreatorEnabled, options.Enabled);
                options.Version = EditorGUILayout.TextField(PMR_Text.ModuleCreatorVersion, options.Version);
                options.GitPath = EditorGUILayout.TextField(PMR_Text.ModuleCreatorGitPath, options.GitPath);
                options.Scope = EditorGUILayout.TextField(PMR_Text.ModuleCreatorScope, options.Scope);

                int ownershipIndex = Array.IndexOf(OwnershipValues, options.Ownership);
                ownershipIndex = EditorGUILayout.Popup(
                    PMR_Text.ModuleCreatorOwnership,
                    ownershipIndex < 0 ? 0 : ownershipIndex,
                    OwnershipLabels);
                options.Ownership = OwnershipValues[ownershipIndex];

                options.CodeType = EditorGUILayout.TextField(PMR_Text.ModuleCreatorCodeType, options.CodeType);
                options.CodeAssembly = EditorGUILayout.TextField(
                    PMR_Text.ModuleCreatorCodeAssembly,
                    options.CodeAssembly);
            });
        }

        private void DrawPackageSection()
        {
            packageSectionExpanded = PMR_InspectorGUI.SectionBar(
                packageSectionExpanded,
                PMR_Text.ModuleCreatorPackageSection,
                PMR_InspectorSectionLevel.Primary);
            if (!packageSectionExpanded)
                return;

            DrawIndented(() =>
            {
                options.Summary = EditorGUILayout.TextField(PMR_Text.ModuleCreatorSummary, options.Summary);
                EditorGUILayout.LabelField(PMR_Text.ModuleCreatorDescription);
                options.Description = EditorGUILayout.TextArea(options.Description, GUILayout.MinHeight(62f));
                options.DocumentationUrl = EditorGUILayout.TextField(
                    PMR_Text.ModuleCreatorDocUrl,
                    options.DocumentationUrl);
            });
        }

        private void DrawDependenciesSection()
        {
            dependencySectionExpanded = PMR_InspectorGUI.SectionBar(
                dependencySectionExpanded,
                PMR_Text.ModuleCreatorDependenciesSection,
                PMR_InspectorSectionLevel.Primary,
                options.Dependencies.Count.ToString());
            if (!dependencySectionExpanded)
                return;

            DrawIndented(() =>
            {
                for (int i = 0; i < options.Dependencies.Count; i++)
                {
                    PMR_ModuleJsonDependency dependency =
                        options.Dependencies[i] ?? new PMR_ModuleJsonDependency();
                    options.Dependencies[i] = dependency;

                    EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                    DrawItemHeader(PMR_Text.ModuleCreatorDependency + " " + (i + 1), () =>
                    {
                        options.Dependencies.RemoveAt(i);
                        GUIUtility.ExitGUI();
                    });
                    dependency.id = EditorGUILayout.TextField(
                        PMR_Text.ModuleCreatorDependencyId,
                        dependency.id);
                    dependency.version = EditorGUILayout.TextField(
                        PMR_Text.ModuleCreatorDependencyVersion,
                        dependency.version);
                    EditorGUILayout.EndVertical();
                }

                if (GUILayout.Button(
                        CreateAddContent(PMR_Text.ModuleCreatorAddDependency),
                        EditorStyles.miniButton,
                        GUILayout.Height(23f)))
                    options.Dependencies.Add(new PMR_ModuleJsonDependency());
            });
        }

        private void DrawTagsSection()
        {
            tagSectionExpanded = PMR_InspectorGUI.SectionBar(
                tagSectionExpanded,
                PMR_Text.ModuleCreatorTagsSection,
                PMR_InspectorSectionLevel.Primary,
                options.Tags.Count.ToString());
            if (!tagSectionExpanded)
                return;

            DrawIndented(() =>
            {
                for (int i = 0; i < options.Tags.Count; i++)
                {
                    EditorGUILayout.BeginHorizontal();
                    options.Tags[i] = EditorGUILayout.TextField(
                        PMR_Text.ModuleCreatorTag + " " + (i + 1),
                        options.Tags[i]);
                    if (DrawRemoveButton())
                    {
                        options.Tags.RemoveAt(i);
                        GUIUtility.ExitGUI();
                    }
                    EditorGUILayout.EndHorizontal();
                }

                if (GUILayout.Button(
                        CreateAddContent(PMR_Text.ModuleCreatorAddTag),
                        EditorStyles.miniButton,
                        GUILayout.Height(23f)))
                    options.Tags.Add(string.Empty);
            });
        }

        private void DrawImagesSection()
        {
            imageSectionExpanded = PMR_InspectorGUI.SectionBar(
                imageSectionExpanded,
                PMR_Text.ModuleCreatorImagesSection,
                PMR_InspectorSectionLevel.Primary,
                options.Images.Count.ToString());
            if (!imageSectionExpanded)
                return;

            DrawIndented(() =>
            {
                for (int i = 0; i < options.Images.Count; i++)
                {
                    PMR_ModuleJsonImageReference image =
                        options.Images[i] ?? new PMR_ModuleJsonImageReference();
                    options.Images[i] = image;

                    EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                    DrawItemHeader(PMR_Text.ModuleCreatorImage + " " + (i + 1), () =>
                    {
                        options.Images.RemoveAt(i);
                        GUIUtility.ExitGUI();
                    });
                    image.id = EditorGUILayout.TextField(PMR_Text.ModuleCreatorImageId, image.id);
                    image.path = EditorGUILayout.TextField(PMR_Text.ModuleCreatorImagePath, image.path);
                    image.url = EditorGUILayout.TextField(PMR_Text.ModuleCreatorImageUrl, image.url);
                    image.alt = EditorGUILayout.TextField(PMR_Text.ModuleCreatorImageAlt, image.alt);
                    image.caption = EditorGUILayout.TextField(PMR_Text.ModuleCreatorImageCaption, image.caption);
                    EditorGUILayout.EndVertical();
                }

                if (GUILayout.Button(
                        CreateAddContent(PMR_Text.ModuleCreatorAddImage),
                        EditorStyles.miniButton,
                        GUILayout.Height(23f)))
                    options.Images.Add(new PMR_ModuleJsonImageReference());
            });
        }

        private void DrawPlannedFiles()
        {
            string stem = GetStem();
            List<string> plannedFiles = PMR_ModuleJsonGenerator.GetPlannedFiles(stem);

            EditorGUILayout.LabelField(PMR_Text.ModuleCreatorPlannedFilesTitle, itemTitleStyle);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.BeginHorizontal();
            GUIContent folderIcon = EditorGUIUtility.IconContent("Folder Icon");
            if (folderIcon.image != null)
                GUILayout.Label(folderIcon, GUILayout.Width(18f), GUILayout.Height(18f));
            GUILayout.Label(
                PMR_Text.ModuleCreatorLockedRootPrefix + moduleRootFolder,
                plannedPathStyle,
                GUILayout.Height(18f));
            EditorGUILayout.EndHorizontal();

            for (int i = 0; i < plannedFiles.Count; i++)
            {
                EditorGUILayout.BeginHorizontal();
                GUILayout.Space(22f);
                GUILayout.Label(plannedFiles[i], EditorStyles.miniLabel, GUILayout.Height(18f));
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawFooter()
        {
            Rect footerRect = EditorGUILayout.BeginVertical(EditorStyles.toolbar, GUILayout.Height(FooterHeight));
            EditorGUI.DrawRect(new Rect(footerRect.x, footerRect.y, footerRect.width, 1f), GetFooterBorderColor());
            EditorGUILayout.BeginHorizontal(GUILayout.Height(FooterHeight));
            GUILayout.Space(ContentPadding);
            overwriteExisting = GUILayout.Toggle(overwriteExisting, PMR_Text.ModuleCreatorOverwrite);
            GUILayout.FlexibleSpace();

            bool canCreate = CanCreate();
            using (new EditorGUI.DisabledScope(!canCreate))
            {
                Color previousBackground = GUI.backgroundColor;
                GUI.backgroundColor = GetAccentColor();
                GUIContent content = new GUIContent(
                    PMR_Text.ModuleCreatorCreateButton,
                    addIcon.image,
                    PMR_Text.ModuleCreatorCreateButton);
                if (GUILayout.Button(content, GUILayout.Width(176f), GUILayout.Height(30f)))
                    CreateModule();
                GUI.backgroundColor = previousBackground;
            }

            GUILayout.Space(ContentPadding);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawItemHeader(string title, Action removeAction)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(title, itemTitleStyle);
            if (DrawRemoveButton())
                removeAction();
            EditorGUILayout.EndHorizontal();
        }

        private bool DrawRemoveButton()
        {
            return GUILayout.Button(
                removeIcon,
                EditorStyles.miniButton,
                GUILayout.Width(26f),
                GUILayout.Height(19f));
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

        private GUIContent CreateAddContent(string text)
        {
            return new GUIContent(text, addIcon.image, text);
        }

        private void CreateModule()
        {
            string stem = GetStem();
            PMR_ModuleJsonGenerator.GenerationResult result = PMR_ModuleJsonGenerator.GenerateModuleWithOptions(
                stem,
                moduleRootFolder,
                options,
                overwriteExisting);
            if (!result.Succeeded)
            {
                statusIsError = true;
                status = string.IsNullOrWhiteSpace(result.Error)
                    ? PMR_Text.ModuleCreatorFailed
                    : PMR_Text.ModuleCreatorFailed + result.Error;
                return;
            }

            statusIsError = false;
            status = PMR_Text.ModuleCreatorCreated + string.Join(", ", result.WrittenFiles);
        }

        private void NormalizeFields()
        {
            moduleStem = PMR_ModuleJsonGenerator.NormalizeModuleName(moduleStem);
            moduleRootFolder = PMR_ModuleJsonGenerator.NormalizeModuleRootFolder(moduleRootFolder, moduleStem);
            if (options == null)
                options = PMR_ModuleJsonGenerator.CreateDefaultOptions(moduleStem);
            if (options.Dependencies == null)
                options.Dependencies = new List<PMR_ModuleJsonDependency>();
            if (options.Tags == null)
                options.Tags = new List<string>();
            if (options.Images == null)
                options.Images = new List<PMR_ModuleJsonImageReference>();
        }

        private bool CanCreate()
        {
            return !string.IsNullOrWhiteSpace(moduleStem) &&
                   !string.IsNullOrWhiteSpace(options.ModuleId) &&
                   !string.IsNullOrWhiteSpace(options.CodeType);
        }

        private string GetStem()
        {
            return PMR_ModuleJsonGenerator.NormalizeModuleName(moduleStem);
        }

        private void ApplyStemDefaults(string previousStem, string newStem)
        {
            PMR_ModuleJsonGenerator.ModuleCreationOptions previous =
                PMR_ModuleJsonGenerator.CreateDefaultOptions(previousStem);
            PMR_ModuleJsonGenerator.ModuleCreationOptions next =
                PMR_ModuleJsonGenerator.CreateDefaultOptions(newStem);

            ReplaceDefault(ref options.ModuleId, previous.ModuleId, next.ModuleId);
            ReplaceDefault(ref options.RegistryId, previous.RegistryId, next.RegistryId);
            ReplaceDefault(ref options.DisplayName, previous.DisplayName, next.DisplayName);
            ReplaceDefault(ref options.CodeType, previous.CodeType, next.CodeType);
            ReplaceDefault(ref options.Summary, previous.Summary, next.Summary);

            string previousRoot = PMR_ModuleJsonGenerator.BuildDefaultModuleRootFolder(previousStem);
            if (string.IsNullOrWhiteSpace(moduleRootFolder) ||
                string.Equals(moduleRootFolder, previousRoot, StringComparison.OrdinalIgnoreCase))
                moduleRootFolder = PMR_ModuleJsonGenerator.BuildDefaultModuleRootFolder(newStem);
        }

        private static void ReplaceDefault(ref string value, string previousDefault, string nextDefault)
        {
            if (string.IsNullOrWhiteSpace(value) ||
                string.Equals(value, previousDefault, StringComparison.Ordinal))
                value = nextDefault;
        }

        private void EnsureStyles()
        {
            if (windowIcon == null)
            {
                windowIcon = EditorGUIUtility.IconContent("Prefab Icon");
                GUIContent plus = EditorGUIUtility.IconContent("Toolbar Plus");
                GUIContent minus = EditorGUIUtility.IconContent("Toolbar Minus");
                addIcon = new GUIContent(string.Empty, plus.image);
                removeIcon = new GUIContent(string.Empty, minus.image, PMR_Text.ModuleCreatorRemove);
            }

            if (headerTitleStyle == null)
            {
                headerTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 17,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft
                };
            }

            if (headerSubtitleStyle == null)
            {
                headerSubtitleStyle = new GUIStyle(EditorStyles.label)
                {
                    fontSize = 11,
                    wordWrap = true,
                    alignment = TextAnchor.UpperLeft
                };
                headerSubtitleStyle.normal.textColor = EditorGUIUtility.isProSkin
                    ? new Color(0.74f, 0.76f, 0.79f, 1f)
                    : new Color(0.34f, 0.36f, 0.39f, 1f);
            }

            if (itemTitleStyle == null)
            {
                itemTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 11,
                    alignment = TextAnchor.MiddleLeft
                };
            }

            if (plannedPathStyle == null)
            {
                plannedPathStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft,
                    clipping = TextClipping.Clip
                };
            }
        }

        private static Color GetHeaderBackground()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.15f, 0.16f, 0.18f, 1f)
                : new Color(0.90f, 0.92f, 0.94f, 1f);
        }

        private static Color GetAccentColor()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.20f, 0.63f, 0.92f, 1f)
                : new Color(0.20f, 0.54f, 0.80f, 1f);
        }

        private static Color GetFooterBorderColor()
        {
            return EditorGUIUtility.isProSkin
                ? new Color(0.08f, 0.08f, 0.09f, 1f)
                : new Color(0.67f, 0.68f, 0.70f, 1f);
        }
    }
}
