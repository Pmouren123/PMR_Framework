using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PMR
{
    public class TcpTransport : ITransport
    {
        public event Action<int> OnConnected;
        public event Action<int> OnDisconnected;
        public event Action<int, byte[]> OnData;
        public bool IsServer { get; private set; }

        private TcpListener listener;
        private TcpClient client;
        private NetworkStream stream;
        private readonly Dictionary<int, TcpClient> clients = new Dictionary<int, TcpClient>();
        private readonly Dictionary<int, NetworkStream> clientStreams = new Dictionary<int, NetworkStream>();
        private int nextClientId;
        private CancellationTokenSource cts;
        private bool isRunning;
        private ConcurrentQueue<Action> mainThreadActions = new ConcurrentQueue<Action>();

        public void StartServer(int port)
        {
            IsServer = true;
            isRunning = true;
            cts = new CancellationTokenSource();
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            _ = AcceptLoop();
            Debug.Log($"[TcpTransport] 服务端启动 port={port}");
        }

        public void StartClient(string ip, int port)
        {
            IsServer = false;
            isRunning = true;
            cts = new CancellationTokenSource();
            _ = ConnectLoop(ip, port);
        }

        public void Stop()
        {
            isRunning = false;
            cts?.Cancel();

            try { listener?.Stop(); } catch { }

            if (stream != null) { try { stream.Close(); } catch { } }
            if (client != null) { try { client.Close(); } catch { } }

            foreach (var c in clients.Values) { try { c.Close(); } catch { } }
            clients.Clear();
            clientStreams.Clear();
        }

        public void Send(int clientId, byte[] data, bool reliable = true)
        {
            if (data == null || data.Length == 0) return;

            var packet = BuildPacket(data);
            if (IsServer)
            {
                if (clientStreams.TryGetValue(clientId, out var s))
                {
                    try { s.Write(packet, 0, packet.Length); } catch { DisconnectClient(clientId); }
                }
            }
            else
            {
                try { stream?.Write(packet, 0, packet.Length); } catch { }
            }
        }

        public void SendAll(byte[] data, bool reliable = true)
        {
            if (data == null || data.Length == 0) return;
            if (!IsServer) return;

            var packet = BuildPacket(data);
            var toRemove = new List<int>();
            foreach (var kv in clientStreams)
            {
                try { kv.Value.Write(packet, 0, packet.Length); }
                catch { toRemove.Add(kv.Key); }
            }
            foreach (var id in toRemove) DisconnectClient(id);
        }

        public void Update()
        {
            while (mainThreadActions.TryDequeue(out var action))
                action?.Invoke();
        }

        private static byte[] BuildPacket(byte[] data)
        {
            var packet = new byte[2 + data.Length];
            packet[0] = (byte)(data.Length & 0xFF);
            packet[1] = (byte)((data.Length >> 8) & 0xFF);
            Buffer.BlockCopy(data, 0, packet, 2, data.Length);
            return packet;
        }

        private async Task AcceptLoop()
        {
            while (isRunning)
            {
                try
                {
                    var tcpClient = await listener.AcceptTcpClientAsync();
                    int clientId = nextClientId++;
                    clients[clientId] = tcpClient;
                    clientStreams[clientId] = tcpClient.GetStream();
                    mainThreadActions.Enqueue(() => OnConnected?.Invoke(clientId));
                    _ = ClientReadLoop(clientId, tcpClient.GetStream());
                }
                catch (ObjectDisposedException) { break; }
                catch (Exception e)
                {
                    if (isRunning) Debug.LogWarning($"[TcpTransport] Accept异常: {e.Message}");
                }
            }
        }

        private async Task ConnectLoop(string ip, int port)
        {
            client = new TcpClient();
            try
            {
                await client.ConnectAsync(ip, port);
                stream = client.GetStream();
                mainThreadActions.Enqueue(() => OnConnected?.Invoke(0));
                _ = ClientReadLoop(0, stream);
            }
            catch (Exception e)
            {
                Debug.LogError($"[TcpTransport] 连接失败: {e.Message}");
                Stop();
            }
        }

        private async Task ClientReadLoop(int clientId, NetworkStream ns)
        {
            try
            {
                while (isRunning && ns.CanRead)
                {
                    int len = await ReadPacketAsync(ns);
                    if (len < 0) break;
                }
            }
            catch (Exception) { }
            finally
            {
                if (IsServer)
                    DisconnectClient(clientId);
                else
                    mainThreadActions.Enqueue(() => OnDisconnected?.Invoke(0));
            }
        }

        private void DisconnectClient(int clientId)
        {
            if (clients.TryGetValue(clientId, out var c))
            {
                try { c.Close(); } catch { }
                clients.Remove(clientId);
            }
            clientStreams.Remove(clientId);
            mainThreadActions.Enqueue(() => OnDisconnected?.Invoke(clientId));
        }

        private async Task<int> ReadPacketAsync(NetworkStream ns)
        {
            var header = new byte[2];
            int read = await ReadExactAsync(ns, header, 0, 2);
            if (read < 2) return -1;

            int len = header[0] | (header[1] << 8);
            if (len <= 0 || len > 1024 * 256) return -1;

            var data = new byte[len];
            read = await ReadExactAsync(ns, data, 0, len);
            if (read < len) return -1;

            mainThreadActions.Enqueue(() => OnData?.Invoke(
                IsServer ? GetClientIdFromStream(ns) : 0, data));
            return len;
        }

        private int GetClientIdFromStream(NetworkStream ns)
        {
            foreach (var kv in clientStreams)
                if (kv.Value == ns) return kv.Key;
            return -1;
        }

        private static async Task<int> ReadExactAsync(NetworkStream ns, byte[] buffer, int offset, int count)
        {
            int totalRead = 0;
            while (totalRead < count)
            {
                int r = await ns.ReadAsync(buffer, offset + totalRead, count - totalRead);
                if (r <= 0) return -1;
                totalRead += r;
            }
            return totalRead;
        }
    }
}
