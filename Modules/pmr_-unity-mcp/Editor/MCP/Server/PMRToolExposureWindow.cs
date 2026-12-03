// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using PMR.UnityMCP.Editor.DI;
using PMR.UnityMCP.Editor.Settings;
using PMR.UnityMCP.Editor.Tools;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal class PMRToolExposureWindow : EditorWindow
    {
        private static readonly List<string> ProfileChoices = new List<string> { "core", "full" };

        private ISettingsController _settingsController;
        private MCPServerService _mcpServer;
        private PopupField<string> _editProfileField;
        private Label _statusLabel;
        private Label _descriptionLabel;
        private ScrollView _toolScrollView;
        private List<string> _allToolNames = new List<string>();
        private List<MCPToolExposureModel.Entry> _entries = new List<MCPToolExposureModel.Entry>();
        private readonly Dictionary<string, Toggle> _groupToggles = new Dictionary<string, Toggle>();
        private readonly Dictionary<string, Foldout> _groupFoldouts = new Dictionary<string, Foldout>();
        private readonly HashSet<string> _expandedGroups = new HashSet<string>();
        private Button _saveButton;
        private bool _saveAsDefault;
        private string _searchQuery = string.Empty;
        private readonly Dictionary<string, Toggle> _toolToggles = new Dictionary<string, Toggle>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _editingTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _editingProfile = "core";

        [MenuItem(MCPEditorMenu.ToolExposure, false, 3)]
        public static void ShowWindow()
        {
            var window = GetWindow<PMRToolExposureWindow>("工具暴露");
            window.minSize = new Vector2(560, 600);
            window.Show();
        }

        public void CreateGUI()
        {
            _settingsController = RootScopeServices.Services?.GetService(typeof(ISettingsController))
                as ISettingsController;
            _mcpServer = RootScopeServices.Services?.GetService(typeof(MCPServerService))
                as MCPServerService;

            if (_settingsController == null)
            {
                rootVisualElement.Add(new Label("服务初始化失败。"));
                return;
            }

            _settingsController.OnSettingsChanged += RefreshStatus;
            BuildUI();
        }

        private void OnDestroy()
        {
            if (_settingsController != null)
                _settingsController.OnSettingsChanged -= RefreshStatus;
        }

        private void BuildUI()
        {
            rootVisualElement.Clear();
            rootVisualElement.style.flexGrow = 1;
            rootVisualElement.style.backgroundColor = new Color(0.18f, 0.18f, 0.18f);
            rootVisualElement.style.paddingLeft = 10;
            rootVisualElement.style.paddingRight = 10;
            rootVisualElement.style.paddingTop = 10;
            rootVisualElement.style.paddingBottom = 10;

            var title = new Label("工具暴露");
            title.style.fontSize = 17;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = Color.white;
            title.style.marginBottom = 4;
            rootVisualElement.Add(title);

            var hint = new Label("按 MCP 实际工具分组配置。勾选整组，或展开选择其中的 action；修改后点击“保存”。请在服务器窗口切换活动配置。");
            hint.style.fontSize = 11;
            hint.style.color = new Color(0.65f, 0.65f, 0.65f);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginBottom = 10;
            rootVisualElement.Add(hint);

            LoadAllTools();

            var activeProfile = GetActiveProfile();
            _editingProfile = ProfileChoices.Contains(_editingProfile) ? _editingProfile : activeProfile;
            _editProfileField = new PopupField<string>("编辑工具列表", ProfileChoices, ProfileChoices.IndexOf(_editingProfile));
            _editProfileField.style.marginBottom = 8;
            _editProfileField.RegisterValueChangedCallback(evt =>
            {
                _editingProfile = evt.newValue;
                LoadEditingTools();
                RebuildToolList();
                RefreshStatus();
            });
            rootVisualElement.Add(_editProfileField);

            var buttonRow = new VisualElement();
            buttonRow.style.flexDirection = FlexDirection.Row;
            buttonRow.style.marginBottom = 10;

            var selectAllButton = CreateActionButton("全选", SelectAllTools, 64, new Color(0.24f, 0.42f, 0.58f));
            buttonRow.Add(selectAllButton);

            var clearButton = CreateActionButton("清空", ClearTools, 64, new Color(0.46f, 0.36f, 0.24f));
            clearButton.style.marginLeft = 6;
            buttonRow.Add(clearButton);

            var defaultButton = CreateActionButton("使用默认", UseDefaultTools, 80, new Color(0.34f, 0.34f, 0.34f));
            defaultButton.style.marginLeft = 6;
            buttonRow.Add(defaultButton);

            _saveButton = CreateActionButton("保存", SaveEditingTools, 64, new Color(0.2f, 0.5f, 0.3f));
            _saveButton.style.marginLeft = 6;
            buttonRow.Add(_saveButton);

            rootVisualElement.Add(buttonRow);

            _statusLabel = new Label();
            _statusLabel.style.fontSize = 11;
            _statusLabel.style.whiteSpace = WhiteSpace.Normal;
            _statusLabel.style.marginBottom = 6;
            rootVisualElement.Add(_statusLabel);

            _descriptionLabel = new Label();
            _descriptionLabel.style.fontSize = 11;
            _descriptionLabel.style.color = new Color(0.68f, 0.68f, 0.68f);
            _descriptionLabel.style.whiteSpace = WhiteSpace.Normal;
            rootVisualElement.Add(_descriptionLabel);

            var search = new ToolbarSearchField();
            search.SetValueWithoutNotify(_searchQuery);
            search.tooltip = "搜索工具名或 action";
            search.style.marginTop = 8;
            search.style.marginBottom = 8;
            search.RegisterValueChangedCallback(evt =>
            {
                _searchQuery = evt.newValue ?? string.Empty;
                RebuildToolList();
            });
            rootVisualElement.Add(search);

            _toolScrollView = new ScrollView(ScrollViewMode.Vertical);
            _toolScrollView.style.flexGrow = 1;
            _toolScrollView.style.backgroundColor = new Color(0.14f, 0.14f, 0.14f);
            _toolScrollView.style.borderTopLeftRadius = 4;
            _toolScrollView.style.borderTopRightRadius = 4;
            _toolScrollView.style.borderBottomLeftRadius = 4;
            _toolScrollView.style.borderBottomRightRadius = 4;
            _toolScrollView.style.paddingLeft = 6;
            _toolScrollView.style.paddingRight = 6;
            _toolScrollView.style.paddingTop = 5;
            _toolScrollView.style.paddingBottom = 5;
            rootVisualElement.Add(_toolScrollView);

            LoadEditingTools();
            RebuildToolList();
            RefreshStatus();
        }

        private Button CreateActionButton(string text, Action action, int width, Color color)
        {
            var button = new Button(action);
            button.text = text;
            button.style.height = 26;
            button.style.width = width;
            button.style.backgroundColor = color;
            button.style.color = Color.white;
            return button;
        }

        private void LoadAllTools()
        {
            var operations = ToolSchemaBuilder.BuildAll();
            _allToolNames = operations.Select(operation => operation.function.name)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            _entries = MCPToolExposureModel.Build(operations);
        }

        private void LoadEditingTools()
        {
            _editingTools = MCPToolExposureModel.GetSelection(_settingsController, _editingProfile, _allToolNames);
            _saveAsDefault = !IsEditingProfileConfigured();
        }

        private bool IsEditingProfileConfigured()
        {
            return string.Equals(_editingProfile, "full", StringComparison.OrdinalIgnoreCase)
                ? _settingsController.MCPFullToolsConfigured
                : _settingsController.MCPCoreToolsConfigured;
        }

        private string GetActiveProfile()
        {
            var currentProfile = MCPToolExportPolicy.ToSettingValue(
                MCPToolExportPolicy.Parse(_settingsController.MCPToolExportProfile));
            return ProfileChoices.Contains(currentProfile) ? currentProfile : "core";
        }

        private void RebuildToolList()
        {
            if (_toolScrollView == null) return;
            _toolScrollView.contentContainer.Clear();
            _toolToggles.Clear();
            _groupToggles.Clear();
            _groupFoldouts.Clear();

            foreach (var entry in _entries)
            {
                if (!MatchesSearch(entry.Name) && !entry.Operations.Any(operation => MatchesSearch(operation.function.name)))
                    continue;
                _toolScrollView.Add(entry.IsGroup ? CreateGroupSection(entry) : CreateStandaloneRow(entry));
            }
            if (_toolScrollView.contentContainer.childCount == 0)
                _toolScrollView.Add(new Label("没有匹配的工具或 action。"));
            RefreshGroupStates();
        }

        private bool MatchesSearch(string name)
            => string.IsNullOrWhiteSpace(_searchQuery) || name.IndexOf(_searchQuery.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

        private VisualElement CreateGroupSection(MCPToolExposureModel.Entry entry)
        {
            var section = new VisualElement();
            section.style.flexDirection = FlexDirection.Row;
            section.style.marginBottom = 6;
            section.style.paddingTop = 4;
            section.style.paddingBottom = 4;
            section.style.backgroundColor = new Color(0.18f, 0.18f, 0.18f);

            var groupToggle = new Toggle { tooltip = "启用或停用此工具的全部 action；横线表示仅选择了部分 action。" };
            groupToggle.style.marginTop = 2;
            groupToggle.style.marginLeft = 4;
            groupToggle.style.marginRight = 4;
            groupToggle.RegisterValueChangedCallback(evt =>
            {
                entry.SetSelected(_editingTools, evt.newValue);
                _saveAsDefault = false;
                RefreshSelection();
            });
            _groupToggles[entry.Name] = groupToggle;
            section.Add(groupToggle);

            var foldout = new Foldout
            {
                value = _expandedGroups.Contains(entry.Name) || !string.IsNullOrWhiteSpace(_searchQuery)
            };
            foldout.style.flexGrow = 1;
            foldout.RegisterValueChangedCallback(evt =>
            {
                // Child action toggles also bubble ChangeEvent<bool> through Foldout.
                if (evt.target != foldout) return;
                if (evt.newValue) _expandedGroups.Add(entry.Name);
                else _expandedGroups.Remove(entry.Name);
            });
            _groupFoldouts[entry.Name] = foldout;
            section.Add(foldout);

            foreach (var operation in entry.Operations)
            {
                string name = operation.function.name;
                var toggle = CreateOperationToggle(name, operation.function.description);
                toggle.style.marginLeft = 16;
                foldout.Add(toggle);
            }
            return section;
        }

        private VisualElement CreateStandaloneRow(MCPToolExposureModel.Entry entry)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginTop = 4;
            row.style.marginBottom = 4;
            var toggle = CreateOperationToggle(entry.Name, entry.Operations[0].function.description);
            toggle.style.flexGrow = 1;
            row.Add(toggle);
            var badge = new Label("独立工具");
            badge.style.fontSize = 10;
            badge.style.color = new Color(0.6f, 0.6f, 0.6f);
            badge.style.marginRight = 8;
            row.Add(badge);
            return row;
        }

        private Toggle CreateOperationToggle(string name, string description)
        {
            var toggle = new Toggle(name) { tooltip = description };
            toggle.SetValueWithoutNotify(_editingTools.Contains(name));
            toggle.style.marginBottom = 2;
            toggle.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue) _editingTools.Add(name);
                else _editingTools.Remove(name);
                _saveAsDefault = false;
                RefreshGroupStates();
                RefreshStatus();
            });
            _toolToggles[name] = toggle;
            return toggle;
        }

        private void RefreshGroupStates()
        {
            foreach (var entry in _entries)
            {
                if (!_groupToggles.TryGetValue(entry.Name, out var toggle)) continue;
                int selected = entry.SelectedCount(_editingTools);
                toggle.SetValueWithoutNotify(selected == entry.Operations.Count);
                toggle.showMixedValue = selected > 0 && selected < entry.Operations.Count;
                _groupFoldouts[entry.Name].text = $"{entry.Name}    {selected}/{entry.Operations.Count} action";
            }
        }

        private void RefreshSelection()
        {
            foreach (var toggle in _toolToggles)
                toggle.Value.SetValueWithoutNotify(_editingTools.Contains(toggle.Key));
            RefreshGroupStates();
            RefreshStatus();
        }

        private void SetAllToolToggles(bool enabled)
        {
            if (enabled) _editingTools = new HashSet<string>(_allToolNames, StringComparer.OrdinalIgnoreCase);
            else _editingTools.Clear();
            _saveAsDefault = false;
            RefreshSelection();
        }

        private void SelectAllTools()
        {
            SetAllToolToggles(true);
        }

        private void ClearTools()
        {
            SetAllToolToggles(false);
        }

        private void UseDefaultTools()
        {
            var defaults = string.Equals(_editingProfile, "full", StringComparison.OrdinalIgnoreCase)
                ? _allToolNames
                : _allToolNames.Where(name => MCPToolExportPolicy.DefaultCoreTools.Contains(name));
            _editingTools = new HashSet<string>(defaults, StringComparer.OrdinalIgnoreCase);
            _saveAsDefault = true;
            RefreshSelection();
        }

        private void SaveEditingTools()
        {
            var selected = _editingTools
                .Where(tool => _allToolNames.Contains(tool, StringComparer.OrdinalIgnoreCase))
                .OrderBy(tool => tool, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (_saveAsDefault) selected = null;

            if (string.Equals(_editingProfile, "full", StringComparison.OrdinalIgnoreCase))
                _settingsController.MCPFullTools = selected;
            else
                _settingsController.MCPCoreTools = selected;

            RefreshStatus();
        }

        private void RefreshStatus()
        {
            if (_settingsController == null)
                return;

            var activeProfile = GetActiveProfile();
            if (_editProfileField != null)
                _editProfileField.SetValueWithoutNotify(_editingProfile);

            var selectedCount = MCPToolExposureModel.SelectedToolCount(_entries, _editingTools);
            var source = _saveAsDefault ? "默认" : "自定义";
            var saved = MCPToolExposureModel.GetSelection(_settingsController, _editingProfile, _allToolNames);
            bool dirty = !_editingTools.SetEquals(saved) || _saveAsDefault == IsEditingProfileConfigured();
            string pending = dirty ? " · 未保存" : string.Empty;
            _saveButton?.SetEnabled(dirty);

            if (_statusLabel != null)
            {
                var serverState = _mcpServer != null && _mcpServer.IsRunning
                    ? $"服务器运行中，地址：http://127.0.0.1:{_mcpServer.Port}/"
                    : "服务器已停止";
                _statusLabel.text = $"活动配置：{activeProfile} | 编辑 {_editingProfile}：{selectedCount}/{_entries.Count} 个工具，{_editingTools.Count}/{_allToolNames.Count} 项操作（{source}{pending}） | {serverState}";
                _statusLabel.style.color = activeProfile == "core"
                    ? new Color(0.55f, 0.85f, 0.55f)
                    : new Color(0.55f, 0.75f, 1f);
            }

            if (_descriptionLabel != null)
            {
                _descriptionLabel.text = string.Equals(_editingProfile, "core", StringComparison.OrdinalIgnoreCase)
                    ? "core 默认只启用常用操作。整组开关控制全部 action，横线表示部分启用；“使用默认”也需保存后生效。"
                    : "full 默认启用全部操作。每个分组对应一个 MCP 工具；清空组内 action 后，该工具将不再暴露。";
            }
        }

    }
}
