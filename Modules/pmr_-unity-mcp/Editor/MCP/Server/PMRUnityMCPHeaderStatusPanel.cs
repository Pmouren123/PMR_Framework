// Copyright (C) PMR. Licensed under MIT.

using PMR.UnityMCP.Editor.Services;
using PMR.UnityMCP.Editor.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal sealed class PMRUnityMCPHeaderStatusPanel
    {
        private readonly ISettingsController _settings;
        private readonly MCPServerService _server;
        private Label _statusLabel;
        private Label _versionLabel;
        private HelpBox _errorBox;

        public PMRUnityMCPHeaderStatusPanel(ISettingsController settings, MCPServerService server)
        {
            _settings = settings;
            _server = server;
        }

        public void AddTo(VisualElement parent)
        {
            var titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.alignItems = Align.Center;
            titleRow.style.marginBottom = 8;
            parent.Add(titleRow);

            var title = new Label("MCP 服务器");
            title.style.fontSize = 16;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = Color.white;
            title.style.flexGrow = 1;
            titleRow.Add(title);

            _versionLabel = new Label();
            _versionLabel.style.fontSize = 11;
            _versionLabel.style.color = new Color(0.7f, 0.7f, 0.7f);
            _versionLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            titleRow.Add(_versionLabel);

            _statusLabel = new Label();
            _statusLabel.style.fontSize = 13;
            _statusLabel.style.marginBottom = 6;
            parent.Add(_statusLabel);

            _errorBox = new HelpBox("", HelpBoxMessageType.Warning);
            _errorBox.style.marginBottom = 10;
            _errorBox.style.display = DisplayStyle.None;
            parent.Add(_errorBox);

            Refresh();
        }

        public void Refresh()
        {
            RefreshVersion();
            RefreshStatus();
        }

        public void RefreshVersion()
        {
            if (_versionLabel != null)
                _versionLabel.text = $"v{PMRUnityMCPUpdateChecker.CurrentState.CurrentVersion ?? PackageVersionUtility.CurrentVersion}";
        }

        public void RefreshStatus()
        {
            if (_statusLabel == null)
                return;

            if (_server?.IsRunning == true)
            {
                HideErrorBox();
                _statusLabel.text = $"运行中：http://127.0.0.1:{_server.Port}/（{_settings.MCPToolExportProfile ?? "core"}）";
                _statusLabel.style.color = new Color(0.4f, 1f, 0.4f);
            }
            else
            {
                _statusLabel.text = "已停止";
                _statusLabel.style.color = new Color(0.6f, 0.6f, 0.6f);
                ShowStartError(_server?.LastStartError, _server?.Port ?? _settings.MCPServerPort);
            }
        }

        private void ShowStartError(string error, int port)
        {
            if (_errorBox == null)
                return;

            if (string.IsNullOrEmpty(error))
            {
                HideErrorBox();
                return;
            }

            _errorBox.text = MCPPortUtility.LooksLikePortOccupied(error)
                ? MCPPortUtility.BuildOccupiedWarningZh(port)
                : "启动失败：" + error;
            _errorBox.messageType = HelpBoxMessageType.Warning;
            _errorBox.style.display = DisplayStyle.Flex;
        }

        private void HideErrorBox()
        {
            if (_errorBox != null)
                _errorBox.style.display = DisplayStyle.None;
        }
    }
}
