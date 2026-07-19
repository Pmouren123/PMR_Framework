using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using PMR;
using UnityEngine;

/// <summary>网络同步行为基类，继承后自动获得 Transform 同步、SyncVar 同步、生命周期回调、所有权判断</summary>
public abstract class PMR_NetMonoBehaviour : MonoBehaviour
{
    [Header("Transform 同步")]
    [SerializeField] private bool syncTransform = true;
    [SerializeField] private float syncInterval = 0.1f;
    [SerializeField] private float positionThreshold = 0.01f;
    [SerializeField] private float rotationThreshold = 0.5f;

    [Header("插值 (仅 Remote 对象生效)")]
    [SerializeField] private PMR_Interpolator interpolator = new PMR_Interpolator();

    [Header("客户端预测")]
    [Tooltip("开启后本地玩家移动立即生效, 并发送到 Host")]
    [SerializeField] private bool enablePrediction = true;
    [Tooltip("与服务器位置偏差大于此值则直接跳转, 小于则平滑调和")]
    [SerializeField] private float reconcileSnapThreshold = 0.5f;
    [Tooltip("调和速度 (值越大越快逼近服务器位置)")]
    [SerializeField] private float reconcileSpeed = 8f;

    private PMR_NetworkIdentity identity;
    private float syncTimer;
    private Vector3 lastPos;
    private Quaternion lastRot;
    private bool networkReady;
    private bool hasPredictedState;

    /// <summary>全局唯一网络ID</summary>
    public uint NetId => identity != null ? identity.NetId : 0;

    /// <summary>拥有者 ClientId (-1=Host)</summary>
    public int OwnerClientId => identity != null ? identity.OwnerClientId : -1;

    /// <summary>当前是否 Host</summary>
    public bool IsServer => PMR_NetworkSync.IsServer;

    /// <summary>当前是否 Client</summary>
    public bool IsClient => PMR_NetworkSync.IsClient;

    /// <summary>是否由本地玩家控制 (Host自己的对象也视为Local)</summary>
    public bool IsLocalPlayer => (PMR_NetworkSync.IsServer && OwnerClientId == -1)
        || (PMR_NetworkSync.LocalClientId >= 0 && OwnerClientId == PMR_NetworkSync.LocalClientId);

    #region RPC

    private class RpcMethodCache
    {
        public MethodInfo method;
        public byte paramCount;
        public Type[] paramTypes;
        public Func<PMR_BinaryReader, object[]> deserializer;
    }

    private Dictionary<string, RpcMethodCache> rpcMethods;
    private static readonly Dictionary<Type, Dictionary<string, RpcMethodCache>> typeRpcCache = new();

    private void CacheRpcMethods()
    {
        var type = GetType();
        if (typeRpcCache.TryGetValue(type, out var cached))
        {
            rpcMethods = cached;
            return;
        }

        rpcMethods = new Dictionary<string, RpcMethodCache>();
        var methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        foreach (var m in methods)
        {
            bool isServer = m.GetCustomAttribute<PMR_ServerRpcAttribute>() != null;
            bool isClient = m.GetCustomAttribute<PMR_ClientRpcAttribute>() != null;
            bool isTarget = m.GetCustomAttribute<PMR_TargetRpcAttribute>() != null;

            if (!isServer && !isClient && !isTarget) continue;

            var paramTypes = m.GetParameters();
            var entry = new RpcMethodCache
            {
                method = m,
                paramCount = (byte)paramTypes.Length,
                paramTypes = new Type[paramTypes.Length],
                deserializer = CompileRpcDeserializer(paramTypes)
            };

            for (int i = 0; i < paramTypes.Length; i++)
                entry.paramTypes[i] = paramTypes[i].ParameterType;

            rpcMethods[m.Name] = entry;
        }

        typeRpcCache[type] = rpcMethods;
    }

    private static Func<PMR_BinaryReader, object[]> CompileRpcDeserializer(ParameterInfo[] parameters)
    {
        if (parameters.Length == 0)
            return r => Array.Empty<object>();

        return r =>
        {
            var args = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                int len = r.ReadUShort();
                var data = r.ReadRaw(len);
                var subReader = new PMR_BinaryReader(data);
                args[i] = PMR_NetSerializer.Read(parameters[i].ParameterType, subReader);
            }
            return args;
        };
    }

    /// <summary>Client 调用, Host 执行</summary>
    public void InvokeServerRpc(string methodName, params object[] args)
    {
        if (!IsClient || IsServer) return;
        SendRpc(0, methodName, args);
    }

    /// <summary>Host 调用, 所有 Client 执行</summary>
    public void InvokeClientRpc(string methodName, params object[] args)
    {
        if (!IsServer) return;
        var lan = PMR_LocalNetMgr.Instance;
        if (lan == null) return;

        var writer = BuildRpcPayload(methodName, args);
        lan.BroadcastRaw(writer.ToArray(), reliable: true);
        PMR_BinaryWriter.Return(writer);

        // Host 端也执行
        InvokeRpcLocal(methodName, args);
    }

    /// <summary>Host 调用, 指定 Client 执行</summary>
    public void InvokeTargetRpc(int targetClientId, string methodName, params object[] args)
    {
        if (!IsServer) return;
        var lan = PMR_LocalNetMgr.Instance;
        if (lan == null) return;

        var writer = BuildRpcPayload(methodName, args);
        lan.SendToRaw(targetClientId, writer.ToArray(), reliable: true);
        PMR_BinaryWriter.Return(writer);
    }

    private void SendRpc(int targetClientId, string methodName, object[] args)
    {
        var lan = PMR_LocalNetMgr.Instance;
        if (lan == null) return;

        var writer = BuildRpcPayload(methodName, args);
        if (targetClientId == 0 && !IsServer)
            lan.SendRaw(writer.ToArray(), reliable: true);
        else
            lan.SendToRaw(targetClientId, writer.ToArray(), reliable: true);
        PMR_BinaryWriter.Return(writer);
    }

    private PMR_BinaryWriter BuildRpcPayload(string methodName, object[] args)
    {
        var writer = PMR_BinaryWriter.Get();
        writer.WriteUInt(NetId);
        writer.WriteString(methodName);

        if (args == null || args.Length == 0)
        {
            writer.WriteByte(0);
        }
        else
        {
            writer.WriteByte((byte)args.Length);
            for (int i = 0; i < args.Length; i++)
            {
                var aw = PMR_BinaryWriter.Get();
                PMR_NetSerializer.Write(args[i], aw);
                var adata = aw.ToArray();
                PMR_BinaryWriter.Return(aw);
                writer.WriteUShort((ushort)adata.Length);
                writer.WriteRaw(adata);
            }
        }
        return writer;
    }

    internal void InternalInvokeRpc(byte[] data)
    {
        if (rpcMethods == null) return;

        var reader = new PMR_BinaryReader(data);
        string methodName = reader.ReadString();

        if (!rpcMethods.TryGetValue(methodName, out var entry))
        {
            Debug.LogError($"[RPC] 对象 {GetType().Name} 上未找到 RPC 方法 '{methodName}'");
            return;
        }

        byte argCount = reader.ReadByte();
        object[] args;

        if (argCount == 0)
        {
            args = Array.Empty<object>();
        }
        else
        {
            args = new object[argCount];
            for (int i = 0; i < argCount; i++)
            {
                int len = reader.ReadUShort();
                var adata = reader.ReadRaw(len);
                var ar = new PMR_BinaryReader(adata);
                args[i] = PMR_NetSerializer.Read(entry.paramTypes[i], ar);
            }
        }

        entry.method.Invoke(this, args);
    }

    private void InvokeRpcLocal(string methodName, object[] args)
    {
        if (rpcMethods != null && rpcMethods.TryGetValue(methodName, out var entry))
            entry.method.Invoke(this, args);
    }

    #endregion

    #region SyncVar

    private class SyncVarFieldCache
    {
        public int index;
        public Type fieldType;
        public Func<object, object> getter;
        public Action<object, object> setter;
        public MethodInfo hookMethod;
        public object lastValue;
    }

    private SyncVarFieldCache[] syncVarFields;
    private static readonly Dictionary<Type, SyncVarFieldCache[]> typeSyncVarCache
        = new Dictionary<Type, SyncVarFieldCache[]>();

    private void CacheSyncVarFields()
    {
        var type = GetType();
        if (typeSyncVarCache.TryGetValue(type, out var cached))
        {
            syncVarFields = cached;
            return;
        }

        var fields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        var list = new List<SyncVarFieldCache>();
        int index = 0;

        foreach (var f in fields)
        {
            var attr = f.GetCustomAttribute<PMR_SyncVarAttribute>();
            if (attr == null) continue;

            var cache = new SyncVarFieldCache
            {
                index = index++,
                fieldType = f.FieldType,
                getter = CompileGetter(type, f),
                setter = CompileSetter(type, f),
                hookMethod = string.IsNullOrEmpty(attr.Hook) ? null
                    : type.GetMethod(attr.Hook, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            };
            list.Add(cache);
        }

        syncVarFields = list.ToArray();
        typeSyncVarCache[type] = syncVarFields;
    }

    private static Func<object, object> CompileGetter(Type ownerType, FieldInfo field)
    {
        var instP = Expression.Parameter(typeof(object), "inst");
        var castInst = Expression.Convert(instP, ownerType);
        var fieldAccess = Expression.Field(castInst, field);
        var castResult = Expression.Convert(fieldAccess, typeof(object));
        return Expression.Lambda<Func<object, object>>(castResult, instP).Compile();
    }

    private static Action<object, object> CompileSetter(Type ownerType, FieldInfo field)
    {
        var instP = Expression.Parameter(typeof(object), "inst");
        var valP = Expression.Parameter(typeof(object), "val");
        var castInst = Expression.Convert(instP, ownerType);
        var castVal = Expression.Convert(valP, field.FieldType);
        var fieldAccess = Expression.Field(castInst, field);
        var assign = Expression.Assign(fieldAccess, castVal);
        return Expression.Lambda<Action<object, object>>(assign, instP, valP).Compile();
    }

    /// <summary>Host 端: 获取发生变化的 SyncVar 字段数据</summary>
    internal List<SyncVarFieldData> InternalGetChangedSyncVars()
    {
        if (syncVarFields == null || syncVarFields.Length == 0) return null;

        var changed = new List<SyncVarFieldData>();
        for (int i = 0; i < syncVarFields.Length; i++)
        {
            var sf = syncVarFields[i];
            var current = sf.getter(this);
            bool dirty;

            if (current is ISyncCollection syncColl)
            {
                dirty = syncColl.IsDirty;
            }
            else if (sf.lastValue != null && sf.lastValue.Equals(current))
            {
                continue;
            }
            else if (sf.lastValue == null && current == null)
            {
                continue;
            }
            else
            {
                dirty = true;
            }

            if (!dirty) continue;

            sf.lastValue = current;

            var writer = PMR_BinaryWriter.Get();

            if (current is ISyncCollection sc)
            {
                writer.WriteByte(1);        // 标记: ISyncCollection
                sc.Serialize(writer);
                sc.ClearDirty();
            }
            else
            {
                writer.WriteByte(0);        // 标记: 普通字段
                PMR_NetSerializer.Write(current, writer);
            }

            changed.Add(new SyncVarFieldData
            {
                fieldIdx = (byte)sf.index,
                data = writer.ToArray()
            });
            PMR_BinaryWriter.Return(writer);
        }
        return changed;
    }

    /// <summary>Client 端: 应用收到的 SyncVar 数据</summary>
    internal void InternalApplySyncVars(List<SyncVarFieldData> fields)
    {
        if (syncVarFields == null || syncVarFields.Length == 0) return;
        if (fields == null || fields.Count == 0) return;

        for (int i = 0; i < fields.Count; i++)
        {
            var fd = fields[i];
            if (fd.fieldIdx >= syncVarFields.Length) continue;

            var sf = syncVarFields[fd.fieldIdx];
            var reader = new PMR_BinaryReader(fd.data);
            byte marker = reader.ReadByte();

            if (marker == 1)
            {
                // ISyncCollection: 直接修改内容, 不调 setter/hook (引用不变)
                var coll = (ISyncCollection)sf.getter(this);
                if (coll != null)
                    coll.Deserialize(reader);
            }
            else
            {
                object newVal;
                try
                {
                    newVal = PMR_NetSerializer.Read(sf.fieldType, reader);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[SyncVar] 反序列化失败 [{GetType().Name}.{fd.fieldIdx}]: {e.Message}");
                    continue;
                }

                sf.setter(this, newVal);
                sf.lastValue = newVal;

                if (sf.hookMethod != null)
                {
                    try { sf.hookMethod.Invoke(this, null); }
                    catch (Exception e) { Debug.LogError($"[SyncVar] Hook 调用失败 [{sf.hookMethod.Name}]: {e.Message}"); }
                }
            }
        }
    }

    #endregion

    protected virtual void Awake()
    {
        identity = GetComponent<PMR_NetworkIdentity>();
        if (identity == null)
            identity = gameObject.AddComponent<PMR_NetworkIdentity>();

        CacheSyncVarFields();
        CacheRpcMethods();
    }

    /// <summary>网络对象生成后回调</summary>
    protected virtual void OnNetworkSpawn() { }

    /// <summary>网络对象销毁前回调</summary>
    protected virtual void OnNetworkDespawn() { }

    /// <summary>本地玩家控制的 Awake (网络就绪后调用一次)</summary>
    protected virtual void LocalAwake() { }

    /// <summary>非本地玩家的 Awake (网络就绪后调用一次)</summary>
    protected virtual void RemoteAwake() { }

    /// <summary>本地玩家控制的 Start (首帧 Update 前调用一次)</summary>
    protected virtual void LocalStart() { }

    /// <summary>非本地玩家的 Start (首帧 Update 前调用一次)</summary>
    protected virtual void RemoteStart() { }

    /// <summary>本地玩家控制的 Update (IsLocalPlayer=true 时每帧调用)</summary>
    protected virtual void LocalUpdate() { }

    /// <summary>非本地玩家的 Update (IsLocalPlayer=false 时每帧调用)</summary>
    protected virtual void RemoteUpdate() { }

    /// <summary>本地玩家控制的 FixedUpdate (IsLocalPlayer=true 时调用)</summary>
    protected virtual void LocalFixedUpdate() { }

    /// <summary>非本地玩家的 FixedUpdate (IsLocalPlayer=false 时调用)</summary>
    protected virtual void RemoteFixedUpdate() { }

    private bool startCalled;

    private void Update()
    {
        if (!networkReady) return;

        if (!startCalled)
        {
            startCalled = true;
            if (IsLocalPlayer)
                LocalStart();
            else
                RemoteStart();
        }

        if (IsLocalPlayer)
        {
            LocalUpdate();
        }
        else
        {
            // 插值平滑 (每帧)
            if (interpolator != null && interpolator.Mode != InterpolationMode.None)
                interpolator.Apply(transform, Time.deltaTime);

            RemoteUpdate();
        }
    }

    private void FixedUpdate()
    {
        if (!networkReady) return;

        if (IsLocalPlayer)
            LocalFixedUpdate();
        else
            RemoteFixedUpdate();
    }

    #region 内部接口 (由 PMR_NetworkSync 调用)

    internal void InternalInit(uint netId, int ownerId, string prefabKey)
    {
        identity.SetIdentity(netId, ownerId);
        identity.PrefabKey = prefabKey;
        PMR_NetworkSync.RegisterNetBehaviour(netId, this);
        networkReady = true;
        OnNetworkSpawn();

        if (IsLocalPlayer)
            LocalAwake();
        else
            RemoteAwake();
    }

    internal void InternalDespawn()
    {
        OnNetworkDespawn();
        PMR_NetworkSync.UnregisterNetBehaviour(NetId);
    }

    internal bool InternalShouldSyncTransform()
    {
        if (!IsServer || !syncTransform) return false;

        syncTimer += Time.deltaTime;
        if (syncTimer < syncInterval) return false;
        syncTimer = 0f;

        var t = transform;
        bool changed = false;

        if (Vector3.Distance(t.position, lastPos) > positionThreshold)
        {
            lastPos = t.position;
            changed = true;
        }

        if (Quaternion.Angle(t.rotation, lastRot) > rotationThreshold)
        {
            lastRot = t.rotation;
            changed = true;
        }

        return changed;
    }

    internal TransformSyncData InternalGetSyncData()
    {
        var t = transform;
        lastPos = t.position;
        lastRot = t.rotation;
        return new TransformSyncData
        {
            netId = NetId,
            posX = t.position.x, posY = t.position.y, posZ = t.position.z,
            rotX = t.rotation.x, rotY = t.rotation.y, rotZ = t.rotation.z, rotW = t.rotation.w
        };
    }

    internal void InternalApplySyncData(TransformSyncData data)
    {
        var pos = new Vector3(data.posX, data.posY, data.posZ);
        var rot = new Quaternion(data.rotX, data.rotY, data.rotZ, data.rotW);

        if (IsLocalPlayer && enablePrediction)
        {
            ReconciliePredictedState(pos, rot);
        }
        else if (interpolator != null && interpolator.Mode != InterpolationMode.None && !IsLocalPlayer)
        {
            interpolator.SetTransform(pos, rot);
        }
        else
        {
            transform.SetPositionAndRotation(pos, rot);
        }

        lastPos = pos;
        lastRot = rot;
    }

    /// <summary>客户端预测调和: 比较本地预测位置与服务器权威位置</summary>
    private void ReconciliePredictedState(Vector3 serverPos, Quaternion serverRot)
    {
        if (!hasPredictedState)
        {
            transform.SetPositionAndRotation(serverPos, serverRot);
            hasPredictedState = true;
            return;
        }

        Vector3 currentPos = transform.position;
        float error = Vector3.Distance(currentPos, serverPos);

        if (error > reconcileSnapThreshold)
        {
            transform.SetPositionAndRotation(serverPos, serverRot);
        }
        else if (error > 0.01f)
        {
            float t = 1f - Mathf.Exp(-reconcileSpeed * Time.deltaTime);
            transform.position = Vector3.Lerp(currentPos, serverPos, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, serverRot, t);
        }
    }

    #endregion
}

/// <summary>SyncVar 字段数据</summary>
[Serializable]
public class SyncVarFieldData
{
    public byte fieldIdx;
    public byte[] data;
}
