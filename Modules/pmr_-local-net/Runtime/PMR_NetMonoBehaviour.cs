using System;
using System.Collections.Generic;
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

    private sealed class RpcRegistration
    {
        public byte ParameterCount;
        public Func<PMR_BinaryReader, object[]> Deserialize;
        public Action<PMR_NetMonoBehaviour, object[]> Invoke;
    }

    private Dictionary<string, RpcRegistration> rpcMethods;
    private static readonly Dictionary<Type, Dictionary<string, RpcRegistration>> registeredRpcMethods = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistrations()
    {
        registeredRpcMethods.Clear();
        registeredSyncVars.Clear();
    }

    public static void RegisterRpc<T>(string methodName, Action<T> invoke)
        where T : PMR_NetMonoBehaviour
    {
        RegisterRpc<T>(methodName, 0, _ => Array.Empty<object>(),
            (target, _) => invoke(target));
    }

    public static void RegisterRpc<T, T1>(string methodName, Action<T, T1> invoke)
        where T : PMR_NetMonoBehaviour
    {
        RegisterRpc<T>(methodName, 1,
            reader => new object[] { ReadRpcArgument<T1>(reader) },
            (target, args) => invoke(target, (T1)args[0]));
    }

    public static void RegisterRpc<T, T1, T2>(string methodName, Action<T, T1, T2> invoke)
        where T : PMR_NetMonoBehaviour
    {
        RegisterRpc<T>(methodName, 2,
            reader => new object[] { ReadRpcArgument<T1>(reader), ReadRpcArgument<T2>(reader) },
            (target, args) => invoke(target, (T1)args[0], (T2)args[1]));
    }

    public static void RegisterRpc<T, T1, T2, T3>(string methodName, Action<T, T1, T2, T3> invoke)
        where T : PMR_NetMonoBehaviour
    {
        RegisterRpc<T>(methodName, 3,
            reader => new object[]
            {
                ReadRpcArgument<T1>(reader),
                ReadRpcArgument<T2>(reader),
                ReadRpcArgument<T3>(reader)
            },
            (target, args) => invoke(target, (T1)args[0], (T2)args[1], (T3)args[2]));
    }

    public static void RegisterRpc<T>(string methodName, byte parameterCount,
        Func<PMR_BinaryReader, object[]> deserialize, Action<T, object[]> invoke)
        where T : PMR_NetMonoBehaviour
    {
        if (string.IsNullOrEmpty(methodName)) throw new ArgumentException("RPC name is required.", nameof(methodName));
        if (deserialize == null) throw new ArgumentNullException(nameof(deserialize));
        if (invoke == null) throw new ArgumentNullException(nameof(invoke));

        Type ownerType = typeof(T);
        if (!registeredRpcMethods.TryGetValue(ownerType, out Dictionary<string, RpcRegistration> registrations))
        {
            registrations = new Dictionary<string, RpcRegistration>(StringComparer.Ordinal);
            registeredRpcMethods.Add(ownerType, registrations);
        }

        registrations[methodName] = new RpcRegistration
        {
            ParameterCount = parameterCount,
            Deserialize = deserialize,
            Invoke = (target, args) =>
            {
                if (target is T typedTarget)
                    invoke(typedTarget, args);
            }
        };
    }

    private static T ReadRpcArgument<T>(PMR_BinaryReader reader)
    {
        int length = reader.ReadUShort();
        return PMR_NetSerializer.Read<T>(new PMR_BinaryReader(reader.ReadRaw(length)));
    }

    private void LoadRegisteredRpcMethods()
    {
        registeredRpcMethods.TryGetValue(GetType(), out rpcMethods);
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
        if (argCount != entry.ParameterCount)
        {
            Debug.LogError($"[RPC] Argument count mismatch for '{methodName}'.");
            return;
        }

        entry.Invoke(this, entry.Deserialize(reader));
    }

    private void InvokeRpcLocal(string methodName, object[] args)
    {
        if (rpcMethods != null && rpcMethods.TryGetValue(methodName, out var entry))
            entry.Invoke(this, args ?? Array.Empty<object>());
    }

    #endregion

    #region SyncVar

    private sealed class SyncVarRegistration
    {
        public Func<PMR_NetMonoBehaviour, object> Getter;
        public Action<PMR_NetMonoBehaviour, object> Setter;
        public Func<PMR_BinaryReader, object> Read;
        public Action<PMR_NetMonoBehaviour> Hook;
    }

    private sealed class SyncVarState
    {
        public SyncVarRegistration Registration;
        public object LastValue;
    }

    private SyncVarState[] syncVarFields;
    private static readonly Dictionary<Type, List<SyncVarRegistration>> registeredSyncVars = new();

    public static void RegisterSyncVar<T, TValue>(Func<T, TValue> getter, Action<T, TValue> setter,
        Action<T> hook = null)
        where T : PMR_NetMonoBehaviour
    {
        if (getter == null) throw new ArgumentNullException(nameof(getter));
        if (setter == null) throw new ArgumentNullException(nameof(setter));

        Type ownerType = typeof(T);
        if (!registeredSyncVars.TryGetValue(ownerType, out List<SyncVarRegistration> registrations))
        {
            registrations = new List<SyncVarRegistration>();
            registeredSyncVars.Add(ownerType, registrations);
        }

        registrations.Add(new SyncVarRegistration
        {
            Getter = target => target is T typedTarget ? getter(typedTarget) : null,
            Setter = (target, value) =>
            {
                if (target is T typedTarget)
                    setter(typedTarget, (TValue)value);
            },
            Read = reader => PMR_NetSerializer.Read<TValue>(reader),
            Hook = hook == null
                ? null
                : target =>
                {
                    if (target is T typedTarget)
                        hook(typedTarget);
                }
        });
    }

    private void LoadRegisteredSyncVars()
    {
        if (!registeredSyncVars.TryGetValue(GetType(), out List<SyncVarRegistration> registrations))
        {
            syncVarFields = Array.Empty<SyncVarState>();
            return;
        }

        syncVarFields = new SyncVarState[registrations.Count];
        for (int i = 0; i < registrations.Count; i++)
            syncVarFields[i] = new SyncVarState { Registration = registrations[i] };
    }

    /// <summary>Host 端: 获取发生变化的 SyncVar 字段数据</summary>
    internal List<SyncVarFieldData> InternalGetChangedSyncVars()
    {
        if (syncVarFields == null || syncVarFields.Length == 0) return null;

        var changed = new List<SyncVarFieldData>();
        for (int i = 0; i < syncVarFields.Length; i++)
        {
            SyncVarState state = syncVarFields[i];
            SyncVarRegistration registration = state.Registration;
            var current = registration.Getter(this);
            bool dirty;

            if (current is ISyncCollection syncColl)
            {
                dirty = syncColl.IsDirty;
            }
            else if (state.LastValue != null && state.LastValue.Equals(current))
            {
                continue;
            }
            else if (state.LastValue == null && current == null)
            {
                continue;
            }
            else
            {
                dirty = true;
            }

            if (!dirty) continue;

            state.LastValue = current;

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
                fieldIdx = (byte)i,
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

            SyncVarState state = syncVarFields[fd.fieldIdx];
            SyncVarRegistration registration = state.Registration;
            var reader = new PMR_BinaryReader(fd.data);
            byte marker = reader.ReadByte();

            if (marker == 1)
            {
                // ISyncCollection: 直接修改内容, 不调 setter/hook (引用不变)
                var coll = registration.Getter(this) as ISyncCollection;
                if (coll != null)
                    coll.Deserialize(reader);
            }
            else
            {
                object newVal;
                try
                {
                    newVal = registration.Read(reader);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[SyncVar] 反序列化失败 [{GetType().Name}.{fd.fieldIdx}]: {e.Message}");
                    continue;
                }

                registration.Setter(this, newVal);
                state.LastValue = newVal;

                if (registration.Hook != null)
                {
                    try { registration.Hook(this); }
                    catch (Exception e) { Debug.LogError($"[SyncVar] Hook failed: {e.Message}"); }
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

        LoadRegisteredSyncVars();
        LoadRegisteredRpcMethods();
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
