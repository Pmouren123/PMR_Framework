using System;
using System.Collections.Generic;
using PMR;
using PMR_System;
using UnityEngine;

namespace PMR
{
    public class PMR_LocalNetMgr : PMR_BaseSystem, IUpdateSystem
    {
        public enum Role { None, Host, Client }

        [Header("Transport")]
        [SerializeField] private TransportMode transportMode = TransportMode.Tcp;
        [SerializeField] private int hostPort = 7777;

        [Header("Heartbeat")]
        [SerializeField] private float heartbeatInterval = 3f;
        [SerializeField] private float heartbeatTimeout = 10f;

        [Header("Room Discovery")]
        [SerializeField] private int roomBroadcastPort = 7777;
        [SerializeField] private float roomBroadcastInterval = 3f;
        [SerializeField] private int roomMaxPlayers = 4;
        [SerializeField] private bool roomRequirePassword;

        [Header("Network Optimize")]
        [SerializeField] private int compressThreshold = 256;
        [SerializeField] private int batchMaxMessages = 50;

        private Role role;
        private ITransport transport;
        private float heartbeatTimer;
        private float lastPingTime;
        private readonly Dictionary<int, float> clientLastPong = new Dictionary<int, float>();

        public Role CurrentRole => role;
        public int ClientCount { get; private set; }
        public static PMR_LocalNetMgr Instance => PMR_Framework.GetSystem<PMR_LocalNetMgr>();

        public event Action<int> OnClientConnected;
        public event Action<int> OnClientDisconnected;
        public event Action<int, byte[]> OnData;
        public event Action<int> OnLocalClientIdAssigned;
        public int LocalClientId { get; private set; } = -1;

        [Serializable] private class HandshakeMsg { public int cid; }
        [Serializable] private class HeartbeatPing { }
        [Serializable] private class HeartbeatPong { }

        private readonly Dictionary<ushort, Type> typeById = new Dictionary<ushort, Type>();
        private readonly Dictionary<Type, ushort> idByType = new Dictionary<Type, ushort>();
        private readonly Dictionary<ushort, List<Action<int, object>>> handlers = new Dictionary<ushort, List<Action<int, object>>>();
        private ushort nextMsgId = 1;
        private Action<int, byte[]> onRpcData;
        private float roomBroadcastTimer;

        public ushort RegisterMsg<T>() where T : class
        {
            return GetOrRegisterMsgId<T>();
        }

        public void RegisterMsg<T>(ushort msgId) where T : class
        {
            Type type = typeof(T);
            if (idByType.ContainsKey(type))
            {
                Debug.LogWarning($"[PMR_LocalNet] 消息类型 {type.Name} 已注册，忽略。");
                return;
            }

            typeById[msgId] = type;
            idByType[type] = msgId;
        }

        private ushort GetOrRegisterMsgId<T>() where T : class
        {
            Type type = typeof(T);
            if (idByType.TryGetValue(type, out ushort id))
                return id;

            ushort newId = nextMsgId++;
            typeById[newId] = type;
            idByType[type] = newId;
            return newId;
        }

        public void Send<T>(T msg) where T : class
        {
            SendRaw(BuildPacket(GetOrRegisterMsgId<T>(), msg), true);
        }

        public void SendTo<T>(int clientId, T msg) where T : class
        {
            SendToRaw(clientId, BuildPacket(GetOrRegisterMsgId<T>(), msg), true);
        }

        public void Broadcast<T>(T msg, int except = -1) where T : class
        {
            BroadcastRaw(BuildPacket(GetOrRegisterMsgId<T>(), msg), true, except);
        }

        public void Send<T>(T msg, bool reliable) where T : class
        {
            SendRaw(BuildPacket(GetOrRegisterMsgId<T>(), msg), reliable);
        }

        public void SendTo<T>(int clientId, T msg, bool reliable) where T : class
        {
            SendToRaw(clientId, BuildPacket(GetOrRegisterMsgId<T>(), msg), reliable);
        }

        public void Broadcast<T>(T msg, bool reliable, int except = -1) where T : class
        {
            BroadcastRaw(BuildPacket(GetOrRegisterMsgId<T>(), msg), reliable, except);
        }

        public void On<T>(Action<int, T> handler) where T : class
        {
            ushort msgId = GetOrRegisterMsgId<T>();
            if (!handlers.TryGetValue(msgId, out List<Action<int, object>> list))
            {
                list = new List<Action<int, object>>();
                handlers[msgId] = list;
            }

            list.Add((clientId, obj) => handler(clientId, (T)obj));
        }

        public void Off<T>(Action<int, T> handler) where T : class
        {
            if (!idByType.TryGetValue(typeof(T), out ushort msgId)) return;
            if (!handlers.TryGetValue(msgId, out List<Action<int, object>> list)) return;

            for (int i = list.Count - 1; i >= 0; i--)
            {
                Action<int, object> existing = list[i];
                if (existing.Target == handler.Target && existing.Method == handler.Method)
                    list.RemoveAt(i);
            }
        }

        private byte[] BuildPacket<T>(ushort msgId, T msg) => BuildPacket(msgId, msg as object);

        private byte[] BuildPacket(ushort msgId, object msg)
        {
            PMR_BinaryWriter writer = PMR_BinaryWriter.Get();
            PMR_NetSerializer.Write(msg, writer);
            byte[] payload = writer.ToArray();
            PMR_BinaryWriter.Return(writer);

            byte[] packet = new byte[2 + payload.Length];
            packet[0] = (byte)(msgId >> 8);
            packet[1] = (byte)msgId;
            Array.Copy(payload, 0, packet, 2, payload.Length);
            return packet;
        }

        private void DispatchTypedMessage(int clientId, byte[] data)
        {
            if (data == null || data.Length < 2) return;

            ushort msgId = (ushort)((data[0] << 8) | data[1]);
            if (!handlers.TryGetValue(msgId, out List<Action<int, object>> list) || list.Count == 0) return;
            if (!typeById.TryGetValue(msgId, out Type type)) return;

            byte[] payload = new byte[data.Length - 2];
            Array.Copy(data, 2, payload, 0, payload.Length);

            object msg;
            try
            {
                PMR_BinaryReader reader = new PMR_BinaryReader(payload);
                msg = PMR_NetSerializer.Read(type, reader);
            }
            catch (Exception e)
            {
                Debug.LogError($"[PMR_LocalNet] 反序列化消息失败 [{type.Name}]: {e.Message}");
                return;
            }

            for (int i = 0; i < list.Count; i++)
                list[i](clientId, msg);
        }

        internal void InternalDispatchRaw(ushort msgId, byte[] payload)
        {
            if (!handlers.TryGetValue(msgId, out List<Action<int, object>> list) || list.Count == 0) return;
            if (!typeById.TryGetValue(msgId, out Type type)) return;

            object msg;
            try
            {
                PMR_BinaryReader reader = new PMR_BinaryReader(payload);
                msg = PMR_NetSerializer.Read(type, reader);
            }
            catch (Exception e)
            {
                Debug.LogError($"[PMR_LocalNet] 批处理反序列化失败 [{type.Name}]: {e.Message}");
                return;
            }

            for (int i = 0; i < list.Count; i++)
                list[i](0, msg);
        }

        protected override void OnInitSystem()
        {
            OnData += DispatchTypedMessage;

            RegisterMsg<HandshakeMsg>(0xFFF0);
            On<HandshakeMsg>(OnHandshake);
            RegisterMsg<HeartbeatPing>(0xFFFE);
            RegisterMsg<HeartbeatPong>(0xFFFD);
            On<HeartbeatPing>(OnHeartbeatPing);
            On<HeartbeatPong>(OnHeartbeatPong);

            RegisterMsg<PMR_RoomJoinMsg>(0xFFF1);
            RegisterMsg<PMR_RoomLeaveMsg>(0xFFF2);
            On<PMR_RoomJoinMsg>(OnRoomJoin);
            On<PMR_RoomLeaveMsg>(OnRoomLeave);

            RegisterMsg<SceneSyncMsg>(0xFFF4);
            On<SceneSyncMsg>(HandleSceneSyncMsg);
            RegisterMsg<byte[]>(0xFFF3);

            onRpcData += OnRpcRaw;
            PMR_MsgCompressor.SetThreshold(compressThreshold);
            PMR_RoomManager.Init(roomBroadcastPort);
            PMR_MsgBatcher.Init(this, batchMaxMessages);
        }

        private void OnRpcRaw(int clientId, byte[] data)
        {
            try
            {
                PMR_NetworkSync sync = PMR_Framework.GetSystem<PMR_NetworkSync>();
                if (sync == null) return;

                PMR_BinaryReader reader = new PMR_BinaryReader(data);
                uint netId = reader.ReadUInt();
                PMR_NetMonoBehaviour target = sync.FindObject(netId);
                if (target == null) return;

                int consumed = reader.Position;
                byte[] remaining = new byte[data.Length - consumed];
                Buffer.BlockCopy(data, consumed, remaining, 0, remaining.Length);
                target.InternalInvokeRpc(remaining);
            }
            catch
            {
            }
        }

        private void OnHandshake(int _, HandshakeMsg msg)
        {
            LocalClientId = msg.cid;
            lastPingTime = Time.unscaledTime;
            Debug.Log($"[PMR_LocalNet] Host 分配 ClientId={LocalClientId}");
            OnLocalClientIdAssigned?.Invoke(LocalClientId);

            PMR_NetworkSync sync = PMR_Framework.GetSystem<PMR_NetworkSync>();
            if (sync != null) sync.SetAsClient(LocalClientId);
        }

        private void OnHeartbeatPing(int _, HeartbeatPing __)
        {
            lastPingTime = Time.unscaledTime;
            SendRaw(BuildPacket(0xFFFD, new HeartbeatPong()));
        }

        private void OnHeartbeatPong(int clientId, HeartbeatPong __)
        {
            clientLastPong[clientId] = Time.unscaledTime;
        }

        private void OnRoomJoin(int clientId, PMR_RoomJoinMsg msg)
        {
            if (role != Role.Host) return;

            PMR_RoomManager.Host?.AddMember(new PMR_PlayerInfo
            {
                ip = msg.ip,
                playerId = msg.ip,
                playerName = msg.playerName,
                isHost = false
            });
        }

        private void OnRoomLeave(int clientId, PMR_RoomLeaveMsg msg)
        {
            if (role != Role.Host) return;
            PMR_RoomManager.Host?.RemoveMember(msg.ip);
        }

        private ITransport CreateTransport()
        {
            Debug.Log($"[PMR_LocalNet] 传输模式: {transportMode}");

            ITransport t;
            switch (transportMode)
            {
                case TransportMode.Kcp:
                    t = new PMR_KcpTransport();
                    break;
                case TransportMode.Ws:
                    t = new PMR_WsTransport();
                    break;
                case TransportMode.Udp:
                    t = new UdpTransport();
                    break;
                default:
                    t = new TcpTransport();
                    break;
            }

            t.OnConnected += OnTransportConnected;
            t.OnDisconnected += OnTransportDisconnected;
            t.OnData += OnTransportData;
            return t;
        }

        private void OnTransportConnected(int clientId)
        {
            if (role == Role.Host)
            {
                ClientCount++;
                clientLastPong[clientId] = Time.unscaledTime;

                byte[] handshake = BuildPacket(0xFFF0, new HandshakeMsg { cid = clientId });
                transport.Send(clientId, handshake);
                OnClientConnected?.Invoke(clientId);
                Debug.Log($"[PMR_LocalNet] 客户端连入: #{clientId}");
            }
            else
            {
                Debug.Log("[PMR_LocalNet] 已连接到 Host");
            }
        }

        private void OnTransportDisconnected(int clientId)
        {
            if (role == Role.Host)
            {
                if (ClientCount > 0) ClientCount--;
                clientLastPong.Remove(clientId);
                OnClientDisconnected?.Invoke(clientId);
                Debug.Log($"[PMR_LocalNet] 客户端 #{clientId} 断开");
            }
            else
            {
                role = Role.None;
                Debug.Log("[PMR_LocalNet] 与 Host 断开");
            }
        }

        private void OnTransportData(int clientId, byte[] data)
        {
            OnData?.Invoke(clientId, data);
            onRpcData?.Invoke(clientId, data);
        }

        public void SendRaw(byte[] data, bool reliable = true)
        {
            if (role == Role.Client && transport != null)
                transport.Send(0, data, reliable);
        }

        public void SendToRaw(int clientId, byte[] data, bool reliable = true)
        {
            if (role == Role.Host && transport != null)
                transport.Send(clientId, data, reliable);
        }

        public void BroadcastRaw(byte[] data, bool reliable = true, int except = -1)
        {
            if (role != Role.Host || transport == null) return;

            if (except < 0)
            {
                transport.SendAll(data, reliable);
                return;
            }

            List<int> clientIds = new List<int>(clientLastPong.Keys);
            for (int i = 0; i < clientIds.Count; i++)
            {
                int clientId = clientIds[i];
                if (clientId == except) continue;
                transport.Send(clientId, data, reliable);
            }
        }

        public void StartHost(int port)
        {
            if (role != Role.None) Disconnect();

            transport = CreateTransport();
            transport.StartServer(port > 0 ? port : hostPort);
            role = Role.Host;

            PMR_RoomManager.SetTransportHost();
            Debug.Log($"[PMR_LocalNet] Host 启动: 端口 {port}");

            PMR_NetworkSync sync = PMR_Framework.GetSystem<PMR_NetworkSync>();
            if (sync != null) sync.SetAsHost();
        }

        public void Connect(string ip, int port)
        {
            if (role != Role.None) Disconnect();

            transport = CreateTransport();
            transport.StartClient(ip, port);
            role = Role.Client;
            lastPingTime = Time.unscaledTime;

            PMR_RoomManager.SetTransportClient();
            Debug.Log($"[PMR_LocalNet] 正在连接 {ip}:{port}...");
        }

        public void Disconnect()
        {
            transport?.Stop();
            transport = null;
            role = Role.None;
            ClientCount = 0;
            LocalClientId = -1;
            clientLastPong.Clear();
            heartbeatTimer = 0f;
            lastPingTime = 0f;
            roomBroadcastTimer = 0f;
        }

        protected override void OnDisposeSystem()
        {
            OnData -= DispatchTypedMessage;
            onRpcData -= OnRpcRaw;
            PMR_RoomManager.Shutdown();
            Disconnect();
        }

        public void OnSystemUpdate()
        {
            transport?.Update();
            HeartbeatTick();
            RoomBroadcastTick();
            PMR_MsgBatcher.Flush();
        }

        private void HeartbeatTick()
        {
            if (role == Role.None || transport == null) return;

            heartbeatTimer += Time.unscaledDeltaTime;
            if (heartbeatTimer < heartbeatInterval) return;
            heartbeatTimer = 0f;

            float now = Time.unscaledTime;
            if (role == Role.Host)
            {
                byte[] pingPacket = BuildPacket(0xFFFE, new HeartbeatPing());
                List<int> timeoutClients = new List<int>();
                foreach (KeyValuePair<int, float> kv in clientLastPong)
                {
                    if (now - kv.Value > heartbeatTimeout)
                        timeoutClients.Add(kv.Key);
                    else
                        transport.Send(kv.Key, pingPacket);
                }

                for (int i = 0; i < timeoutClients.Count; i++)
                {
                    int clientId = timeoutClients[i];
                    Debug.LogWarning($"[PMR_LocalNet] 客户端 #{clientId} 心跳超时, 断开连接");
                    DisconnectClient(clientId);
                }
            }
            else if (role == Role.Client && now - lastPingTime > heartbeatTimeout)
            {
                Debug.LogWarning("[PMR_LocalNet] 与 Host 心跳超时, 断开连接");
                Disconnect();
            }
        }

        private void DisconnectClient(int clientId)
        {
            clientLastPong.Remove(clientId);
            if (ClientCount > 0) ClientCount--;
            OnClientDisconnected?.Invoke(clientId);
        }

        private void RoomBroadcastTick()
        {
            if (role != Role.Host || !PMR_RoomManager.IsInRoom) return;

            float interval = roomBroadcastInterval > 0f ? roomBroadcastInterval : 3f;
            roomBroadcastTimer += Time.unscaledDeltaTime;
            if (roomBroadcastTimer < interval) return;

            roomBroadcastTimer = 0f;
            PMR_RoomManager.BroadcastAdvert();
        }

        public void CreateRoom(string roomName = "", int maxPlayers = 4)
        {
            PMR_RoomManager.CreateRoom(roomName, maxPlayers > 0 ? maxPlayers : roomMaxPlayers);
        }

        public void CloseRoom()
        {
            PMR_RoomManager.CloseRoom();
        }

        public void StartRoomScan()
        {
            PMR_RoomManager.StartScan();
        }

        public void StopRoomScan()
        {
            PMR_RoomManager.StopScan();
        }

        public void JoinRoom(PMR_RoomAdvert advert)
        {
            PMR_RoomManager.JoinRoom(advert);
        }

        public void LeaveRoom()
        {
            PMR_RoomManager.LeaveRoom();
        }

        public event Action<PMR_RoomAdvert> OnRoomFound
        {
            add => PMR_RoomManager.OnRoomFound += value;
            remove => PMR_RoomManager.OnRoomFound -= value;
        }

        public void LoadSceneNetwork(string sceneName, bool additive = false, float delaySeconds = 0.3f)
        {
            if (role != Role.Host) return;

            Broadcast(new SceneSyncMsg { sceneName = sceneName, additive = additive }, true);
            if (delaySeconds > 0f)
                StartCoroutine(DelayedLoadScene(sceneName, additive, delaySeconds));
            else
                LoadSceneInternal(sceneName, additive);
        }

        private System.Collections.IEnumerator DelayedLoadScene(string sceneName, bool additive, float delay)
        {
            yield return new WaitForSeconds(delay);
            LoadSceneInternal(sceneName, additive);
        }

        private void LoadSceneInternal(string sceneName, bool additive)
        {
            if (additive)
                PMR_Framework.AddScene(sceneName);
            else
                PMR_Framework.LoadScene(sceneName);
        }

        public event Action<float> OnSceneLoadProgress;

        private void HandleSceneSyncMsg(int clientId, SceneSyncMsg msg)
        {
            if (role != Role.Client) return;

            if (msg.additive)
            {
                PMR_Framework.AddScene(
                    msg.sceneName,
                    onProgress: p => OnSceneLoadProgress?.Invoke(p),
                    onComplete: () => OnSceneLoadProgress?.Invoke(1f));
            }
            else
            {
                PMR_Framework.LoadSceneAsync(
                    msg.sceneName,
                    onProgress: p => OnSceneLoadProgress?.Invoke(p),
                    onComplete: () => OnSceneLoadProgress?.Invoke(1f));
            }
        }

        [Serializable]
        private class SceneSyncMsg
        {
            public string sceneName;
            public bool additive;
        }
    }
}
