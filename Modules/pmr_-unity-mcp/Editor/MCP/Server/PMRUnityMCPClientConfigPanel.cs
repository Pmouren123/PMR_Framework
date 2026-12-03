// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PMR.UnityMCP.Editor.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal sealed class PMRUnityMCPClientConfigPanel
    {
        private readonly ISettingsController _settings;
        private readonly MCPServerService _server;
        private readonly Action _rebuildWindow;
        private MCPConfigTarget[] _targets;
        private int _selectedTargetIndex;
        private Label _configStatusLabel;
        private Label _configPathLabel;
        private Button _openConfigFolderButton;

        public PMRUnityMCPClientConfigPanel(
            ISettingsController settings,
            MCPServerService server,
            Action rebuildWindow)
        {
            _settings = settings;
            _server = server;
            _rebuildWindow = rebuildWindow;
        }

        public void AddTo(VisualElement parent)
        {
            var label = new Label("一键配置 MCP");
            label.style.fontSize = 12;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.color = new Color(0.75f, 0.75f, 0.75f);
            label.style.marginBottom = 6;
            parent.Add(label);

            var homePath = GetUserHomePath();
            _targets = CreateTargets(homePath);
            var names = _targets.Select(target => target.Name).ToList();

            _selectedTargetIndex = Mathf.Clamp(_selectedTargetIndex, 0, _targets.Length - 1);
            var persistedTargetName = _settings.MCPSelectedConfigTarget;
            if (!string.IsNullOrWhiteSpace(persistedTargetName))
            {
                var persistedIndex = names.FindIndex(name =>
                    string.Equals(name, persistedTargetName, StringComparison.OrdinalIgnoreCase));
                if (persistedIndex >= 0)
                    _selectedTargetIndex = persistedIndex;
            }

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 4;

            var dropdown = new PopupField<string>(names, _selectedTargetIndex);
            dropdown.style.flexGrow = 1;
            dropdown.style.height = 26;
            dropdown.RegisterValueChangedCallback(evt =>
            {
                _selectedTargetIndex = names.IndexOf(evt.newValue);
                _settings.MCPSelectedConfigTarget = evt.newValue;
                _rebuildWindow?.Invoke();
            });
            row.Add(dropdown);

            var configureButton = new Button(() =>
            {
                ConfigureMCPForTarget(_targets[_selectedTargetIndex]);
                RefreshStatus();
            });
            configureButton.text = "配置";
            configureButton.style.height = 26;
            configureButton.style.width = 80;
            configureButton.style.marginLeft = 4;
            configureButton.style.backgroundColor = new Color(0.2f, 0.5f, 0.3f);
            configureButton.style.color = Color.white;
            row.Add(configureButton);

            var selectedTarget = _targets[_selectedTargetIndex];
            var skillsSupported = !string.IsNullOrEmpty(MapTargetNameToSkillsPlatformId(selectedTarget.Name));
            var configureSkillsButton = new Button(() =>
            {
                ConfigureMCPAndSkillsForTarget(_targets[_selectedTargetIndex]);
                RefreshStatus();
            });
            configureSkillsButton.text = "配置 + 技能";
            configureSkillsButton.style.height = 26;
            configureSkillsButton.style.width = 130;
            configureSkillsButton.style.marginLeft = 4;
            configureSkillsButton.style.backgroundColor = new Color(0.25f, 0.45f, 0.65f);
            configureSkillsButton.style.color = Color.white;
            configureSkillsButton.SetEnabled(skillsSupported);
            row.Add(configureSkillsButton);

            parent.Add(row);

            var copyButton = new Button(() =>
            {
                EditorGUIUtility.systemCopyBuffer = CreateConfigurationText(_targets[_selectedTargetIndex]);
            }) { text = "复制配置", tooltip = "复制当前端口的配置，可粘贴到其他位置或在其他电脑重新生成。" };
            parent.Add(copyButton);

            if (!selectedTarget.IsLMStudio)
                AddConfigPathControls(parent, selectedTarget);

            if (selectedTarget.IsDeepSeek)
            {
                var hint = new Label("Harness 使用 cordis.patch.yml；默认读取 DSH_HOME 或当前用户的 ~/.dsh。可选择 profile 的 patch 文件，或复制配置到独立文件后用 --patch 加载。配置会注册 pmr MCP 工具，重启 Harness 后生效。");
                hint.style.whiteSpace = WhiteSpace.Normal;
                hint.style.fontSize = 10;
                parent.Add(hint);
            }

            var skillsHint = new Label(skillsSupported
                ? "“配置 + 技能”还会安装项目 MCP 工作流技能。"
                : "项目技能目前支持 Claude Code、Cursor、Codex、Grok 和 DeepSeek Harness。");
            skillsHint.style.fontSize = 10;
            skillsHint.style.color = new Color(0.6f, 0.6f, 0.6f);
            skillsHint.style.marginBottom = 4;
            skillsHint.style.whiteSpace = WhiteSpace.Normal;
            parent.Add(skillsHint);

            _configStatusLabel = new Label();
            _configStatusLabel.style.fontSize = 11;
            _configStatusLabel.style.marginBottom = 2;
            parent.Add(_configStatusLabel);

            var configPathRow = new VisualElement();
            configPathRow.style.flexDirection = FlexDirection.Row;
            configPathRow.style.alignItems = Align.Center;
            configPathRow.style.marginBottom = 6;

            _configPathLabel = new Label();
            _configPathLabel.style.fontSize = 10;
            _configPathLabel.style.color = new Color(0.5f, 0.5f, 0.5f);
            _configPathLabel.style.whiteSpace = WhiteSpace.Normal;
            _configPathLabel.style.flexGrow = 1;
            configPathRow.Add(_configPathLabel);

            _openConfigFolderButton = new Button(OpenSelectedConfigFolder)
            {
                text = "打开文件夹",
                tooltip = "打开当前 MCP 配置文件所在的文件夹"
            };
            _openConfigFolderButton.style.height = 22;
            _openConfigFolderButton.style.width = 92;
            _openConfigFolderButton.style.marginLeft = 6;
            configPathRow.Add(_openConfigFolderButton);
            parent.Add(configPathRow);

            RefreshStatus();
        }

        public void RefreshStatus()
        {
            if (_configStatusLabel == null || _configPathLabel == null || _targets == null)
                return;

            var idx = Mathf.Clamp(_selectedTargetIndex, 0, _targets.Length - 1);
            var target = _targets[idx];

            if (target.IsLMStudio)
            {
                var existingPaths = GetExistingLMStudioConfigPaths(GetUserHomePath());
                bool hasExistingConfig = existingPaths.Count > 0;

                _configStatusLabel.text = hasExistingConfig
                    ? "状态：已找到现有 LM Studio 配置"
                    : "状态：点击“配置”将打开 LM Studio 添加 MCP 链接";
                _configStatusLabel.style.color = hasExistingConfig
                    ? new Color(0.4f, 1f, 0.4f)
                    : new Color(1f, 0.75f, 0.4f);

                _configPathLabel.text = hasExistingConfig
                    ? "现有配置：" + string.Join(" | ", existingPaths)
                    : "LM Studio 配置路径会因版本而异。“配置”使用 lmstudio://add_mcp，不会创建猜测的路径。";
                SetOpenFolderButtonState(existingPaths.Count > 0 ? existingPaths[0] : null);
                return;
            }

            bool exists = File.Exists(target.ConfigPath);
            bool configured = exists;
            if (exists && target.IsDeepSeek)
            {
                try { configured = MCPClientConfiguration.IsDeepSeekConfigured(File.ReadAllText(target.ConfigPath), GetServerUrl()); }
                catch (IOException) { configured = false; }
                catch (UnauthorizedAccessException) { configured = false; }
            }
            _configStatusLabel.text = configured ? "状态：已写入配置（连接需在客户端验证）" : "状态：需要配置或更新";
            _configStatusLabel.style.color = configured
                ? new Color(0.4f, 1f, 0.4f)
                : new Color(1f, 0.6f, 0.4f);
            _configPathLabel.text = target.ConfigPath;
            SetOpenFolderButtonState(target.ConfigPath);
        }

        private void OpenSelectedConfigFolder()
        {
            if (_targets == null || _targets.Length == 0)
                return;

            var target = _targets[Mathf.Clamp(_selectedTargetIndex, 0, _targets.Length - 1)];
            var path = target.IsLMStudio
                ? GetExistingLMStudioConfigPaths(GetUserHomePath()).FirstOrDefault()
                : target.ConfigPath;
            var directory = GetExistingDirectory(path);
            if (string.IsNullOrEmpty(directory))
            {
                EditorUtility.DisplayDialog("打开配置文件夹", "没有找到可打开的配置文件夹。请先配置 MCP，或确认目标客户端已安装。", "确定");
                return;
            }

            EditorUtility.RevealInFinder(directory);
        }

        private void SetOpenFolderButtonState(string configPath)
        {
            if (_openConfigFolderButton == null)
                return;

            var directory = GetExistingDirectory(configPath);
            _openConfigFolderButton.SetEnabled(!string.IsNullOrEmpty(directory));
            _openConfigFolderButton.tooltip = string.IsNullOrEmpty(directory)
                ? "配置文件夹尚不存在"
                : "打开：" + directory;
        }

        private static string GetExistingDirectory(string configPath)
        {
            if (string.IsNullOrWhiteSpace(configPath))
                return null;

            var directory = Directory.Exists(configPath)
                ? configPath
                : Path.GetDirectoryName(configPath);
            while (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                directory = Path.GetDirectoryName(directory);
            return directory;
        }

        private MCPConfigTarget[] CreateTargets(string homePath)
        {
            var targets = new[]
            {
                new MCPConfigTarget
                {
                    Name = "Claude Code",
                    ConfigPath = Path.Combine(homePath, ".claude.json"),
                    IncludeTypeField = true
                },
                new MCPConfigTarget
                {
                    Name = "Cursor",
                    ConfigPath = Path.Combine(homePath, ".cursor", "mcp.json"),
                },
                new MCPConfigTarget
                {
                    Name = "LM Studio",
                    ConfigPath = GetLMStudioDisplayPath(homePath),
                    IsLMStudio = true,
                },
                new MCPConfigTarget
                {
                    Name = "VS Code",
                    ConfigPath = GetVSCodeConfigPath(homePath),
                    IncludeTypeField = true,
                    RootKey = "servers"
                },
                new MCPConfigTarget
                {
                    Name = "Trae",
                    ConfigPath = Path.Combine(homePath, ".trae", "mcp.json"),
                },
                new MCPConfigTarget
                {
                    Name = "Kiro",
                    ConfigPath = Path.Combine(homePath, ".kiro", "settings", "mcp.json"),
                    IncludeTypeField = true,
                    RootKey = "mcpServers"
                },
                new MCPConfigTarget
                {
                    Name = "Codex",
                    ConfigPath = Path.Combine(homePath, ".codex", "config.toml"),
                    IsToml = true,
                },
                new MCPConfigTarget
                {
                    Name = "Grok",
                    ConfigPath = GetGrokConfigPath(homePath),
                    IsToml = true,
                },
                new MCPConfigTarget
                {
                    Name = MCPClientConfiguration.DeepSeekTargetName,
                    ConfigPath = MCPClientConfiguration.GetDeepSeekConfigPath(homePath, Environment.GetEnvironmentVariable("DSH_HOME")),
                    IsDeepSeek = true,
                },
            };
            for (var i = 0; i < targets.Length; i++)
            {
                targets[i].DefaultConfigPath = targets[i].ConfigPath;
                if (!targets[i].IsLMStudio)
                    targets[i].ConfigPath = EditorPrefs.GetString(GetConfigPathPreferenceKey(targets[i].Name), targets[i].ConfigPath);
            }
            return targets;
        }

        // EditorPrefs is user/machine-local; personal paths never enter a shared module or project asset.
        private static string GetConfigPathPreferenceKey(string targetName)
        {
            return "PMR.UnityMCP.ClientPath." + Hash128.Compute(GetProjectRootPath()) + "." + targetName;
        }

        private void AddConfigPathControls(VisualElement parent, MCPConfigTarget target)
        {
            var field = new TextField("配置文件") { value = target.ConfigPath, isDelayed = true };
            field.tooltip = "指定当前电脑的配置文件路径，支持 ~/。仅在点击配置时写入。";
            field.RegisterValueChangedCallback(evt =>
            {
                try
                {
                    SetConfigPath(MCPClientConfiguration.ExpandUserPath(evt.newValue, GetUserHomePath()));
                }
                catch (Exception ex)
                {
                    field.SetValueWithoutNotify(_targets[_selectedTargetIndex].ConfigPath);
                    EditorUtility.DisplayDialog("配置路径", ex.Message, "确定");
                }
            });
            parent.Add(field);
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.Add(new Button(() =>
            {
                var current = _targets[_selectedTargetIndex];
                var path = EditorUtility.SaveFilePanel("选择 MCP 配置文件", GetExistingDirectory(current.ConfigPath), Path.GetFileName(current.ConfigPath), "");
                if (string.IsNullOrEmpty(path)) return;
                SetConfigPath(path);
                field.SetValueWithoutNotify(path);
            }) { text = "选择文件" });
            row.Add(new Button(() =>
            {
                EditorPrefs.DeleteKey(GetConfigPathPreferenceKey(target.Name));
                _targets[_selectedTargetIndex].ConfigPath = target.DefaultConfigPath;
                field.SetValueWithoutNotify(target.DefaultConfigPath);
                RefreshStatus();
            }) { text = "恢复自动路径" });
            parent.Add(row);
        }

        private void SetConfigPath(string path)
        {
            _targets[_selectedTargetIndex].ConfigPath = path;
            EditorPrefs.SetString(GetConfigPathPreferenceKey(_targets[_selectedTargetIndex].Name), path);
            RefreshStatus();
        }

        private string CreateConfigurationText(MCPConfigTarget target)
        {
            if (target.IsDeepSeek) return MCPClientConfiguration.CreateDeepSeekPatch(GetServerUrl());
            if (target.IsToml) return CreateTomlSection(target);
            return SimpleJsonHelper.Serialize(new Dictionary<string, object>
            {
                [string.IsNullOrEmpty(target.RootKey) ? "mcpServers" : target.RootKey] =
                    new Dictionary<string, object> { ["pmr"] = CreateHttpEntry(target) }
            });
        }

        private void ConfigureMCPForTarget(MCPConfigTarget target)
        {
            try
            {
                WriteMCPConfigurationForTarget(target);

                var message = target.IsLMStudio
                    ? BuildLMStudioConfiguredMessage()
                    : $"MCP 配置已写入：\n{target.ConfigPath}\n\n" +
                      $"请重启 {target.Name} 使配置生效。";

                EditorUtility.DisplayDialog("MCP 配置", message, "确定");
                _rebuildWindow?.Invoke();
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog(
                    "MCP 配置错误",
                    $"配置失败：\n{ex.Message}",
                    "确定");
            }
        }

        private void ConfigureMCPAndSkillsForTarget(MCPConfigTarget target)
        {
            try
            {
                WriteMCPConfigurationForTarget(target);

                var platformId = MapTargetNameToSkillsPlatformId(target.Name);
                if (string.IsNullOrEmpty(platformId))
                {
                    EditorUtility.DisplayDialog(
                        "MCP 配置",
                        $"MCP 配置已写入：\n{target.ConfigPath}\n\n" +
                        "项目技能目前支持 Claude Code、Cursor、Codex、Grok 和 DeepSeek Harness。",
                        "确定");

                    _rebuildWindow?.Invoke();
                    return;
                }

                if (!ConfigureProjectSkillsForPlatform(platformId))
                    return;

                var projectRoot = GetProjectRootPath();
                var manifest = ProjectSkillsManager.LoadManifest(projectRoot);
                var generatedPaths = ProjectSkillsManager.GetGeneratedPathsForPlatform(projectRoot, manifest, platformId);

                EditorUtility.DisplayDialog(
                    "MCP 配置",
                    $"MCP 配置已写入：\n{target.ConfigPath}\n\n" +
                    "项目 MCP 工作流技能已安装：\n" +
                    string.Join("\n", generatedPaths),
                    "确定");

                _rebuildWindow?.Invoke();
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog(
                    "MCP 配置错误",
                    $"配置失败：\n{ex.Message}",
                    "确定");
            }
        }

        private void WriteMCPConfigurationForTarget(MCPConfigTarget target)
        {
            if (target.IsLMStudio)
            {
                ConfigureLMStudioTarget(target);
                return;
            }

            if (target.IsDeepSeek)
            {
                MCPClientConfiguration.WriteDeepSeekConfiguration(target.ConfigPath, GetServerUrl());
                return;
            }

            var dir = Path.GetDirectoryName(target.ConfigPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            if (target.IsToml)
                ConfigureTomlTarget(target);
            else
                ConfigureJsonTarget(target);
        }

        private bool ConfigureProjectSkillsForPlatform(string platformId)
        {
            var projectRoot = GetProjectRootPath();
            var manifest = ProjectSkillsManager.LoadManifest(projectRoot);
            var selectedPlatforms = new HashSet<string>(manifest.platforms, StringComparer.OrdinalIgnoreCase)
            {
                platformId
            };

            var conflictPaths = ProjectSkillsManager.GetPlatformConflictPaths(projectRoot, selectedPlatforms);
            if (conflictPaths.Length > 0)
            {
                var overwrite = EditorUtility.DisplayDialog(
                    "项目技能配置",
                    "发现现有的非 PMR 管理项目指令文件：\n\n" +
                    string.Join("\n", conflictPaths) +
                    "\n\n是否使用 PMR 管理的文件覆盖它们？",
                    "覆盖",
                    "取消");

                if (!overwrite)
                    return false;
            }

            ProjectSkillsManager.ApplyConfiguration(projectRoot, selectedPlatforms, manifest.optionalSkills);
            return true;
        }

        private void ConfigureJsonTarget(MCPConfigTarget target)
        {
            var rootKey = string.IsNullOrEmpty(target.RootKey) ? "mcpServers" : target.RootKey;
            var serverName = "pmr";
            var entry = CreateHttpEntry(target);
            Dictionary<string, object> root;

            if (File.Exists(target.ConfigPath))
            {
                var existingJson = File.ReadAllText(target.ConfigPath);
                var parsed = SimpleJsonHelper.Deserialize(existingJson) as Dictionary<string, object>;

                if (parsed != null && parsed.ContainsKey(rootKey))
                {
                    root = parsed;
                    var servers = root[rootKey] as Dictionary<string, object>;
                    if (servers != null)
                        servers[serverName] = entry;
                    else
                        root[rootKey] = new Dictionary<string, object> { [serverName] = entry };
                }
                else
                {
                    root = parsed ?? new Dictionary<string, object>();
                    root[rootKey] = new Dictionary<string, object> { [serverName] = entry };
                }
            }
            else
            {
                root = new Dictionary<string, object>
                {
                    [rootKey] = new Dictionary<string, object> { [serverName] = entry }
                };
            }

            File.WriteAllText(target.ConfigPath, SimpleJsonHelper.Serialize(root));
        }

        private void ConfigureTomlTarget(MCPConfigTarget target)
        {
            var sectionHeader = "[mcp_servers.pmr]";
            var tomlSection = CreateTomlSection(target);
            var content = File.Exists(target.ConfigPath) ? File.ReadAllText(target.ConfigPath) : string.Empty;

            if (content.Contains(sectionHeader))
            {
                var startIdx = content.IndexOf(sectionHeader, StringComparison.Ordinal);
                var afterHeader = startIdx + sectionHeader.Length;
                var nextSection = content.IndexOf("\n[", afterHeader, StringComparison.Ordinal);
                var endIdx = nextSection >= 0 ? nextSection : content.Length;
                content = content.Substring(0, startIdx) + tomlSection + content.Substring(endIdx);
            }
            else
            {
                if (content.Length > 0 && !content.EndsWith("\n"))
                    content += "\n";
                content += "\n" + tomlSection;
            }

            File.WriteAllText(target.ConfigPath, content);
        }

        private void ConfigureLMStudioTarget(MCPConfigTarget target)
        {
            OpenLMStudioAddMCPLink(target);

            foreach (var configPath in GetExistingLMStudioConfigPaths(GetUserHomePath()))
            {
                var fileTarget = target;
                fileTarget.ConfigPath = configPath;
                ConfigureJsonTarget(fileTarget);
            }
        }

        private void OpenLMStudioAddMCPLink(MCPConfigTarget target)
        {
            var config = SimpleJsonHelper.Serialize(CreateHttpEntry(target));
            var encodedConfig = Uri.EscapeDataString(Convert.ToBase64String(Encoding.UTF8.GetBytes(config)));
            Application.OpenURL($"lmstudio://add_mcp?name=pmr&config={encodedConfig}");
        }

        private string BuildLMStudioConfiguredMessage()
        {
            var existingPaths = GetExistingLMStudioConfigPaths(GetUserHomePath());
            var message = "已打开 LM Studio 的 PMR 添加 MCP 链接。\n\n";

            if (existingPaths.Count > 0)
            {
                message += "同时更新了现有的 LM Studio 配置文件：\n" +
                           string.Join("\n", existingPaths) +
                           "\n\n如未生效，请重启 LM Studio 或重新加载 MCP 集成。";
            }
            else
            {
                message += "未找到现有的 LM Studio mcp.json 文件，因此 PMR 没有创建猜测的路径。\n\n" +
                           "如果 LM Studio 未自动打开，请进入 LM Studio > Program > Install > Edit mcp.json，并在那里添加 PMR。";
            }

            return message;
        }

        private Dictionary<string, object> CreateHttpEntry(MCPConfigTarget target)
        {
            var entry = new Dictionary<string, object>
            {
                ["url"] = GetServerUrl()
            };

            if (target.IncludeTypeField)
                entry["type"] = "http";

            return entry;
        }

        private string CreateTomlSection(MCPConfigTarget target)
        {
            if (!target.IsToml)
                return string.Empty;

            return $"[mcp_servers.pmr]\nurl = \"{GetServerUrl()}\"\n";
        }

        private string GetServerUrl()
        {
            var port = _server != null && _server.IsRunning
                ? _server.Port
                : _settings.MCPServerPort;
            return $"http://127.0.0.1:{port}/";
        }

        private static string GetProjectRootPath()
        {
            return Path.GetDirectoryName(Application.dataPath) ?? Application.dataPath;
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

        private static string GetUserHomePath()
        {
            var homePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(homePath))
                return homePath;

            var homeDrive = Environment.GetEnvironmentVariable("HOMEDRIVE");
            var homeDir = Environment.GetEnvironmentVariable("HOMEPATH");
            if (!string.IsNullOrEmpty(homeDrive) && !string.IsNullOrEmpty(homeDir))
                return homeDrive + homeDir;

            return Environment.GetFolderPath(Environment.SpecialFolder.Personal);
        }

        private static string GetLMStudioDisplayPath(string homePath)
        {
            var existingPaths = GetExistingLMStudioConfigPaths(homePath);
            if (existingPaths.Count > 0)
                return string.Join(" | ", existingPaths);

            return "LM Studio 添加 MCP 链接（备用：Program > Install > Edit mcp.json）";
        }

        private static List<string> GetExistingLMStudioConfigPaths(string homePath)
        {
            return GetLMStudioCandidateConfigPaths(homePath)
                .Where(File.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static IEnumerable<string> GetLMStudioCandidateConfigPaths(string homePath)
        {
            if (Application.platform == RuntimePlatform.WindowsEditor)
            {
                yield return Path.Combine(homePath, ".cache", "lm-studio", "mcp.json");
                yield return Path.Combine(homePath, ".lmstudio", "mcp.json");
                yield break;
            }

            yield return Path.Combine(homePath, ".lmstudio", "mcp.json");
            yield return Path.Combine(homePath, ".cache", "lm-studio", "mcp.json");
        }

        private static string GetGrokConfigPath(string homePath)
        {
            var grokHome = Environment.GetEnvironmentVariable("GROK_HOME");
            if (!string.IsNullOrWhiteSpace(grokHome))
                return Path.Combine(grokHome.Trim(), "config.toml");

            return Path.Combine(homePath, ".grok", "config.toml");
        }

        private static string GetVSCodeConfigPath(string homePath)
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor:
                    var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    if (!string.IsNullOrEmpty(appData))
                        return Path.Combine(appData, "Code", "User", "mcp.json");
                    break;

                case RuntimePlatform.OSXEditor:
                    var macPrimaryPath = Path.Combine(homePath, "Library", "Application Support", "Code", "User", "mcp.json");
                    var macPrimaryDirectory = Path.GetDirectoryName(macPrimaryPath);
                    if (File.Exists(macPrimaryPath) ||
                        (!string.IsNullOrEmpty(macPrimaryDirectory) && Directory.Exists(macPrimaryDirectory)))
                    {
                        return macPrimaryPath;
                    }

                    return Path.Combine(homePath, ".vscode", "mcp.json");

                case RuntimePlatform.LinuxEditor:
                    return Path.Combine(homePath, ".config", "Code", "User", "mcp.json");
            }

            return Path.Combine(homePath, ".vscode", "mcp.json");
        }

        private struct MCPConfigTarget
        {
            public string Name;
            public string ConfigPath;
            public string DefaultConfigPath;
            public string RootKey;
            public bool IsToml;
            public bool IncludeTypeField;
            public bool IsLMStudio;
            public bool IsDeepSeek;
        }
    }
}
