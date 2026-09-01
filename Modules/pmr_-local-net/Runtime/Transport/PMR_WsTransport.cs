using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// WebSocket传输层, 实现ITransport接口, 对接System.Net.WebSockets.ClientWebSocket
    /// </summary>
    public class PMR_WsTransport : ITransport
    {
        public event Action<int> OnConnected;
        public event Action<int> OnDisconnected;
        public event Action<int, byte[]> OnData;
        public bool IsServer { get; private set; }

        // Host端: 所有连接的客户端
        private readonly ConcurrentDictionary<int, ClientWebSocket> _clients = new ConcurrentDictionary<int, ClientWebSocket>();
        private readonly ConcurrentDictionary<int, CancellationTokenSource> _clientCts = new ConcurrentDictionary<int, CancellationTokenSource>();
#pragma warning disable CS0414
        private int _nextClientId = 1;
#pragma warning restore CS0414

        // Client端
        private ClientWebSocket _ws;
        private CancellationTokenSource _cts;
        private bool _isConnected;
        private readonly ConcurrentQueue<byte[]> _recvQueue = new ConcurrentQueue<byte[]>();

#pragma warning disable CS0414
        private bool _isRunning;
#pragma warning restore CS0414

        public void StartServer(int port)
        {
            IsServer = true;
            _isRunning = true;
            // WebSocket服务端需要HttpListener或第三方库,
            // 此处仅作占位, 实际使用建议TcpTransport/UdpTransport
            Debug.Log("[PMR_WsTransport] WebSocket服务端暂不支持, 请使用Tcp/Udp");
        }

        public void StartClient(string ip, int port)
        {
            IsServer = false;
            _isRunning = true;
            _cts = new CancellationTokenSource();
            _ = ConnectAsync($"ws://{ip}:{port}");
        }

        public void Stop()
        {
            _isRunning = false;
            _isConnected = false;
            _cts?.Cancel();

            if (_ws != null)
            {
                try
                {
                    _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed", CancellationToken.None).Wait(1000);
                }
                catch { }
                _ws?.Dispose();
                _ws = null;
            }
            _cts?.Dispose();
            _cts = null;

            // 清理Host端所有客户端连接
            foreach (var kv in _clients)
            {
                _clientCts.TryGetValue(kv.Key, out var cts);
                cts?.Cancel();
                try { kv.Value?.Dispose(); } catch { }
            }
            _clients.Clear();
            _clientCts.Clear();
        }

        public void Send(int clientId, byte[] data, bool reliable = true)
        {
            if (!_isConnected) return;

            if (!IsServer && _ws != null)
            {
                _ = SendAsync(_ws, data);
            }
            else if (IsServer && _clients.TryGetValue(clientId, out var clientWs))
            {
                _ = SendAsync(clientWs, data);
            }
        }

        public void SendAll(byte[] data, bool reliable = true)
        {
            if (!IsServer || !_isConnected) return;
            foreach (var kv in _clients)
                _ = SendAsync(kv.Value, data);
        }

        public void Update()
        {
            // 主线程消费子线程收到的消息
            while (_recvQueue.TryDequeue(out byte[] data))
                OnData?.Invoke(0, data);
        }

        private async Task ConnectAsync(string url)
        {
            try
            {
                _ws?.Dispose();
                _ws = new ClientWebSocket();
                await _ws.ConnectAsync(new Uri(url), _cts.Token);
                _isConnected = true;
                OnConnected?.Invoke(0);
                _ = ReceiveLoopAsync(_ws, 0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[PMR_WsTransport] 连接失败: {ex.Message}");
                OnDisconnected?.Invoke(0);
            }
        }

        private async Task SendAsync(ClientWebSocket target, byte[] data)
        {
            if (target == null || target.State != WebSocketState.Open) return;
            try
            {
                await target.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, CancellationToken.None);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PMR_WsTransport] 发送失败: {ex.Message}");
            }
        }

        private async Task ReceiveLoopAsync(ClientWebSocket target, int clientId)
        {
            byte[] buffer = new byte[4096];
            try
            {
                while (target != null && target.State == WebSocketState.Open)
                {
                    using (var ms = new System.IO.MemoryStream())
                    {
                        WebSocketReceiveResult result;
                        do
                        {
                            result = await target.ReceiveAsync(new ArraySegment<byte>(buffer), _cts?.Token ?? CancellationToken.None);

                            if (result.MessageType == WebSocketMessageType.Close)
                            {
                                _isConnected = false;
                                OnDisconnected?.Invoke(clientId);
                                return;
                            }
                            ms.Write(buffer, 0, result.Count);
                        } while (!result.EndOfMessage);

                        byte[] fullData = ms.ToArray();
                        if (fullData.Length > 0)
                            _recvQueue.Enqueue(fullData);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                _isConnected = false;
                OnDisconnected?.Invoke(clientId);
            }
        }
    }
}
