// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PMR.UnityMCP.Editor.Settings;
using UnityEditor;
using UnityEngine.UIElements;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal sealed class PMRUnityMCPServerControlsPanel
    {
        private readonly ISettingsController _settings;
        private readonly MCPServerService _server;
        private readonly Action _refreshStatus;
        private HelpBox _portWarning;
        private Button _repairPortButton;
        private Button _cancelPortButton;
        private HelpBox _portRepairStatus;
        private CancellationTokenSource _portOperation;

        public PMRUnityMCPServerControlsPanel(
            ISettingsController settings,
            MCPServerService server,
            Action refreshStatus)
        {
            _settings = settings;
            _server = server;
            _refreshStatus = refreshStatus;
        }

        public void AddTo(VisualElement parent)
        {
            var toggle = new Toggle("启用 MCP 服务器");
            toggle.SetValueWithoutNotify(_settings.MCPServerEnabled);
            toggle.RegisterValueChangedCallback(evt =>
            {
                CancelPortOperation();
                _settings.MCPServerEnabled = evt.newValue;
                if (evt.newValue)
                    _ = _server.StartAsync();
                else
                {
                    _ = _server.StopAsync();
                }

                EditorApplication.delayCall += () =>
                    EditorApplication.delayCall += InvokeRefreshStatus;
            });
            toggle.style.marginBottom = 4;
            parent.Add(toggle);

            var portField = new IntegerField("服务器端口");
            portField.SetValueWithoutNotify(_settings.MCPServerPort);
            portField.RegisterValueChangedCallback(evt =>
            {
                CancelPortOperation();
                _settings.MCPServerPort = evt.newValue;
                RefreshPortWarning();
            });
            portField.style.marginBottom = 4;
            parent.Add(portField);

            _portWarning = new HelpBox("", HelpBoxMessageType.Warning);
            _portWarning.style.marginBottom = 8;
            _portWarning.style.display = DisplayStyle.None;
            parent.Add(_portWarning);

            var repairRow = new VisualElement();
            repairRow.style.flexDirection = FlexDirection.Row;
            _repairPortButton = new Button(() => _ = RepairPortAsync()) { text = "诊断 / 释放占用端口并启动" };
            _repairPortButton.tooltip = "查询配置端口的监听进程；终止外部进程前会显示 PID、进程名和影响并要求确认。不会自动换端口。";
            repairRow.Add(_repairPortButton);
            _cancelPortButton = new Button(CancelPortOperation) { text = "取消" };
            _cancelPortButton.SetEnabled(false);
            repairRow.Add(_cancelPortButton);
            parent.Add(repairRow);
            _portRepairStatus = new HelpBox("", HelpBoxMessageType.Info);
            _portRepairStatus.style.display = DisplayStyle.None;
            parent.Add(_portRepairStatus);
            parent.RegisterCallback<DetachFromPanelEvent>(_ => CancelPortOperation());

            var transportStatus = new Label { text = "传输方式：直接 HTTP。" };
            transportStatus.style.marginBottom = 10;
            parent.Add(transportStatus);
            RefreshPortWarning();
        }

        public void Refresh()
        {
            RefreshPortWarning();
        }

        private void InvokeRefreshStatus()
        {
            _refreshStatus?.Invoke();
        }

        private void CancelPortOperation() => _portOperation?.Cancel();

        private async Task RepairPortAsync()
        {
            if (_portOperation != null) return;
            var operation = CancellationTokenSource.CreateLinkedTokenSource(_server.DisposalToken);
            operation.CancelAfter(TimeSpan.FromSeconds(20));
            var port = _settings.MCPServerPort;
            Action settingsChanged = () =>
            {
                if (!_settings.MCPServerEnabled || _settings.MCPServerPort != port) operation.Cancel();
            };
            _portOperation = operation;
            _repairPortButton.SetEnabled(false);
            _cancelPortButton.SetEnabled(true);
            AssemblyReloadEvents.beforeAssemblyReload += CancelPortOperation;
            _settings.OnSettingsChanged += settingsChanged;
            try
            {
                var token = operation.Token;
                ShowPortRepairStatus("正在查询端口 " + port + " 的监听进程……", HelpBoxMessageType.Info);
                var owners = await MCPPortOwnerUtility.DiagnoseAsync(port, token);
                token.ThrowIfCancellationRequested();
                if (port != _settings.MCPServerPort) throw new InvalidOperationException("配置端口已变化，请重新诊断。");
                var details = string.Join("\n", owners.Select(x => "PID " + x.ProcessId + " · " + x.ProcessName +
                    (string.IsNullOrEmpty(x.BlockReason) ? "" : "\n  " + x.BlockReason)));
                ShowPortRepairStatus(owners.Count == 0 ? "未发现此端口的监听进程；正在尝试启动。" : details, HelpBoxMessageType.Info);
                if (owners.Any(x => !x.IsCurrentProcess && !x.CanTerminate))
                    throw new InvalidOperationException("存在无法安全终止的占用者，请按上述原因处理。未终止任何进程。");
                if (owners.Count > 0)
                {
                    var external = owners.Any(x => !x.IsCurrentProcess);
                    if (!EditorUtility.DisplayDialog("释放 MCP 端口 " + port, details + "\n\n" +
                        (external ? "将终止列出的外部进程整个进程（包括它占用的其他端口及任务），未保存工作可能丢失。" : "只会停止并重建本 MCP 监听，不会关闭 Unity。若当前 Unity 的其他服务占用此端口，将报告失败。") +
                        "\n随后在同一端口启动 MCP。是否继续？", "释放并启动", "取消")) return;
                    token.ThrowIfCancellationRequested();
                    if (port != _settings.MCPServerPort) throw new InvalidOperationException("配置端口已变化，请重新诊断。");
                    foreach (var owner in owners.Where(x => !x.IsCurrentProcess))
                        await MCPPortOwnerUtility.ReleaseAsync(owner, token);
                }
                token.ThrowIfCancellationRequested();
                // Stop only our own listener. A listener owned by another Unity subsystem is never killed.
                await _server.StopAsync();
                token.ThrowIfCancellationRequested();
                _settings.MCPServerEnabled = true;
                var started = await _server.StartAsync(token);
                token.ThrowIfCancellationRequested();
                ShowPortRepairStatus(started ? "MCP 已在端口 " + port + " 启动。" : "启动失败：" + _server.LastStartError,
                    started ? HelpBoxMessageType.Info : HelpBoxMessageType.Warning);
            }
            catch (OperationCanceledException)
            {
                ShowPortRepairStatus("操作已取消或超过 20 秒。已发出的进程终止无法撤销；可重新诊断当前端口。", HelpBoxMessageType.Warning);
            }
            catch (Exception ex) { ShowPortRepairStatus(ex.Message, HelpBoxMessageType.Warning); }
            finally
            {
                AssemblyReloadEvents.beforeAssemblyReload -= CancelPortOperation;
                _settings.OnSettingsChanged -= settingsChanged;
                _portOperation = null;
                operation.Dispose();
                _repairPortButton.SetEnabled(true);
                _cancelPortButton.SetEnabled(false);
                InvokeRefreshStatus();
            }
        }

        private void ShowPortRepairStatus(string message, HelpBoxMessageType type)
        {
            _portRepairStatus.text = message;
            _portRepairStatus.messageType = type;
            _portRepairStatus.style.display = DisplayStyle.Flex;
        }

        private void RefreshPortWarning()
        {
            if (_portWarning == null)
                return;

            var port = _settings.MCPServerPort;
            if (_server?.IsRunning == true && _server.Port == port)
            {
                _portWarning.style.display = DisplayStyle.None;
                return;
            }

            if (MCPPortUtility.IsLoopbackPortOccupied(port))
            {
                _portWarning.text = MCPPortUtility.BuildOccupiedWarningZh(port);
                _portWarning.style.display = DisplayStyle.Flex;
                return;
            }

            _portWarning.style.display = DisplayStyle.None;
        }
    }
}
