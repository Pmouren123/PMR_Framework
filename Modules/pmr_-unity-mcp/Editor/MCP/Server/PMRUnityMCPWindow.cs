// Copyright (C) PMR. Licensed under MIT.

using PMR.UnityMCP.Editor.DI;
using PMR.UnityMCP.Editor.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal class PMRUnityMCPWindow : EditorWindow
    {
        private ISettingsController _settingsController;
        private MCPServerService _mcpServer;
        private PMRUnityMCPHeaderStatusPanel _headerStatusPanel;
        private PMRUnityMCPServerControlsPanel _serverControlsPanel;
        private PMRUnityMCPUpdatePanel _updatePanel;
        private PMRUnityMCPRecentActivityPanel _activityPanel;

        [MenuItem(MCPEditorMenu.Server, false, 0)]
        public static void ShowWindow()
        {
            var window = GetWindow<PMRUnityMCPWindow>("MCP 服务器");
            window.minSize = new Vector2(360, 400);
            window.Show();
        }

        public void CreateGUI()
        {
            _settingsController = RootScopeServices.Services?.GetService(typeof(ISettingsController))
                as ISettingsController;
            _mcpServer = RootScopeServices.Services?.GetService(typeof(MCPServerService))
                as MCPServerService;

            if (_settingsController == null || _mcpServer == null)
            {
                rootVisualElement.Add(new Label("服务初始化失败。"));
                return;
            }

            PMRUnityMCPUpdateChecker.StateChanged -= OnUpdateStateChanged;
            PMRUnityMCPUpdateChecker.StateChanged += OnUpdateStateChanged;

            _mcpServer.InteractionLog.OnEntryAdded -= OnLogEntryAdded;
            _mcpServer.InteractionLog.OnEntryAdded += OnLogEntryAdded;
            _mcpServer.StatusChanged -= OnServerStatusChanged;
            _mcpServer.StatusChanged += OnServerStatusChanged;

            BuildUI();
            PMRUnityMCPUpdateChecker.MaybeCheckForUpdatesInBackground();
        }

        private void OnDestroy()
        {
            if (_mcpServer != null)
            {
                if (_mcpServer.InteractionLog != null)
                    _mcpServer.InteractionLog.OnEntryAdded -= OnLogEntryAdded;
                _mcpServer.StatusChanged -= OnServerStatusChanged;
            }

            PMRUnityMCPUpdateChecker.StateChanged -= OnUpdateStateChanged;
            DisposePanels();
        }

        private void BuildUI()
        {
            DisposePanels();

            rootVisualElement.Clear();
            rootVisualElement.style.flexGrow = 1;
            rootVisualElement.style.backgroundColor = new Color(0.18f, 0.18f, 0.18f);

            var mainContainer = new VisualElement();
            mainContainer.style.flexGrow = 1;
            mainContainer.style.paddingLeft = 10;
            mainContainer.style.paddingRight = 10;
            mainContainer.style.paddingTop = 10;
            mainContainer.style.paddingBottom = 10;
            rootVisualElement.Add(mainContainer);

            _headerStatusPanel = new PMRUnityMCPHeaderStatusPanel(_settingsController, _mcpServer);
            _headerStatusPanel.AddTo(mainContainer);

            _updatePanel = new PMRUnityMCPUpdatePanel();
            _updatePanel.AddTo(mainContainer);

            _serverControlsPanel = new PMRUnityMCPServerControlsPanel(
                    _settingsController,
                    _mcpServer,
                    RefreshServerStatus);
            _serverControlsPanel.AddTo(mainContainer);

            new PMRUnityMCPToolExposurePanel(
                    _settingsController,
                    () => _headerStatusPanel?.RefreshStatus())
                .AddTo(mainContainer);

            new PMRUnityMCPClientConfigPanel(
                    _settingsController,
                    _mcpServer,
                    BuildUI)
                .AddTo(mainContainer);

            _activityPanel = new PMRUnityMCPRecentActivityPanel(_mcpServer);
            _activityPanel.AddTo(mainContainer);
        }

        private void DisposePanels()
        {
            _activityPanel?.Dispose();
            _activityPanel = null;
        }

        private void OnUpdateStateChanged()
        {
            EditorApplication.delayCall += () =>
            {
                _headerStatusPanel?.RefreshVersion();
                _updatePanel?.Refresh();
            };
        }

        private void OnLogEntryAdded(MCPLogEntry entry)
        {
            _activityPanel?.OnEntryAdded(entry);
        }

        private void OnServerStatusChanged()
        {
            RefreshServerStatus();
        }

        private void RefreshServerStatus()
        {
            _headerStatusPanel?.RefreshStatus();
            _serverControlsPanel?.Refresh();
        }
    }
}
