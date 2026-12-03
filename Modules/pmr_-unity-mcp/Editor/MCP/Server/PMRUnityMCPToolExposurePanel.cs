// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using PMR.UnityMCP.Editor.Settings;
using PMR.UnityMCP.Editor.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal sealed class PMRUnityMCPToolExposurePanel
    {
        private readonly ISettingsController _settings;
        private readonly Action _refreshStatus;

        public PMRUnityMCPToolExposurePanel(ISettingsController settings, Action refreshStatus)
        {
            _settings = settings;
            _refreshStatus = refreshStatus;
        }

        public void AddTo(VisualElement parent)
        {
            var toolProfileChoices = new List<string> { "core", "full" };
            var currentProfile = MCPToolExportPolicy.ToSettingValue(MCPToolExportPolicy.Parse(_settings.MCPToolExportProfile));
            var toolProfileField = new PopupField<string>(
                "工具暴露",
                toolProfileChoices,
                Mathf.Max(0, toolProfileChoices.IndexOf(currentProfile)));
            toolProfileField.SetValueWithoutNotify(currentProfile);
            toolProfileField.RegisterValueChangedCallback(evt =>
            {
                _settings.MCPToolExportProfile = evt.newValue;
                _refreshStatus?.Invoke();
            });
            toolProfileField.style.marginBottom = 4;
            parent.Add(toolProfileField);

            var hint = new Label();
            hint.style.fontSize = 10;
            hint.style.color = new Color(0.65f, 0.65f, 0.65f);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginBottom = 10;
            parent.Add(hint);

            void RefreshSummary()
            {
                string profile = MCPToolExportPolicy.ToSettingValue(MCPToolExportPolicy.Parse(_settings.MCPToolExportProfile));
                toolProfileField.SetValueWithoutNotify(profile);
                var definitions = ToolSchemaBuilder.BuildAll();
                var names = new List<string>();
                foreach (var definition in definitions) names.Add(definition.function.name);
                var entries = MCPToolExposureModel.Build(definitions);
                var selection = MCPToolExposureModel.GetSelection(_settings, profile, names);
                hint.text = $"当前暴露 {MCPToolExposureModel.SelectedToolCount(entries, selection)} 个 MCP 工具，共 {selection.Count} 项操作。展开分组可单独配置 action。";
            }

            hint.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                _settings.OnSettingsChanged += RefreshSummary;
                RefreshSummary();
            });
            hint.RegisterCallback<DetachFromPanelEvent>(_ => _settings.OnSettingsChanged -= RefreshSummary);
            RefreshSummary();

            var configure = new Button(PMRToolExposureWindow.ShowWindow) { text = "配置工具与 action" };
            configure.style.marginBottom = 8;
            parent.Add(configure);
        }
    }
}
