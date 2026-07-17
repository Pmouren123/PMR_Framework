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

    #endregion

    protected override void OnInitSystem()
    {
        enabledInSetting = PMR_Framework.Instance.Setting.enableLocalNet;
        if (!enabledInSetting)
        {
            Debug.Log("[PMR_LocalNet] 未启用 (Setting.enableLocalNet=false)");
            return;
        }

        OnData += DispatchTypedMessage;

        RegisterMsg<HandshakeMsg>(0xFFF0);
        On<HandshakeMsg>(OnHandshake);
        RegisterMsg<HeartbeatPing>(0xFFFE);
        RegisterMsg<HeartbeatPong>(0xFFFD);
        On<HeartbeatPing>(OnHeartbeatPing);
        On<HeartbeatPong>(OnHeartbeatPong);

        // RPC 内部通道
        OnRpcData += OnRpcRaw;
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

    #region 传输层转发

    private ITransport CreateTransport()
    {
        var mode = PMR_Framework.Instance.Setting.transportMode;
        Debug.Log($"[PMR_LocalNet] 传输模式: {mode}");

        ITransport t = mode == TransportMode.Udp ? new UdpTransport() : (ITransport)new TcpTransport();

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
        Disconnect();
    }

    #endregion

    public void OnSystemUpdate()
    {
        transport?.Update();
        HeartbeatTick();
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
}
