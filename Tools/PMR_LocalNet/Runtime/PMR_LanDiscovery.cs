using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using PMR;
using PMR_System;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PMR
{
    /// <summary>局域网主机信息</summary>
    [Serializable]
    public struct PMR_LanHostInfo
    {
        public string gameName;
        public string ip;
        public int port;
        public int playerCount;
        public int maxPlayers;
    }

    /// <summary>局域网发现: Host 定时广播, Client 持续监听</summary>
    public class PMR_LanDiscovery : PMR_BaseSystem, IUpdateSystem
    {
        [Header("配置")]
        [SerializeField] private string gameName = "PMR_Game";
        [SerializeField] private int discoveryPort = 47778;
        [SerializeField] private float broadcastInterval = 2f;
        [SerializeField] private int maxPlayers = 8;

        public IReadOnlyList<PMR_LanHostInfo> DiscoveredHosts => discoveredHosts;
        public event Action<PMR_LanHostInfo> OnHostFound;

        private readonly List<PMR_LanHostInfo> discoveredHosts = new List<PMR_LanHostInfo>();
        private UdpClient udpClient;
        private bool isBroadcasting;
        private bool isListening;
        private float broadcastTimer;

        protected override void OnInitSystem()
        {
            if (!PMR_Framework.Instance.Setting.enableLocalNet)
            {
                Debug.Log("[PMR_LanDiscovery] 局域网联机未启用");
                return;
            }
            StartListening();
        }

        /// <summary>开始广播 (Host 调用)</summary>
        public void StartBroadcast(int gamePort)
        {
            if (udpClient == null)
            {
                udpClient = new UdpClient();
                udpClient.EnableBroadcast = true;
            }

            isBroadcasting = true;
            _ = BroadcastLoop(gamePort);
            Debug.Log($"[PMR_LanDiscovery] 开始广播: \"{gameName}\" port={gamePort}");
        }

        /// <summary>停止广播</summary>
        public void StopBroadcast()
        {
            isBroadcasting = false;
        }

        /// <summary>开始监听 (Client 调用)</summary>
        public void StartListening()
        {
            if (isListening) return;

            try
            {
                udpClient?.Close();
                udpClient = new UdpClient(discoveryPort);
                udpClient.EnableBroadcast = true;
                isListening = true;
                _ = ListenLoop();
                Debug.Log($"[PMR_LanDiscovery] 开始监听 port={discoveryPort}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PMR_LanDiscovery] 监听失败: {e.Message}");
            }
        }

        /// <summary>停止监听</summary>
        public void StopListening()
        {
            isListening = false;
        }

        /// <summary>清空发现列表</summary>
        public void ClearDiscoveredHosts()
        {
            discoveredHosts.Clear();
        }

        public void OnSystemUpdate()
        {
            if (!isBroadcasting) return;

            broadcastTimer += Time.deltaTime;
            if (broadcastTimer < broadcastInterval) return;
            broadcastTimer = 0f;
        }

        private async Task BroadcastLoop(int gamePort)
        {
            var remoteEp = new IPEndPoint(IPAddress.Broadcast, discoveryPort);
            var msg = $"PMR_LAN|{gameName}|{gamePort}|0|{maxPlayers}";

            while (isBroadcasting && udpClient != null)
            {
                try
                {
                    var data = Encoding.UTF8.GetBytes(msg);
                    await udpClient.SendAsync(data, data.Length, remoteEp);
                }
                catch (Exception e)
                {
                    if (isBroadcasting)
                        Debug.LogWarning($"[PMR_LanDiscovery] 广播失败: {e.Message}");
                }
                await Task.Delay((int)(broadcastInterval * 1000));
            }
        }

        private async Task ListenLoop()
        {
            while (isListening && udpClient != null)
            {
                try
                {
                    var result = await udpClient.ReceiveAsync();
                    var text = Encoding.UTF8.GetString(result.Buffer);

                    if (!text.StartsWith("PMR_LAN|")) continue;

                    var parts = text.Split('|');
                    if (parts.Length < 5) continue;

                    var info = new PMR_LanHostInfo
                    {
                        gameName = parts[1],
                        ip = result.RemoteEndPoint.Address.ToString(),
                        port = int.TryParse(parts[2], out var p) ? p : 0,
                        playerCount = int.TryParse(parts[3], out var pc) ? pc : 0,
                        maxPlayers = int.TryParse(parts[4], out var mp) ? mp : 0
                    };

                    // 去重
                    int existIdx = discoveredHosts.FindIndex(h => h.ip == info.ip && h.port == info.port);
                    if (existIdx >= 0)
                        discoveredHosts[existIdx] = info;
                    else
                        discoveredHosts.Add(info);

                    OnHostFound?.Invoke(info);
                }
                catch (ObjectDisposedException) { break; }
                catch (Exception e)
                {
                    if (isListening)
                        Debug.LogWarning($"[PMR_LanDiscovery] 监听异常: {e.Message}");
                }
            }
        }

        protected override void OnDisposeSystem()
        {
            StopBroadcast();
            StopListening();
            udpClient?.Close();
            udpClient?.Dispose();
            udpClient = null;
        }
    }
}
