using System;
using System.Collections.Generic;
using PMR;
using PMR_System;
using UnityEngine;

public class PMR_LocalNetMgr : PMR_BaseSystem, IUpdateSystem
{
    public enum Role { None, Host, Client }

    [Header("心跳检测")]
    [SerializeField] private float heartbeatInterval = 3f;
    [SerializeField] private float heartbeatTimeout = 10f;

    private Role role;
    private ITransport transport;
    private bool enabledInSetting;

    /// <summary>心跳时间(不受 Time.timeScale 影响)</summary>
    private float heartbeatTimer;
    private float lastPingTime;
    private readonly Dictionary<int, float> clientLastPong = new Dictionary<int, float>();

    public Role CurrentRole => role;
    public int ClientCount { get; private set; }

    /// <summary>快捷单例 (通过 PMR_Framework.GetSystem&lt;PMR_LocalNetMgr&gt;() 获取)</summary>
    public static PMR_LocalNetMgr Instance => PMR_Framework.GetSystem<PMR_LocalNetMgr>();

    public event Action<int> OnClientConnected;
    public event Action<int> OnClientDisconnected;
    public event Action<int, byte[]> OnData;
    public event Action<int> OnLocalClientIdAssigned;
    public int LocalClientId { get; private set; } = -1;

    #region 内部消息(握手/心跳)

    [Serializable] private class HandshakeMsg { public int cid; }
    [Serializable] private class HeartbeatPing { }
    [Serializable] private class HeartbeatPong { }

    #endregion

    #region 高层消息系统

    private readonly Dictionary<ushort, Type> typeById = new Dictionary<ushort, Type>();
    private readonly Dictionary<Type, ushort> idByType = new Dictionary<Type, ushort>();
    private readonly Dictionary<ushort, List<Action<int, object>>> handlers = new Dictionary<ushort, List<Action<int, object>>>();
    private ushort nextMsgId = 1;

    public ushort RegisterMsg<T>() where T : class
    {
        return GetOrRegisterMsgId<T>();
    }

    public void RegisterMsg<T>(ushort msgId) where T : class
    {
        var t = typeof(T);
        if (idByType.ContainsKey(t))
        {
            Debug.LogWarning($"[PMR_LocalNet] 消息类型 {t.Name} 已注册为 ID={idByType[t]}, 忽略.");
            return;
        }
        typeById[msgId] = t;
        idByType[t] = msgId;
    }

    private ushort GetOrRegisterMsgId<T>() where T : class
    {
        var t = typeof(T);
        if (idByType.TryGetValue(t, out var id))
            return id;

        ushort newId = nextMsgId++;
        typeById[newId] = t;
        idByType[t] = newId;
        return newId;
    }

    /// <summary>向 Host 发送类型化消息(可靠)</summary>
    public void Send<T>(T msg) where T : class
    {
        SendRaw(BuildPacket(GetOrRegisterMsgId<T>(), msg), reliable: true);
    }

    /// <summary>向指定客户端发送类型化消息(可靠)</summary>
    public void SendTo<T>(int clientId, T msg) where T : class
    {
        SendToRaw(clientId, BuildPacket(GetOrRegisterMsgId<T>(), msg), reliable: true);
    }

    /// <summary>广播类型化消息(可靠)</summary>
    public void Broadcast<T>(T msg, int except = -1) where T : class
    {
        BroadcastRaw(BuildPacket(GetOrRegisterMsgId<T>(), msg), reliable: true, except: except);
    }

    /// <summary>向 Host 发送类型化消息(可选可靠)</summary>
    public void Send<T>(T msg, bool reliable) where T : class
    {
        SendRaw(BuildPacket(GetOrRegisterMsgId<T>(), msg), reliable);
    }

    /// <summary>向指定客户端发送类型化消息(可选可靠)</summary>
    public void SendTo<T>(int clientId, T msg, bool reliable) where T : class
    {
        SendToRaw(clientId, BuildPacket(GetOrRegisterMsgId<T>(), msg), reliable);
    }

    /// <summary>广播类型化消息(可选可靠)</summary>
    public void Broadcast<T>(T msg, bool reliable, int except = -1) where T : class
    {
        BroadcastRaw(BuildPacket(GetOrRegisterMsgId<T>(), msg), reliable, except: except);
    }

    public void On<T>(Action<int, T> handler) where T : class
    {
        var msgId = GetOrRegisterMsgId<T>();

        if (!handlers.TryGetValue(msgId, out var list))
        {
            list = new List<Action<int, object>>();
            handlers[msgId] = list;
        }
        list.Add((clientId, obj) => handler(clientId, (T)obj));
    }

    public void Off<T>(Action<int, T> handler) where T : class
    {
        if (!idByType.TryGetValue(typeof(T), out ushort msgId)) return;
        if (!handlers.TryGetValue(msgId, out var list)) return;

        for (int i = list.Count - 1; i >= 0; i--)
        {
            var existing = list[i];
            if (existing.Target == handler.Target && existing.Method == handler.Method)
                list.RemoveAt(i);
        }
    }

    private byte[] BuildPacket<T>(ushort msgId, T msg) => BuildPacket(msgId, msg as object);

    private byte[] BuildPacket(ushort msgId, object msg)
    {
        var writer = PMR_BinaryWriter.Get();
        PMR_NetSerializer.Write(msg, writer);
        var payload = writer.ToArray();
        PMR_BinaryWriter.Return(writer);

        var packet = new byte[2 + payload.Length];
        packet[0] = (byte)(msgId >> 8);
        packet[1] = (byte)msgId;
        Array.Copy(payload, 0, packet, 2, payload.Length);
        return packet;
    }

    private void DispatchTypedMessage(int clientId, byte[] data)
    {
        if (data == null || data.Length < 2) return;

        ushort msgId = (ushort)((data[0] << 8) | data[1]);
        if (!handlers.TryGetValue(msgId, out var list) || list.Count == 0) return;
        if (!typeById.TryGetValue(msgId, out var type)) return;

        var payload = new byte[data.Length - 2];
        Array.Copy(data, 2, payload, 0, payload.Length);

        object msg;
        try
        {
            var reader = new PMR_BinaryReader(payload);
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

    /// <summary>
    /// 内部用: 直接根据msgId和payload分发消息(不经过传输层包格式, 供PMR_MsgBatcher调用)
    /// </summary>
    internal void InternalDispatchRaw(ushort msgId, byte[] payload)
    {
        if (!handlers.TryGetValue(msgId, out var list) || list.Count == 0) return;
        if (!typeById.TryGetValue(msgId, out var type)) return;

        object msg;
        try
        {
            var reader = new PMR_BinaryReader(payload);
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

    #endregion

    protected override void OnInitSystem()
    {
        var setting = PMR_Framework.Instance.Setting;
        enabledInSetting = setting.enableLocalNet;
        if (!enabledInSetting)
        {
            Debug.Log("[PMR_LocalNet] 未启用 (Setting.enableLocalNet=false)");
            return;
        }

        // 从Setting读取配置
        heartbeatInterval = setting.heartbeatInterval > 0 ? setting.heartbeatInterval : heartbeatInterval;
        heartbeatTimeout = setting.heartbeatTimeout > 0 ? setting.heartbeatTimeout : heartbeatTimeout;

        OnData += DispatchTypedMessage;

        RegisterMsg<HandshakeMsg>(0xFFF0);
        On<HandshakeMsg>(OnHandshake);
        RegisterMsg<HeartbeatPing>(0xFFFE);
        RegisterMsg<HeartbeatPong>(0xFFFD);
        On<HeartbeatPing>(OnHeartbeatPing);
        On<HeartbeatPong>(OnHeartbeatPong);

        // 房间消息
        RegisterMsg<PMR_RoomJoinMsg>(0xFFF1);
        RegisterMsg<PMR_RoomLeaveMsg>(0xFFF2);
        On<PMR_RoomJoinMsg>(OnRoomJoin);
        On<PMR_RoomLeaveMsg>(OnRoomLeave);

        // 场景同步
        RegisterMsg<SceneSyncMsg>(0xFFF4);
        On<SceneSyncMsg>(HandleSceneSyncMsg);

        // 批处理消息
        RegisterMsg<byte[]>(0xFFF3);

        // RPC 内部通道
        OnRpcData += OnRpcRaw;

        // 压缩阈值
        PMR_MsgCompressor.SetThreshold(setting.compressThreshold);

        // 初始化房间管理器和批处理器
        PMR_RoomManager.Init(setting.roomBroadcastPort);
        PMR_MsgBatcher.Init(this);
    }

    private Action<int, byte[]> OnRpcData;

    private void OnRpcRaw(int clientId, byte[] data)
    {
        try
        {
            var sync = PMR_Framework.GetSystem<PMR_NetworkSync>();
            if (sync == null) return;

            var reader = new PMR_BinaryReader(data);
            uint netId = reader.ReadUInt();

            var target = sync.FindObject(netId);
            if (target == null) return;

            // 剩余: methodName + argCount + args
            int consumed = reader.Position;
            var remaining = new byte[data.Length - consumed];
            Buffer.BlockCopy(data, consumed, remaining, 0, remaining.Length);
            target.InternalInvokeRpc(remaining);
        }
        catch { /* 非 RPC 数据, 忽略 */ }
    }

    private void OnHandshake(int _, HandshakeMsg msg)
    {
        LocalClientId = msg.cid;
        lastPingTime = Time.unscaledTime;

        Debug.Log($"[PMR_LocalNet] Host 分配 ClientId={LocalClientId}");
        OnLocalClientIdAssigned?.Invoke(LocalClientId);

        var sync = PMR_Framework.GetSystem<PMR_NetworkSync>();
        if (sync != null) sync.SetAsClient(LocalClientId);
    }

    private void OnHeartbeatPing(int _0, HeartbeatPing _1)
    {
        lastPingTime = Time.unscaledTime;
        SendRaw(BuildPacket(0xFFFD, new HeartbeatPong()));
    }

    private void OnHeartbeatPong(int clientId, HeartbeatPong _)
    {
        clientLastPong[clientId] = Time.unscaledTime;
    }

    private void OnRoomJoin(int clientId, PMR_RoomJoinMsg msg)
    {
        if (role != Role.Host) return;
        var player = new PMR_PlayerInfo
        {
            ip = msg.ip,
            playerId = msg.ip,
            playerName = msg.playerName,
            isHost = false
        };
        PMR_RoomManager.Host?.AddMember(player);
    }

    private void OnRoomLeave(int clientId, PMR_RoomLeaveMsg msg)
    {
        if (role != Role.Host) return;
        PMR_RoomManager.Host?.RemoveMember(msg.ip);
    }

    #region 传输层转发

    private ITransport CreateTransport()
    {
        var mode = PMR_Framework.Instance.Setting.transportMode;
        Debug.Log($"[PMR_LocalNet] 传输模式: {mode}");

        ITransport t;
        switch (mode)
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

            // 握手: 分配 ClientId
            var handshake = BuildPacket(0xFFF0, new HandshakeMsg { cid = clientId });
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
            ClientCount--;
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
        OnRpcData?.Invoke(clientId, data);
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
        if (except >= 0)
        {
            // 逐个发送 (绕过 except)
            for (int i = 1; i <= ClientCount + 10; i++)
            {
                if (i == except) continue;
                if (clientLastPong.ContainsKey(i))
                    transport.Send(i, data, reliable);
            }
        }
        else
        {
            transport.SendAll(data, reliable);
        }
    }

    #endregion

    #region Host / Client

    public void StartHost(int port)
    {
        if (!enabledInSetting) return;
        if (role != Role.None) Disconnect();

        transport = CreateTransport();
        transport.StartServer(port);
        role = Role.Host;

        PMR_RoomManager.SetTransportHost();
        Debug.Log($"[PMR_LocalNet] Host 启动: 端口 {port}");

        var sync = PMR_Framework.GetSystem<PMR_NetworkSync>();
        if (sync != null) sync.SetAsHost();
    }

    public void Connect(string ip, int port)
    {
        if (!enabledInSetting) return;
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
        clientLastPong.Clear();
    }

    protected override void OnDisposeSystem()
    {
        OnData -= DispatchTypedMessage;
        PMR_RoomManager.Shutdown();
        Disconnect();
    }

    #endregion

    public void OnSystemUpdate()
    {
        transport?.Update();
        HeartbeatTick();
        RoomBroadcastTick();
    }

    private void HeartbeatTick()
    {
        if (!enabledInSetting || role == Role.None || transport == null) return;

        heartbeatTimer += Time.unscaledDeltaTime;
        if (heartbeatTimer < heartbeatInterval) return;
        heartbeatTimer = 0f;

        float now = Time.unscaledTime;

        if (role == Role.Host)
        {
            var pingPacket = BuildPacket(0xFFFE, new HeartbeatPing());
            var timeoutClients = new List<int>();

            foreach (var kv in clientLastPong)
            {
                if (now - kv.Value > heartbeatTimeout)
                    timeoutClients.Add(kv.Key);
                else
                    transport.Send(kv.Key, pingPacket);
            }

            foreach (var id in timeoutClients)
            {
                Debug.LogWarning($"[PMR_LocalNet] 客户端 #{id} 心跳超时, 断开连接");
                DisconnectClient(id);
            }
        }
        else if (role == Role.Client)
        {
            if (now - lastPingTime > heartbeatTimeout)
            {
                Debug.LogWarning($"[PMR_LocalNet] 与 Host 心跳超时, 断开连接");
                Disconnect();
            }
        }
    }

    private void DisconnectClient(int clientId)
    {
        clientLastPong.Remove(clientId);
        ClientCount--;
        OnClientDisconnected?.Invoke(clientId);
    }

    #region 房间管理 API

    private float roomBroadcastTimer;

    private void RoomBroadcastTick()
    {
        if (role != Role.Host || !PMR_RoomManager.IsInRoom) return;

        float interval = PMR_Framework.Instance.Setting.roomBroadcastInterval;
        roomBroadcastTimer += Time.unscaledDeltaTime;
        if (roomBroadcastTimer >= interval)
        {
            roomBroadcastTimer = 0f;
            PMR_RoomManager.BroadcastAdvert();
        }
    }

    /// <summary>创建房间(Host)</summary>
    public void CreateRoom(string roomName = "", int maxPlayers = 4)
    {
        PMR_RoomManager.CreateRoom(roomName, maxPlayers);
    }

    /// <summary>关闭房间(Host)</summary>
    public void CloseRoom()
    {
        PMR_RoomManager.CloseRoom();
    }

    /// <summary>开始扫描房间(Client)</summary>
    public void StartRoomScan()
    {
        PMR_RoomManager.StartScan();
    }

    /// <summary>停止扫描房间(Client)</summary>
    public void StopRoomScan()
    {
        PMR_RoomManager.StopScan();
    }

    /// <summary>加入房间(Client)</summary>
    public void JoinRoom(PMR_RoomAdvert advert)
    {
        PMR_RoomManager.JoinRoom(advert);
    }

    /// <summary>离开房间</summary>
    public void LeaveRoom()
    {
        PMR_RoomManager.LeaveRoom();
    }

    /// <summary>房间发现事件</summary>
    public event Action<PMR_RoomAdvert> OnRoomFound
    {
        add => PMR_RoomManager.OnRoomFound += value;
        remove => PMR_RoomManager.OnRoomFound -= value;
    }

    #endregion

    #region 网络场景控制

    /// <summary>Host 切场景, 所有 Client 跟随</summary>
    /// <param name="sceneName">场景名</param>
    /// <param name="additive">true=叠加加载, false=替换当前场景</param>
    /// <param name="delaySeconds">延迟(秒), 给客户端发送数据的时间</param>
    public void LoadSceneNetwork(string sceneName, bool additive = false, float delaySeconds = 0.3f)
    {
        if (role != Role.Host) return;

        var msg = new SceneSyncMsg
        {
            sceneName = sceneName,
            additive = additive
        };

        Broadcast(msg, reliable: true);

        if (delaySeconds > 0f)
        {
            StartCoroutine(DelayedLoadScene(sceneName, additive, delaySeconds));
        }
        else
        {
            LoadSceneInternal(sceneName, additive);
        }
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

    /// <summary>场景加载进度事件 (Client 端)</summary>
    public event Action<float> OnSceneLoadProgress;

    private void HandleSceneSyncMsg(int clientId, SceneSyncMsg msg)
    {
        if (role != Role.Client) return;

        if (msg.additive)
            PMR_Framework.AddScene(msg.sceneName, onProgress: (p) => OnSceneLoadProgress?.Invoke(p),
                onComplete: () => OnSceneLoadProgress?.Invoke(1f));
        else
            PMR_Framework.LoadSceneAsync(msg.sceneName, onProgress: (p) => OnSceneLoadProgress?.Invoke(p),
                onComplete: () => OnSceneLoadProgress?.Invoke(1f));
    }

    [System.Serializable]
    private class SceneSyncMsg
    {
        public string sceneName;
        public bool additive;
    }

    #endregion
}
