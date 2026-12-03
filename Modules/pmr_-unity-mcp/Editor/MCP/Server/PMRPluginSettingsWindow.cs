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
    internal class PMRPluginSettingsWindow : EditorWindow
    {
        private ISettingsController _settingsController;
        private Toggle _debugLoggingToggle;
        private Label _debugStatusLabel;

        [MenuItem(MCPEditorMenu.Settings, false, 1)]
        public static void ShowWindow()
        {
            var window = GetWindow<PMRPluginSettingsWindow>("MCP 设置");
            window.minSize = new Vector2(360, 320);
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

            var title = new Label("MCP 设置");
            title.style.fontSize = 17;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = Color.white;
            title.style.marginBottom = 4;
            rootVisualElement.Add(title);

            var hint = new Label("PMR Unity MCP 插件的项目级设置。安全检查和调试日志按项目保存。");
            hint.style.fontSize = 11;
            hint.style.color = new Color(0.65f, 0.65f, 0.65f);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginBottom = 10;
            rootVisualElement.Add(hint);

            var safetySection = CreateSection();
            safetySection.style.marginBottom = 8;
            PMRUnityMCPSafetyPanel.AddTo(safetySection, _settingsController);
            rootVisualElement.Add(safetySection);

            var debugSection = CreateSection();
            debugSection.Add(CreateSectionHeader("调试"));

            _debugLoggingToggle = new Toggle("启用调试日志");
            _debugLoggingToggle.SetValueWithoutNotify(_settingsController.PluginDebugLoggingEnabled);
            _debugLoggingToggle.style.marginBottom = 5;
            _debugLoggingToggle.RegisterValueChangedCallback(evt =>
            {
                _settingsController.PluginDebugLoggingEnabled = evt.newValue;
                RefreshStatus();
            });
            debugSection.Add(_debugLoggingToggle);

            _debugStatusLabel = CreateHint(string.Empty);
            debugSection.Add(_debugStatusLabel);

            rootVisualElement.Add(debugSection);
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            if (_settingsController == null)
                return;

            var enabled = _settingsController.PluginDebugLoggingEnabled;
            if (_debugLoggingToggle != null)
                _debugLoggingToggle.SetValueWithoutNotify(enabled);

            if (_debugStatusLabel != null)
            {
                _debugStatusLabel.text = enabled
                    ? "已启用调试日志。插件生命周期、MCP 请求、传输过程和工具执行跟踪信息会写入 Unity 控制台。"
                    : "已禁用调试日志。警告和错误仍会写入 Unity 控制台。";
                _debugStatusLabel.style.color = enabled
                    ? new Color(0.55f, 0.85f, 0.55f)
                    : new Color(0.65f, 0.65f, 0.65f);
            }
        }

        private static VisualElement CreateSection()
        {
            var section = new VisualElement();
            section.style.backgroundColor = new Color(0.14f, 0.14f, 0.14f);
            section.style.borderTopLeftRadius = 4;
            section.style.borderTopRightRadius = 4;
            section.style.borderBottomLeftRadius = 4;
            section.style.borderBottomRightRadius = 4;
            section.style.paddingLeft = 8;
            section.style.paddingRight = 8;
            section.style.paddingTop = 8;
            section.style.paddingBottom = 8;
            return section;
        }

        private static Label CreateSectionHeader(string text)
        {
            var label = new Label(text);
            label.style.fontSize = 12;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.color = new Color(0.78f, 0.78f, 0.78f);
            label.style.marginBottom = 6;
            return label;
        }

        private static Label CreateHint(string text)
        {
            var label = new Label(text);
            label.style.fontSize = 11;
            label.style.color = new Color(0.65f, 0.65f, 0.65f);
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }
    }
}
