using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PMR
{
    public class PMR_WebSocketClient : IDisposable
    {
        private ClientWebSocket ws;
        private CancellationTokenSource cts;
        private readonly Uri uri;
        private readonly Dictionary<string, string> headers;
        private readonly Queue<ArraySegment<byte>> sendQueue = new Queue<ArraySegment<byte>>();
        private readonly object sendLock = new object();
        private readonly int maxRetryCount;
        private readonly float retryDelaySeconds;
        private int retryCount;
        private bool disposed;

        public string Url => uri?.ToString();

        public event Action Opened;
        public event Action<string> Closed;
        public event Action<byte[]> MessageReceived;
        public event Action<string> Error;

        public PMR_WebSocketClient(string url, Dictionary<string, string> headers = null,
            int maxRetry = 3, float retryDelay = 2f)
        {
            uri = new Uri(url);
            this.headers = headers;
            maxRetryCount = maxRetry;
            retryDelaySeconds = retryDelay;
        }

        public async void Connect()
        {
            if (disposed) return;

            try
            {
                ws?.Dispose();
                cts?.Cancel();
                cts = new CancellationTokenSource();

                ws = new ClientWebSocket();
                if (headers != null)
                {
                    foreach (var kv in headers)
                        ws.Options.SetRequestHeader(kv.Key, kv.Value);
                }

                await ws.ConnectAsync(uri, cts.Token);
                retryCount = 0;

                MainThreadDispatch(() => Opened?.Invoke());
                _ = ReceiveLoop();
                _ = SendLoop();
            }
            catch (Exception e)
            {
                HandleError($"连接失败: {e.Message}");
                TryReconnect();
            }
        }

        public void Send(byte[] data)
        {
            lock (sendLock)
            {
                sendQueue.Enqueue(new ArraySegment<byte>(data));
            }
        }

        public void SendText(string text)
        {
            Send(Encoding.UTF8.GetBytes(text));
        }

        public async void Close()
        {
            disposed = true;
            cts?.Cancel();
            if (ws?.State == WebSocketState.Open)
            {
                try
                {
                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client close", CancellationToken.None);
                }
                catch { }
            }
            MainThreadDispatch(() => Closed?.Invoke("主动关闭"));
        }

        public void Dispose()
        {
            disposed = true;
            cts?.Cancel();
            cts?.Dispose();
            ws?.Dispose();
            lock (sendLock) sendQueue.Clear();
        }

        private async Task ReceiveLoop()
        {
            var buffer = new byte[8192];
            while (ws?.State == WebSocketState.Open && !disposed)
            {
                try
                {
                    var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Server close", CancellationToken.None);
                        MainThreadDispatch(() => Closed?.Invoke("服务端关闭"));
                        break;
                    }

                    var received = new byte[result.Count];
                    Array.Copy(buffer, received, result.Count);
                    MainThreadDispatch(() => MessageReceived?.Invoke(received));
                }
                catch (OperationCanceledException) { break; }
                catch (WebSocketException e)
                {
                    HandleError($"接收异常: {e.Message}");
                    MainThreadDispatch(() => Closed?.Invoke(e.Message));
                    TryReconnect();
                    break;
                }
            }
        }

        private async Task SendLoop()
        {
            while (ws?.State == WebSocketState.Open && !disposed)
            {
                ArraySegment<byte> segment = default;
                bool hasData = false;

                lock (sendLock)
                {
                    if (sendQueue.Count > 0)
                    {
                        segment = sendQueue.Dequeue();
                        hasData = true;
                    }
                }

                if (!hasData)
                {
                    await Task.Delay(10, cts.Token);
                    continue;
                }

                try
                {
                    await ws.SendAsync(segment, WebSocketMessageType.Binary, true, cts.Token);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception e)
                {
                    HandleError($"发送异常: {e.Message}");
                    lock (sendLock) sendQueue.Clear();
                    break;
                }
            }
        }

        private async void TryReconnect()
        {
            if (retryCount >= maxRetryCount) return;
            retryCount++;
            await Task.Delay((int)(retryDelaySeconds * 1000));
            if (!disposed) Connect();
        }

        private void HandleError(string message)
        {
            MainThreadDispatch(() => Error?.Invoke(message));
        }

        private static void MainThreadDispatch(Action action)
        {
            if (action == null) return;
            UnityMainThreadDispatcher.Enqueue(action);
        }
    }

    /// <summary>主线程调度器，挂到 Framework 的 GameObject 上</summary>
    internal class UnityMainThreadDispatcher : MonoBehaviour
    {
        private static readonly Queue<Action> queue = new Queue<Action>();
        private static readonly object queueLock = new object();
        private static UnityMainThreadDispatcher instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            if (instance != null) return;
            var go = new GameObject("PMR_MainThreadDispatcher")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<UnityMainThreadDispatcher>();
        }

        public static void Enqueue(Action action)
        {
            lock (queueLock) queue.Enqueue(action);
        }

        private void Update()
        {
            lock (queueLock)
            {
                while (queue.Count > 0)
                    queue.Dequeue()?.Invoke();
            }
        }
    }
}
