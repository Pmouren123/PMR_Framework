// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using PMR.UnityMCP.Editor.DI;
using PMR.UnityMCP.Editor.Services;
using PMR.UnityMCP.Editor.Settings;
using PMR.UnityMCP.Editor.Tools;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal class PMRProjectSkillsWindow : EditorWindow
    {
        private readonly Dictionary<string, Toggle> _optionalSkillToggles = new Dictionary<string, Toggle>(StringComparer.OrdinalIgnoreCase);
        private ISettingsController _settingsController;
        private VisualElement _mainContainer;
        private Label _statusLabel;
        private Label _manifestPathLabel;
        private VisualElement _generatedFilesContainer;
        private Toggle _enableCurrentPlatformToggle;
        private PopupField<string> _platformDropdown;
        private string[] _platformTargets;
        private int _selectedTargetIndex;

        [MenuItem(MCPEditorMenu.Skills, false, 2)]
        public static void ShowWindow()
        {
            var window = GetWindow<PMRProjectSkillsWindow>("项目技能");
            window.minSize = new Vector2(420, 520);
            window.Show();
        }

        public void CreateGUI()
        {
            _settingsController = RootScopeServices.Services?.GetService(typeof(ISettingsController))
                as ISettingsController;

            if (_settingsController == null)
            {
                rootVisualElement.Add(new Label("服务初始化失败。"));
                return;
            }

            BuildUI();
        }

        private void BuildUI()
        {
            rootVisualElement.Clear();
            rootVisualElement.style.flexGrow = 1;
            rootVisualElement.style.backgroundColor = new Color(0.18f, 0.18f, 0.18f);

            _mainContainer = new VisualElement();
            _mainContainer.style.flexGrow = 1;
            _mainContainer.style.paddingLeft = 10;
            _mainContainer.style.paddingRight = 10;
            _mainContainer.style.paddingTop = 10;
            _mainContainer.style.paddingBottom = 10;
            rootVisualElement.Add(_mainContainer);

            var header = CreateSection();
            header.style.marginBottom = 10;
            var title = new Label("项目技能");
            title.style.fontSize = 17;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = Color.white;
            title.style.marginBottom = 4;
            header.Add(title);

            var hintLabel = new Label("为受支持的 AI 客户端配置项目级技能。内置技能始终会安装，可选技能会在验证后添加。");
            hintLabel.style.fontSize = 11;
            hintLabel.style.color = new Color(0.65f, 0.65f, 0.65f);
            hintLabel.style.whiteSpace = WhiteSpace.Normal;
            header.Add(hintLabel);
            _mainContainer.Add(header);

            var scrollView = new ScrollView(ScrollViewMode.Vertical);
            scrollView.style.flexGrow = 1;
            scrollView.style.marginBottom = 8;
            _mainContainer.Add(scrollView);

            _mainContainer = scrollView.contentContainer;

            BuildPlatformSection();
            BuildSkillsSection();
            BuildStatusSection();
            BuildActionsSection(rootVisualElement);

            RefreshStatus();
        }

        private void BuildPlatformSection()
        {
            var section = CreateSection();
            section.Add(CreateSectionHeader("当前平台"));

            _platformTargets = new[] { "Claude Code", "Cursor", "VS Code", "Trae", "Kiro", "Codex", "Grok", MCPClientConfiguration.DeepSeekTargetName };
            _selectedTargetIndex = Mathf.Clamp(_selectedTargetIndex, 0, _platformTargets.Length - 1);
            var persistedTargetName = _settingsController.MCPSelectedConfigTarget;
            if (!string.IsNullOrWhiteSpace(persistedTargetName))
            {
                var persistedIndex = Array.FindIndex(_platformTargets, name => string.Equals(name, persistedTargetName, StringComparison.OrdinalIgnoreCase));
                if (persistedIndex >= 0)
                    _selectedTargetIndex = persistedIndex;
            }

            _platformDropdown = new PopupField<string>(new List<string>(_platformTargets), _selectedTargetIndex);
            _platformDropdown.style.marginBottom = 6;
            _platformDropdown.RegisterValueChangedCallback(evt =>
            {
                _selectedTargetIndex = Array.IndexOf(_platformTargets, evt.newValue);
                _settingsController.MCPSelectedConfigTarget = evt.newValue;
                BuildUI();
            });
            section.Add(_platformDropdown);

            var currentPlatformId = GetCurrentSkillsPlatformId();
            var currentPlatformSupported = !string.IsNullOrEmpty(currentPlatformId);
            var manifest = ProjectSkillsManager.LoadManifest(GetProjectRootPath());

            _enableCurrentPlatformToggle = new Toggle("为当前平台启用技能");
            _enableCurrentPlatformToggle.SetValueWithoutNotify(
                currentPlatformSupported &&
                manifest.platforms.Contains(currentPlatformId, StringComparer.OrdinalIgnoreCase));
            _enableCurrentPlatformToggle.SetEnabled(currentPlatformSupported);
            _enableCurrentPlatformToggle.style.marginBottom = 4;
            section.Add(_enableCurrentPlatformToggle);

            if (!currentPlatformSupported)
            {
                section.Add(CreateHint("当前平台暂不支持项目技能集成。支持的平台：Codex、Claude Code、Cursor、Grok、DeepSeek Harness。", new Color(1f, 0.75f, 0.45f)));
            }

            _mainContainer.Add(section);
        }

        private void BuildSkillsSection()
        {
            var manifest = ProjectSkillsManager.LoadManifest(GetProjectRootPath());
            _optionalSkillToggles.Clear();

            var builtInSection = CreateSection();
            builtInSection.Add(CreateSectionHeader("内置技能"));

            foreach (var skill in ProjectSkillsManager.GetBuiltInSkills())
            {
                builtInSection.Add(CreateSkillRow(
                    GetSkillDisplayTitle(skill),
                    GetSkillDisplayDescription(skill),
                    "必需"));
            }
            _mainContainer.Add(builtInSection);

            var optionalSection = CreateSection();
            optionalSection.Add(CreateSectionHeader("可选技能"));

            var optionalSkills = ProjectSkillsManager.GetOptionalSkills();
            foreach (var skill in optionalSkills)
            {
                var toggle = new Toggle(GetSkillDisplayTitle(skill));
                toggle.SetValueWithoutNotify(manifest.optionalSkills.Contains(skill.Id, StringComparer.OrdinalIgnoreCase));
                toggle.style.marginBottom = 0;
                toggle.style.unityFontStyleAndWeight = FontStyle.Bold;
                optionalSection.Add(toggle);

                var description = CreateHint(GetSkillDisplayDescription(skill), new Color(0.58f, 0.58f, 0.58f));
                description.style.marginLeft = 18;
                description.style.marginBottom = 6;
                optionalSection.Add(description);

                _optionalSkillToggles[skill.Id] = toggle;
            }

            var optionalHint = optionalSkills.Count > 0
                ? "取消勾选可选技能并点击“应用技能”即可移除。内置技能无法移除。"
                : "目前没有可用的可选技能。其他技能会在验证后添加。";
            optionalSection.Add(CreateHint(optionalHint, new Color(0.65f, 0.65f, 0.65f)));
            _mainContainer.Add(optionalSection);
        }

        private void BuildActionsSection(VisualElement root)
        {
            var actionRow = new VisualElement();
            actionRow.style.flexDirection = FlexDirection.Row;
            actionRow.style.alignItems = Align.Center;
            actionRow.style.paddingLeft = 10;
            actionRow.style.paddingRight = 10;
            actionRow.style.paddingTop = 8;
            actionRow.style.paddingBottom = 8;
            actionRow.style.backgroundColor = new Color(0.16f, 0.16f, 0.16f);

            var applyButton = new Button(() =>
            {
                ApplyProjectSkillsConfiguration();
                RefreshStatus();
            });
            applyButton.text = "应用技能";
            applyButton.style.height = 26;
            applyButton.style.width = 100;
            applyButton.style.backgroundColor = new Color(0.25f, 0.45f, 0.65f);
            applyButton.style.color = Color.white;
            actionRow.Add(applyButton);

            var refreshButton = new Button(RefreshStatus);
            refreshButton.text = "刷新";
            refreshButton.style.height = 26;
            refreshButton.style.width = 80;
            refreshButton.style.marginLeft = 6;
            actionRow.Add(refreshButton);

            root.Add(actionRow);
        }

        private void BuildStatusSection()
        {
            var section = CreateSection();
            section.Add(CreateSectionHeader("已安装文件"));

            _statusLabel = new Label();
            _statusLabel.style.fontSize = 11;
            _statusLabel.style.marginBottom = 4;
            section.Add(_statusLabel);

            _manifestPathLabel = new Label();
            _manifestPathLabel.style.fontSize = 10;
            _manifestPathLabel.style.color = new Color(0.5f, 0.5f, 0.5f);
            _manifestPathLabel.style.marginBottom = 6;
            _manifestPathLabel.style.whiteSpace = WhiteSpace.Normal;
            section.Add(_manifestPathLabel);

            _generatedFilesContainer = new VisualElement();
            section.Add(_generatedFilesContainer);
            _mainContainer.Add(section);
        }

        private void RefreshStatus()
        {
            if (_statusLabel == null || _manifestPathLabel == null || _generatedFilesContainer == null)
                return;

            var projectRoot = GetProjectRootPath();
            var manifest = ProjectSkillsManager.LoadManifest(projectRoot);
            var installedSkills = ProjectSkillsManager.GetInstalledSkills(manifest);
            var currentPlatformId = GetCurrentSkillsPlatformId();
            var currentPlatformDisplayName = GetCurrentSkillsPlatformDisplayName();
            var currentPlatformSupported = !string.IsNullOrEmpty(currentPlatformId);
            var currentPlatformConfigured = currentPlatformSupported &&
                                            manifest.platforms.Contains(currentPlatformId, StringComparer.OrdinalIgnoreCase);
            var manifestPath = ProjectSkillsManager.GetManifestPath(projectRoot);
            var manifestExists = File.Exists(manifestPath);

            if (_enableCurrentPlatformToggle != null)
            {
                _enableCurrentPlatformToggle.SetEnabled(currentPlatformSupported);
                _enableCurrentPlatformToggle.SetValueWithoutNotify(currentPlatformConfigured);
            }

            if (!currentPlatformSupported)
            {
                _statusLabel.text = $"状态：当前平台不受支持 | 内置：{ProjectSkillsManager.GetBuiltInSkills().Count} | 已安装可选技能：{manifest.optionalSkills.Count}";
                _statusLabel.style.color = new Color(1f, 0.6f, 0.4f);
            }
            else if (!currentPlatformConfigured)
            {
                _statusLabel.text = $"状态：未为 {currentPlatformDisplayName} 配置 | 内置：{ProjectSkillsManager.GetBuiltInSkills().Count} | 已安装可选技能：{manifest.optionalSkills.Count}";
                _statusLabel.style.color = new Color(1f, 0.6f, 0.4f);
            }
            else
            {
                _statusLabel.text = $"状态：已为 {currentPlatformDisplayName} 配置 | 技能数：{installedSkills.Count}";
                _statusLabel.style.color = new Color(0.4f, 1f, 0.4f);
            }

            _manifestPathLabel.text = manifestExists
                ? $"清单文件：{manifestPath}"
                : $"清单文件将创建于：{manifestPath}";
            RefreshGeneratedFiles(projectRoot, manifest, currentPlatformId, currentPlatformDisplayName, currentPlatformConfigured);
        }

        private void ApplyProjectSkillsConfiguration()
        {
            var projectRoot = GetProjectRootPath();
            var currentPlatformId = GetCurrentSkillsPlatformId();
            var selectedOptionalSkills = _optionalSkillToggles
                .Where(entry => entry.Value.value)
                .Select(entry => entry.Key)
                .ToArray();

            try
            {
                if (string.IsNullOrEmpty(currentPlatformId))
                {
                    EditorUtility.DisplayDialog(
                        "项目技能配置",
                        "当前选择的平台暂不支持项目技能。\n\n请选择 Codex、Claude Code、Cursor、Grok 或 DeepSeek Harness。",
                        "确定");
                    return;
                }

                var manifest = ProjectSkillsManager.LoadManifest(projectRoot);
                var selectedPlatforms = new HashSet<string>(manifest.platforms, StringComparer.OrdinalIgnoreCase);
                if (_enableCurrentPlatformToggle != null && _enableCurrentPlatformToggle.value)
                    selectedPlatforms.Add(currentPlatformId);
                else
                    selectedPlatforms.Remove(currentPlatformId);

                var conflictPaths = ProjectSkillsManager.GetPlatformConflictPaths(projectRoot, selectedPlatforms);
                if (conflictPaths.Length > 0)
                {
                    var overwrite = EditorUtility.DisplayDialog(
                        "项目技能配置",
                        "发现现有的、非 PMR 管理的项目指令文件：\n\n" +
                        string.Join("\n", conflictPaths) +
                        "\n\n是否用 PMR 管理的文件覆盖？",
                        "覆盖",
                        "取消");

                    if (!overwrite)
                        return;
                }

                ProjectSkillsManager.ApplyConfiguration(projectRoot, selectedPlatforms, selectedOptionalSkills);

                EditorUtility.DisplayDialog(
                    "项目技能配置",
                    "项目技能配置已成功更新。\n\n" +
                    $"清单文件：\n{ProjectSkillsManager.GetManifestPath(projectRoot)}",
                    "确定");

                BuildUI();
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog(
                    "项目技能配置错误",
                    $"配置失败：\n{ex.Message}",
                    "确定");
            }
        }

        private string GetCurrentSkillsPlatformId()
        {
            if (_platformTargets == null || _platformTargets.Length == 0)
                return null;

            var idx = Mathf.Clamp(_selectedTargetIndex, 0, _platformTargets.Length - 1);
            return MapTargetNameToSkillsPlatformId(_platformTargets[idx]);
        }

        private string GetCurrentSkillsPlatformDisplayName()
        {
            if (_platformTargets == null || _platformTargets.Length == 0)
                return "未知";

            var idx = Mathf.Clamp(_selectedTargetIndex, 0, _platformTargets.Length - 1);
            return _platformTargets[idx];
        }

        private static string MapTargetNameToSkillsPlatformId(string targetName)
        {
            switch (targetName?.Trim())
            {
                case "Codex":
                    return "codex";
                case "Claude Code":
                    return "claude";
                case "Cursor":
                    return "cursor";
                case "Grok":
                    return "grok";
                case MCPClientConfiguration.DeepSeekTargetName:
                    return "deepseek";
                default:
                    return null;
            }
        }

        private void RefreshGeneratedFiles(
            string projectRoot,
            ProjectSkillsManager.ProjectSkillsManifest manifest,
            string currentPlatformId,
            string currentPlatformDisplayName,
            bool currentPlatformConfigured)
        {
            _generatedFilesContainer.Clear();

            if (string.IsNullOrEmpty(currentPlatformId))
            {
                _generatedFilesContainer.Add(CreateHint($"{currentPlatformDisplayName} 暂不支持项目技能。", new Color(0.6f, 0.6f, 0.6f)));
                return;
            }

            if (!currentPlatformConfigured)
            {
                _generatedFilesContainer.Add(CreateHint($"{currentPlatformDisplayName} 技能尚未配置。请为当前平台启用技能，然后点击“应用技能”生成文件。", new Color(0.7f, 0.7f, 0.7f)));
                return;
            }

            var paths = ProjectSkillsManager.GetGeneratedPathsForPlatform(projectRoot, manifest, currentPlatformId);
            if (paths.Count == 0)
            {
                _generatedFilesContainer.Add(CreateHint($"{currentPlatformDisplayName} 的生成文件：无。", new Color(0.6f, 0.6f, 0.6f)));
                return;
            }

            _generatedFilesContainer.Add(CreateHint($"{currentPlatformDisplayName} 的生成文件：", new Color(0.7f, 0.7f, 0.7f)));
            foreach (var path in paths)
            {
                var exists = File.Exists(path) || Directory.Exists(path);
                var row = new Label($"{(exists ? "正常" : "缺失")}  {path}");
                row.style.fontSize = 10;
                row.style.color = exists ? new Color(0.55f, 0.85f, 0.55f) : new Color(1f, 0.65f, 0.45f);
                row.style.marginLeft = 8;
                row.style.marginBottom = 2;
                row.style.whiteSpace = WhiteSpace.Normal;
                _generatedFilesContainer.Add(row);
            }
        }

        private static string GetProjectRootPath()
        {
            return Path.GetDirectoryName(Application.dataPath) ?? Application.dataPath;
        }

        private static VisualElement CreateSection()
        {
            var section = new VisualElement();
            section.style.backgroundColor = new Color(0.205f, 0.205f, 0.205f);
            section.style.borderTopLeftRadius = 5;
            section.style.borderTopRightRadius = 5;
            section.style.borderBottomLeftRadius = 5;
            section.style.borderBottomRightRadius = 5;
            section.style.paddingLeft = 8;
            section.style.paddingRight = 8;
            section.style.paddingTop = 7;
            section.style.paddingBottom = 7;
            section.style.marginBottom = 8;
            return section;
        }

        private static Label CreateSectionHeader(string text)
        {
            var label = new Label(text);
            label.style.fontSize = 12;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.color = new Color(0.82f, 0.82f, 0.82f);
            label.style.marginBottom = 5;
            return label;
        }

        private static Label CreateHint(string text, Color color)
        {
            var label = new Label(text);
            label.style.fontSize = 10;
            label.style.color = color;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginBottom = 4;
            return label;
        }

        private static VisualElement CreateSkillRow(string title, string description, string badgeText)
        {
            var row = new VisualElement();
            row.style.backgroundColor = new Color(0.17f, 0.17f, 0.17f);
            row.style.borderTopLeftRadius = 4;
            row.style.borderTopRightRadius = 4;
            row.style.borderBottomLeftRadius = 4;
            row.style.borderBottomRightRadius = 4;
            row.style.paddingLeft = 7;
            row.style.paddingRight = 7;
            row.style.paddingTop = 5;
            row.style.paddingBottom = 5;
            row.style.marginBottom = 4;

            var titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.alignItems = Align.Center;

            var titleLabel = new Label(title);
            titleLabel.style.flexGrow = 1;
            titleLabel.style.fontSize = 11;
            titleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            titleLabel.style.color = new Color(0.88f, 0.88f, 0.88f);
            titleRow.Add(titleLabel);

            var badge = new Label(badgeText);
            badge.style.fontSize = 9;
            badge.style.color = Color.white;
            badge.style.backgroundColor = new Color(0.32f, 0.48f, 0.7f);
            badge.style.borderTopLeftRadius = 3;
            badge.style.borderTopRightRadius = 3;
            badge.style.borderBottomLeftRadius = 3;
            badge.style.borderBottomRightRadius = 3;
            badge.style.paddingLeft = 5;
            badge.style.paddingRight = 5;
            badge.style.paddingTop = 1;
            badge.style.paddingBottom = 1;
            titleRow.Add(badge);

            row.Add(titleRow);

            var descriptionLabel = new Label(description);
            descriptionLabel.style.fontSize = 10;
            descriptionLabel.style.color = new Color(0.6f, 0.6f, 0.6f);
            descriptionLabel.style.marginTop = 3;
            descriptionLabel.style.whiteSpace = WhiteSpace.Normal;
            row.Add(descriptionLabel);

            return row;
        }

        private static string GetSkillDisplayTitle(ProjectSkillsManager.SkillDefinition skill)
        {
            if (skill == null)
                return string.Empty;

            switch (skill.Id)
            {
                case "unity-mcp-workflow":
                    return "Unity MCP 工作流";
                default:
                    return skill.Title;
            }
        }

        private static string GetSkillDisplayDescription(ProjectSkillsManager.SkillDefinition skill)
        {
            if (skill == null)
                return string.Empty;

            switch (skill.Id)
            {
                case "unity-mcp-workflow":
                    return "用于高效使用 Unity MCP 编辑、导入、编译、检查和测试 Unity 项目。";
                default:
                    return skill.Description;
            }
        }
    }
}
