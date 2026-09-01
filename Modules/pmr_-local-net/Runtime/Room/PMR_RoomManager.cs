using System;
using System.Collections.Generic;

namespace PMR
{
    [Serializable]
    public class PMR_PlayerInfo
    {
        public string ip;
        public string playerId;
        public string playerName;
        public bool isHost;
    }

    [Serializable]
    public class PMR_RoomAdvert
    {
        public string roomId;
        public string roomName;
        public string hostIp;
        public int port;
        public int playerCount;
        public int maxPlayers;
        public bool hasPassword;
    }

    [Serializable]
    public class PMR_RoomJoinMsg { public string roomId; public string ip; public string playerName; }

    [Serializable]
    public class PMR_RoomLeaveMsg { public string ip; }

    /// <summary>
    /// 房间管理器(静态): 由PMR_LocalNetMgr.OnInitSystem初始化, 无需挂载场景
    /// </summary>
    public static class PMR_RoomManager
    {
#pragma warning disable CS0067
        public static event Action<PMR_PlayerInfo> OnPlayerJoined;
        public static event Action<PMR_PlayerInfo> OnPlayerLeft;
#pragma warning restore CS0067
        public static event Action<PMR_RoomAdvert> OnRoomFound;

        private static PMR_RoomOpener _opener;
        private static PMR_RoomScanner _scanner;
        private static PMR_RoomHost _roomHost;
        private static PMR_RoomClient _roomClient;
        private static PMR_PlayerMapper _playerMapper;

        public static string CurrentRoomId { get; private set; }
        public static bool IsInRoom => !string.IsNullOrEmpty(CurrentRoomId);
        public static PMR_PlayerMapper PlayerMap => _playerMapper;
        public static PMR_RoomHost Host => _roomHost;
        public static PMR_RoomClient Client => _roomClient;
        public static PMR_RoomOpener Opener => _opener;

        public static void Init(int broadcastPort = 7777)
        {
            _playerMapper = new PMR_PlayerMapper();
            PMR_IpRegistrar.Register();

            _opener = new PMR_RoomOpener(broadcastPort);
            _scanner = new PMR_RoomScanner(broadcastPort);

            _roomHost = new PMR_RoomHost(_playerMapper, _opener);
            _roomClient = new PMR_RoomClient(_playerMapper);

            _scanner.OnRoomFound += (advert) => OnRoomFound?.Invoke(advert);
        }

        public static void SetTransportHost()
        {
            _roomHost?.SetConnected();
        }

        public static void SetTransportClient()
        {
            _roomClient?.SetConnected();
        }

        public static void CreateRoom(string roomName = "", int maxPlayers = 4)
        {
            string roomId = Guid.NewGuid().ToString("N").Substring(0, 8);
            _opener.OpenRoom(roomId, roomName, maxPlayers);
            CurrentRoomId = roomId;
        }

        public static void JoinRoom(PMR_RoomAdvert advert)
        {
            _roomClient?.Join(advert);
            CurrentRoomId = advert.roomId;
        }

        public static void LeaveRoom()
        {
            _roomClient?.Leave();
            _opener.CloseRoom();
            _playerMapper.RemoveAll();
            CurrentRoomId = null;
        }

        public static void CloseRoom()
        {
            _opener?.CloseRoom();
            _playerMapper.RemoveAll();
            CurrentRoomId = null;
        }

        public static void StartScan() => _scanner?.StartScan();
        public static void StopScan() => _scanner?.StopScan();

        public static void BroadcastAdvert() => _opener?.Broadcast();

        public static void Shutdown()
        {
            LeaveRoom();
            _scanner?.StopScan();
            _opener?.CloseRoom();
        }
    }
}
