using System;
using System.Net;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// 房间搜索器: 通过PMR_UdpSocket监听广播端口发现房间
    /// </summary>
    public class PMR_RoomScanner
    {
        private PMR_UdpSocket _udp;
        private int _broadcastPort;
        private bool _isScanning;

        public event Action<PMR_RoomAdvert> OnRoomFound;

        public PMR_RoomScanner(int broadcastPort)
        {
            _broadcastPort = broadcastPort;
        }

        public void StartScan()
        {
            if (_isScanning) return;

            _udp = new PMR_UdpSocket(_broadcastPort);
            _udp.OnReceived += OnReceived;
            _udp.StartReceive();
            _isScanning = true;
            Debug.Log($"[PMR_RoomScanner] 房间扫描开始: 端口 {_broadcastPort}");
        }

        public void StopScan()
        {
            _isScanning = false;
            if (_udp != null)
            {
                _udp.OnReceived -= OnReceived;
                _udp.Stop();
                _udp = null;
            }
        }

        private void OnReceived(byte[] data, IPEndPoint endpoint)
        {
            try
            {
                var advert = PMR_RoomOpener.DeserializeAdvert(data);
                advert.hostIp = endpoint.Address.ToString();
                OnRoomFound?.Invoke(advert);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PMR_RoomScanner] 房间广告解析失败: {ex.Message}");
            }
        }
    }
}
