using System;
using System.Collections.Generic;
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

        [SerializeField] private string moduleStem = DefaultStem;
        [SerializeField] private string moduleRootFolder = PMR_ModuleJsonGenerator.BuildDefaultModuleRootFolder(DefaultStem);
        [SerializeField] private PMR_ModuleJsonGenerator.ModuleCreationOptions options;
        [SerializeField] private bool overwriteExisting;
        [SerializeField] private string status = string.Empty;
        [SerializeField] private bool statusIsError;
        [SerializeField] private Vector2 scrollPosition;

        [SerializeField] private bool moduleSectionExpanded = true;
        [SerializeField] private bool packageSectionExpanded = true;

        private GUIStyle headerTitleStyle;
        private GUIStyle headerSubtitleStyle;
        private GUIStyle itemTitleStyle;
        private GUIStyle plannedPathStyle;
        private GUIContent windowIcon;
        private GUIContent addIcon;

        [MenuItem(PMR_Text.MenuModuleCreator)]
        private static void OpenChinese()
        {
            GetWindow<PMR_ModuleCreatorWindow>(PMR_Text.ModuleCreatorWindowTitle);
        }

        private void OnEnable()
        {
            minSize = new Vector2(520f, 520f);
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
                options.DisplayName = EditorGUILayout.TextField(PMR_Text.ModuleCreatorDisplayName, options.DisplayName);
                options.Version = EditorGUILayout.TextField(PMR_Text.ModuleCreatorVersion, options.Version);
                options.FrameworkVersion = EditorGUILayout.TextField(
                    PMR_Text.ModuleCreatorFrameworkVersion,
                    options.FrameworkVersion);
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
            ReplaceDefault(ref options.Version, previous.Version, next.Version);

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
                addIcon = new GUIContent(string.Empty, plus.image);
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
