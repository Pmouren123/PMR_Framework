using System;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// 开房器: 生成PMR_RoomAdvert并通过PMR_UdpSocket定时广播
    /// </summary>
    public class PMR_RoomOpener
    {
        private PMR_UdpSocket _udp;
        private PMR_RoomAdvert _advert;
        private bool _isOpen;
        private int _broadcastPort;

        public bool IsOpen => _isOpen;
        public PMR_RoomAdvert CurrentAdvert => _advert;

        public PMR_RoomOpener(int broadcastPort)
        {
            _broadcastPort = broadcastPort;
        }

        public void OpenRoom(string roomId, string roomName, int maxPlayers)
        {
            _udp = new PMR_UdpSocket();
            _isOpen = true;

            _advert = new PMR_RoomAdvert
            {
                roomId = roomId,
                roomName = roomName,
                hostIp = PMR_IpRegistrar.LocalIP,
                port = 8888,
                playerCount = 1,
                maxPlayers = maxPlayers,
                hasPassword = false
            };

            Debug.Log($"[PMR_RoomOpener] 房间已创建: {roomId} hostIp={_advert.hostIp}");
        }

        public void UpdateAdvert(int playerCount)
        {
            if (_advert == null) return;
            _advert.playerCount = playerCount;
        }

        public void Broadcast()
        {
            if (!_isOpen || _advert == null) return;
            _udp.Broadcast(SerializeAdvert(_advert), _broadcastPort);
        }

        public void CloseRoom()
        {
            _isOpen = false;
            _advert = null;
            _udp?.Stop();
            _udp = null;
        }

        private byte[] SerializeAdvert(PMR_RoomAdvert advert)
        {
            var writer = PMR_BinaryWriter.Get();
            writer.WriteString(advert.roomId);
            writer.WriteString(advert.roomName ?? "");
            writer.WriteString(advert.hostIp);
            writer.WriteInt(advert.port);
            writer.WriteInt(advert.playerCount);
            writer.WriteInt(advert.maxPlayers);
            writer.WriteBool(advert.hasPassword);
            var data = writer.ToArray();
            PMR_BinaryWriter.Return(writer);
            return data;
        }

        public static PMR_RoomAdvert DeserializeAdvert(byte[] data)
        {
            var reader = new PMR_BinaryReader(data);
            return new PMR_RoomAdvert
            {
                roomId = reader.ReadString(),
                roomName = reader.ReadString(),
                hostIp = reader.ReadString(),
                port = reader.ReadInt(),
                playerCount = reader.ReadInt(),
                maxPlayers = reader.ReadInt(),
                hasPassword = reader.ReadBool()
            };
        }
    }
}
