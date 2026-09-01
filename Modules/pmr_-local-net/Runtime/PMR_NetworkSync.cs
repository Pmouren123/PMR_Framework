using System;
using System.Collections.Generic;
using PMR;
using PMR_System;
using UnityEngine;

/// <summary>兴趣管理模式</summary>
public enum InterestMode
{
    None,       // 无剔除 (全广播)
    Distance2D, // XY 平面距离
    Distance3D  // XYZ 距离
}

/// <summary>Transform 同步数据结构</summary>
[Serializable]
public struct TransformSyncData
{
    public uint netId;
    public float posX, posY, posZ;
    public float rotX, rotY, rotZ, rotW;
}

/// <summary>网络预制体注册表 (Host直接引用, Client通过key查找)</summary>
public static class PMR_NetworkPrefabs
{
    private static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();

    public static void Register(string key, GameObject prefab)
    {
        if (prefab != null)
            prefabs[key] = prefab;
    }

    public static GameObject Get(string key)
    {
        prefabs.TryGetValue(key, out var p);
        return p;
    }

    public static void Clear()
    {
        prefabs.Clear();
    }
}

/// <summary>网络同步管理器, 负责 GameObject 生成/销毁 + Transform/SyncVar/Interest 管理</summary>
public class PMR_NetworkSync : PMR_BaseSystem, IUpdateSystem
{
    [Header("自动生成玩家")]
    [Tooltip("客户端连入时自动生成, 设为null则不自动生成")]
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private GameObject playerCameraPrefab;
    [SerializeField] private bool cameraAsChild = true;
    [SerializeField] private SyncMode syncMode = SyncMode.Auto;

    [Header("Interest 管理 (距离剔除)")]
    [SerializeField] private InterestMode interestMode = InterestMode.None;
    [Tooltip("默认可见范围, Prefab 上的 visRange > 0 时覆盖此值")]
    [SerializeField] private float defaultVisRange = 50f;

    private readonly Dictionary<uint, PMR_NetMonoBehaviour> spawnedObjects = new Dictionary<uint, PMR_NetMonoBehaviour>();
    private readonly Dictionary<int, uint> clientPlayerMap = new Dictionary<int, uint>();
    private readonly Dictionary<string, GameObject> prefabCache = new Dictionary<string, GameObject>();
    private readonly List<uint> pendingRemoves = new List<uint>();

    // Interest 管理
    private readonly Dictionary<int, Vector3> observerPositions = new Dictionary<int, Vector3>();
    private readonly Dictionary<int, HashSet<uint>> clientVisibleObjects = new Dictionary<int, HashSet<uint>>();
    private readonly HashSet<int> activeClientIds = new HashSet<int>();
    private readonly Dictionary<uint, uint> sceneIdToNetId = new Dictionary<uint, uint>();

    private PMR_LocalNetMgr lan;
    private uint nextNetId = 1;
    private float syncTimer;
    private const float SyncInterval = 0.1f;
    private float predictionTimer;
    private const float PredictionInterval = 0.05f;
    private bool initialized;

    public static bool IsServer { get; private set; }
    public static bool IsClient { get; private set; }
    public static int LocalClientId { get; private set; } = -1;
    public int SpawnedCount => spawnedObjects.Count;

    /// <summary>手动设置某客户端的观察位置 (覆盖自动检测)</summary>
    public void SetObserverPosition(int clientId, Vector3 pos)
    {
        observerPositions[clientId] = pos;
    }

    #region 内置消息类型

    [Serializable] private class SpawnMsg
    {
        public uint nid; public string key;
        public float px, py, pz; public float rx, ry, rz, rw;
        public int oid;
        public uint sid;    // 场景对象ID (0=动态生成对象)
    }

    [Serializable] private class DespawnMsg
    {
        public uint nid;
    }

    [Serializable] private class TransformBatchMsg
    {
        public TransformSyncData[] items;
    }

    [Serializable] private class SyncVarBatchMsg
    {
        public SyncVarObj[] objects;
    }

    [Serializable] private class SyncVarObj
    {
        public uint netId;
        public SyncVarFieldData[] fields;
    }

    [Serializable] private class ClientTransformSyncMsg
    {
        public uint netId;
        public float posX, posY, posZ;
        public float rotX, rotY, rotZ, rotW;
    }

    #endregion

    protected override void OnInitSystem()
    {
        lan = PMR_Framework.GetSystem<PMR_LocalNetMgr>();
        if (lan == null)
        {
            Debug.LogError("[PMR_NetworkSync] PMR_LocalNetMgr 未启用.");
            return;
        }

        if (playerPrefab != null)
        {
            PMR_NetworkPrefabs.Register(playerPrefab.name, playerPrefab);
            RegisterPrefab(playerPrefab);
        }

        lan.RegisterMsg<SpawnMsg>(10);
        lan.RegisterMsg<DespawnMsg>(11);
        lan.RegisterMsg<TransformBatchMsg>(12);
        lan.RegisterMsg<SyncVarBatchMsg>(13);
        lan.RegisterMsg<ClientTransformSyncMsg>(14);

        lan.On<SpawnMsg>(OnSpawnMsg);
        lan.On<DespawnMsg>(OnDespawnMsg);
        lan.On<TransformBatchMsg>(OnTransformBatch);
        lan.On<SyncVarBatchMsg>(OnSyncVarBatch);
        lan.On<ClientTransformSyncMsg>(OnClientTransformSync);

        lan.OnClientConnected += OnRemoteConnected;
        lan.OnClientDisconnected += OnRemoteDisconnected;

        RegisterSceneObjects();
        initialized = true;
    }

    private void RegisterSceneObjects()
    {
        var allIdentities = UnityEngine.Object.FindObjectsOfType<PMR_NetworkIdentity>(true);
        foreach (var identity in allIdentities)
        {
            if (identity.sceneId == 0) continue;

            var behaviour = identity.GetComponent<PMR_NetMonoBehaviour>();
            if (behaviour == null) continue;

            uint netId = nextNetId++;
            behaviour.InternalInit(netId, -1, identity.PrefabKey ?? "SceneObj");
            spawnedObjects[netId] = behaviour;
            sceneIdToNetId[identity.sceneId] = netId;

            Debug.Log($"[PMR_NetworkSync] 注册场景对象 sceneId={identity.sceneId} netId={netId}");
        }

        // 保持 nextNetId 与客户端一致 (客户端也会扫描同一场景)
        if (IsClient)
            nextNetId = 1;
    }

    public void OnSystemUpdate()
    {
        if (!initialized) return;
        if (lan == null) return;

        if (lan.CurrentRole == PMR_LocalNetMgr.Role.Host)
        {
            syncTimer += Time.deltaTime;
            if (syncTimer >= SyncInterval)
            {
                syncTimer = 0f;
                UpdateObserverPositions();
                SyncTransforms();
                SyncSyncVars();
            }
        }
        else if (IsClient)
        {
            SyncPredictedTransforms();
        }
    }

    protected override void OnDisposeSystem()
    {
        if (lan != null)
        {
            lan.OnClientConnected -= OnRemoteConnected;
            lan.OnClientDisconnected -= OnRemoteDisconnected;
        }

        spawnedObjects.Clear();
        clientPlayerMap.Clear();
        prefabCache.Clear();
        PMR_NetworkPrefabs.Clear();
        observerPositions.Clear();
        clientVisibleObjects.Clear();
        activeClientIds.Clear();
        sceneIdToNetId.Clear();
        initialized = false;
        IsServer = false;
        IsClient = false;
        LocalClientId = -1;
    }

    #region 预制体注册

    /// <summary>注册网络预制体 (无需 Resources.Load)</summary>
    public void RegisterPrefab(GameObject prefab)
    {
        if (prefab == null) return;
        prefabCache[prefab.name] = prefab;
        PMR_NetworkPrefabs.Register(prefab.name, prefab);
    }

    #endregion

    #region 生成 / 销毁

    /// <summary>用 GameObject 引用生成网络对象 (Host端)</summary>
    public T SpawnFromPrefab<T>(GameObject prefab, Vector3 position, Quaternion rotation) where T : PMR_NetMonoBehaviour
    {
        return SpawnInternal<T>(prefab, position, rotation, -1);
    }

    public T Spawn<T>(string prefabKey, Vector3 position, Quaternion rotation) where T : PMR_NetMonoBehaviour
    {
        return SpawnInternal<T>(prefabKey, position, rotation, -1);
    }

    /// <summary>通过 netId 查找网络对象</summary>
    public PMR_NetMonoBehaviour FindObject(uint netId)
    {
        spawnedObjects.TryGetValue(netId, out var b);
        return b;
    }

    /// <summary>用 GameObject 直接引用生成</summary>
    private T SpawnInternal<T>(GameObject prefab, Vector3 position, Quaternion rotation, int ownerId) where T : PMR_NetMonoBehaviour
    {
        if (!IsServer || lan == null || lan.CurrentRole != PMR_LocalNetMgr.Role.Host) return null;
        if (prefab == null)
        {
            Debug.LogError("[PMR_NetworkSync] 预制体为 null.");
            return null;
        }

        var go = Instantiate(prefab, position, rotation);
        var behaviour = go.GetComponent<T>();
        if (behaviour == null)
        {
            Debug.LogError($"[PMR_NetworkSync] 预制体 '{prefab.name}' 上未找到 {typeof(T).Name}.");
            Destroy(go);
            return null;
        }

        string prefabKey = prefab.name;
        uint netId = nextNetId++;
        behaviour.InternalInit(netId, ownerId, prefabKey);
        spawnedObjects[netId] = behaviour;

        if (ownerId >= 0)
            clientPlayerMap[ownerId] = netId;

        BroadcastSpawn(netId, prefabKey, position, rotation, ownerId, behaviour);
        return behaviour;
    }

    /// <summary>用 key 查找生成 (兼容旧API, 从注册表/Resources查找)</summary>
    private T SpawnInternal<T>(string prefabKey, Vector3 position, Quaternion rotation, int ownerId) where T : PMR_NetMonoBehaviour
    {
        if (!IsServer || lan == null || lan.CurrentRole != PMR_LocalNetMgr.Role.Host) return null;

        var prefab = GetPrefab(prefabKey);
        if (prefab == null)
        {
            Debug.LogError($"[PMR_NetworkSync] 预制体 '{prefabKey}' 未找到.");
            return null;
        }

        var go = Instantiate(prefab, position, rotation);
        var behaviour = go.GetComponent<T>();
        if (behaviour == null)
        {
            Debug.LogError($"[PMR_NetworkSync] 预制体 '{prefabKey}' 上未找到 {typeof(T).Name}.");
            Destroy(go);
            return null;
        }

        uint netId = nextNetId++;
        behaviour.InternalInit(netId, ownerId, prefabKey);
        spawnedObjects[netId] = behaviour;

        if (ownerId >= 0)
            clientPlayerMap[ownerId] = netId;

        BroadcastSpawn(netId, prefabKey, position, rotation, ownerId, behaviour);
        return behaviour;
    }

    private void BroadcastSpawn(uint netId, string key, Vector3 position, Quaternion rotation, int ownerId, PMR_NetMonoBehaviour behaviour)
    {
        var msg = new SpawnMsg
        {
            nid = netId, key = key,
            px = position.x, py = position.y, pz = position.z,
            rx = rotation.x, ry = rotation.y, rz = rotation.z, rw = rotation.w,
            oid = ownerId
        };

        if (interestMode == InterestMode.None)
        {
            lan.Broadcast(msg);
        }
        else
        {
            float visRange = GetObjectVisRange(behaviour);
            foreach (var clientId in activeClientIds)
            {
                if (ShouldShowToClient(clientId, position, visRange))
                {
                    lan.SendTo(clientId, msg);
                    if (!clientVisibleObjects.ContainsKey(clientId))
                        clientVisibleObjects[clientId] = new HashSet<uint>();
                    clientVisibleObjects[clientId].Add(netId);
                }
            }
        }
    }

    public void Despawn(uint netId)
    {
        if (!IsServer) return;

        if (spawnedObjects.TryGetValue(netId, out var behaviour))
        {
            behaviour.InternalDespawn();
            spawnedObjects.Remove(netId);

            var identity = behaviour.GetComponent<PMR_NetworkIdentity>();
            if (identity != null && identity.sceneId > 0)
            {
                behaviour.gameObject.SetActive(false);
            }
            else
            {
                Destroy(behaviour.gameObject);
            }

            lan.Broadcast(new DespawnMsg { nid = netId });

            foreach (var set in clientVisibleObjects.Values)
                set.Remove(netId);
        }
    }

    public void DespawnAllForClient(int clientId)
    {
        if (!IsServer) return;
        pendingRemoves.Clear();
        foreach (var kv in spawnedObjects)
        {
            if (kv.Value != null && kv.Value.OwnerClientId == clientId)
                pendingRemoves.Add(kv.Key);
        }
        foreach (var netId in pendingRemoves)
            Despawn(netId);
        pendingRemoves.Clear();
    }

    #endregion

    #region Transform 同步

    internal static void RegisterNetBehaviour(uint netId, PMR_NetMonoBehaviour behaviour)
    {
        var instance = PMR_Framework.GetSystem<PMR_NetworkSync>();
        if (instance != null)
            instance.spawnedObjects[netId] = behaviour;
    }

    internal static void UnregisterNetBehaviour(uint netId)
    {
        var instance = PMR_Framework.GetSystem<PMR_NetworkSync>();
        instance?.spawnedObjects.Remove(netId);
    }

    private void SyncTransforms()
    {
        var batch = new List<TransformSyncData>();
        foreach (var kv in spawnedObjects)
        {
            var b = kv.Value;
            if (b == null)
            {
                pendingRemoves.Add(kv.Key);
                continue;
            }
            if (b.InternalShouldSyncTransform())
                batch.Add(b.InternalGetSyncData());
        }

        foreach (var id in pendingRemoves)
            spawnedObjects.Remove(id);
        pendingRemoves.Clear();

        if (batch.Count == 0) return;

        if (interestMode == InterestMode.None)
        {
            lan.Broadcast(new TransformBatchMsg { items = batch.ToArray() }, reliable: false);
        }
        else
        {
            foreach (var clientId in activeClientIds)
            {
                var visible = FilterVisible(clientId, batch);
                if (visible.Count > 0)
                    lan.SendTo(clientId, new TransformBatchMsg { items = visible.ToArray() }, reliable: false);
            }
        }
    }

    #endregion

    #region SyncVar 同步

    private void SyncSyncVars()
    {
        var allChanged = new List<SyncVarObj>();
        foreach (var kv in spawnedObjects)
        {
            var b = kv.Value;
            if (b == null) continue;

            var changed = b.InternalGetChangedSyncVars();
            if (changed == null || changed.Count == 0) continue;

            allChanged.Add(new SyncVarObj { netId = b.NetId, fields = changed.ToArray() });
        }

        if (allChanged.Count == 0) return;

        if (interestMode == InterestMode.None)
        {
            lan.Broadcast(new SyncVarBatchMsg { objects = allChanged.ToArray() });
        }
        else
        {
            foreach (var clientId in activeClientIds)
            {
                var visible = new List<SyncVarObj>();
                foreach (var obj in allChanged)
                {
                    if (IsVisibleToClient(clientId, obj.netId))
                        visible.Add(obj);
                }
                if (visible.Count > 0)
                    lan.SendTo(clientId, new SyncVarBatchMsg { objects = visible.ToArray() });
            }
        }
    }

    private void OnSyncVarBatch(int clientId, SyncVarBatchMsg msg)
    {
        if (msg.objects == null) return;
        foreach (var obj in msg.objects)
        {
            if (spawnedObjects.TryGetValue(obj.netId, out var behaviour) && behaviour != null)
            {
                var list = new List<SyncVarFieldData>(obj.fields);
                behaviour.InternalApplySyncVars(list);
            }
        }
    }

    private void SyncPredictedTransforms()
    {
        predictionTimer += Time.deltaTime;
        if (predictionTimer < PredictionInterval) return;
        predictionTimer = 0f;

        foreach (var kv in spawnedObjects)
        {
            var b = kv.Value;
            if (b == null || !b.IsLocalPlayer) continue;

            var t = b.transform;
            lan.Send(new ClientTransformSyncMsg
            {
                netId = b.NetId,
                posX = t.position.x, posY = t.position.y, posZ = t.position.z,
                rotX = t.rotation.x, rotY = t.rotation.y, rotZ = t.rotation.z, rotW = t.rotation.w
            });
        }
    }

    private void OnClientTransformSync(int clientId, ClientTransformSyncMsg msg)
    {
        if (!IsServer || lan.CurrentRole != PMR_LocalNetMgr.Role.Host) return;

        if (spawnedObjects.TryGetValue(msg.netId, out var behaviour) && behaviour != null)
        {
            if (behaviour.OwnerClientId != clientId) return;

            var pos = new Vector3(msg.posX, msg.posY, msg.posZ);
            var rot = new Quaternion(msg.rotX, msg.rotY, msg.rotZ, msg.rotW);
            behaviour.transform.SetPositionAndRotation(pos, rot);
        }
    }

    #endregion

    #region 消息处理

    private void OnSpawnMsg(int clientId, SpawnMsg msg)
    {
        if (lan.CurrentRole == PMR_LocalNetMgr.Role.Host) return;

        PMR_NetMonoBehaviour behaviour;

        if (msg.sid > 0)
        {
            var identities = UnityEngine.Object.FindObjectsOfType<PMR_NetworkIdentity>(true);
            PMR_NetworkIdentity match = null;
            foreach (var id in identities)
            {
                if (id.sceneId == msg.sid) { match = id; break; }
            }

            if (match == null)
            {
                Debug.LogError($"[PMR_NetworkSync] Client 上未找到场景对象 sceneId={msg.sid}");
                return;
            }

            behaviour = match.GetComponent<PMR_NetMonoBehaviour>();
            if (behaviour == null)
            {
                Debug.LogError($"[PMR_NetworkSync] 场景对象 sceneId={msg.sid} 上未找到 PMR_NetMonoBehaviour");
                return;
            }

            match.transform.SetPositionAndRotation(
                new Vector3(msg.px, msg.py, msg.pz),
                new Quaternion(msg.rx, msg.ry, msg.rz, msg.rw));
        }
        else
        {
            // 优先从静态注册表查找, 其次 Resources.Load
            var prefab = GetPrefab(msg.key);
            if (prefab == null)
            {
                Debug.LogError($"[PMR_NetworkSync] Client 预制体 '{msg.key}' 未找到.");
                return;
            }

            var go = Instantiate(prefab, new Vector3(msg.px, msg.py, msg.pz),
                new Quaternion(msg.rx, msg.ry, msg.rz, msg.rw));
            behaviour = go.GetComponent<PMR_NetMonoBehaviour>();
            if (behaviour == null)
            {
                Debug.LogError($"[PMR_NetworkSync] Client 预制体 '{msg.key}' 上未找到 PMR_NetMonoBehaviour.");
                Destroy(go);
                return;
            }
        }

        behaviour.InternalInit(msg.nid, msg.oid, msg.key);
        spawnedObjects[msg.nid] = behaviour;

        if (msg.oid == LocalClientId)
            SetupLocalPlayerCamera(behaviour.gameObject);
    }

    private void OnDespawnMsg(int clientId, DespawnMsg msg)
    {
        if (spawnedObjects.TryGetValue(msg.nid, out var behaviour) && behaviour != null)
        {
            var identity = behaviour.GetComponent<PMR_NetworkIdentity>();
            if (identity != null && identity.sceneId > 0)
            {
                behaviour.InternalDespawn();
                behaviour.gameObject.SetActive(false);
            }
            else
            {
                behaviour.InternalDespawn();
                Destroy(behaviour.gameObject);
            }
        }
        spawnedObjects.Remove(msg.nid);
    }

    private void OnTransformBatch(int clientId, TransformBatchMsg msg)
    {
        if (msg.items == null) return;
        foreach (var data in msg.items)
        {
            if (spawnedObjects.TryGetValue(data.netId, out var behaviour) && behaviour != null)
                behaviour.InternalApplySyncData(data);
        }
    }

    #endregion

    #region Interest 管理 (距离剔除)

    private void UpdateObserverPositions()
    {
        if (interestMode == InterestMode.None) return;

        foreach (var kv in spawnedObjects)
        {
            var b = kv.Value;
            if (b == null || b.OwnerClientId < 0) continue;

            int cid = b.OwnerClientId;
            if (!observerPositions.ContainsKey(cid))
                observerPositions[cid] = b.transform.position;
        }

        UpdateClientVisibility();
    }

    private void UpdateClientVisibility()
    {
        foreach (var clientId in activeClientIds)
        {
            if (!observerPositions.TryGetValue(clientId, out var obsPos))
                continue;

            if (!clientVisibleObjects.TryGetValue(clientId, out var visibleSet))
            {
                visibleSet = new HashSet<uint>();
                clientVisibleObjects[clientId] = visibleSet;
            }

            var newVisible = new HashSet<uint>();

            foreach (var kv in spawnedObjects)
            {
                var b = kv.Value;
                if (b == null) continue;

                float visRange = GetObjectVisRange(b);
                if (InRange(obsPos, b.transform.position, visRange))
                    newVisible.Add(kv.Key);
            }

            foreach (var netId in newVisible)
            {
                if (!visibleSet.Contains(netId))
                    SendSpawnToClient(clientId, netId);
            }

            var left = new List<uint>();
            foreach (var netId in visibleSet)
            {
                if (!newVisible.Contains(netId))
                    left.Add(netId);
            }
            foreach (var netId in left)
                SendDespawnToClient(clientId, netId);

            clientVisibleObjects[clientId] = newVisible;
        }
    }

    private void SendSpawnToClient(int clientId, uint netId)
    {
        if (!spawnedObjects.TryGetValue(netId, out var b) || b == null) return;

        var t = b.transform;
        var identity = b.GetComponent<PMR_NetworkIdentity>();
        lan.SendTo(clientId, new SpawnMsg
        {
            nid = b.NetId,
            key = identity.PrefabKey,
            px = t.position.x, py = t.position.y, pz = t.position.z,
            rx = t.rotation.x, ry = t.rotation.y, rz = t.rotation.z, rw = t.rotation.w,
            oid = b.OwnerClientId,
            sid = identity != null ? identity.sceneId : 0
        });
    }

    private void SendDespawnToClient(int clientId, uint netId)
    {
        lan.SendTo(clientId, new DespawnMsg { nid = netId });
    }

    private bool ShouldShowToClient(int clientId, Vector3 objPos, float visRange)
    {
        if (visRange <= 0) return true;
        if (!observerPositions.TryGetValue(clientId, out var obsPos)) return true;
        return InRange(obsPos, objPos, visRange);
    }

    private bool IsVisibleToClient(int clientId, uint netId)
    {
        if (interestMode == InterestMode.None) return true;
        if (!clientVisibleObjects.TryGetValue(clientId, out var set)) return false;
        return set.Contains(netId);
    }

    private List<TransformSyncData> FilterVisible(int clientId, List<TransformSyncData> batch)
    {
        var result = new List<TransformSyncData>();
        if (!clientVisibleObjects.TryGetValue(clientId, out var visibleSet)) return result;

        foreach (var data in batch)
        {
            if (visibleSet.Contains(data.netId))
                result.Add(data);
        }
        return result;
    }

    private float GetObjectVisRange(PMR_NetMonoBehaviour behaviour)
    {
        if (behaviour == null) return defaultVisRange;

        var identity = behaviour.GetComponent<PMR_NetworkIdentity>();
        if (identity != null && identity.visRange > 0) return identity.visRange;

        return defaultVisRange;
    }

    private bool InRange(Vector3 a, Vector3 b, float range)
    {
        if (range <= 0) return true;

        if (interestMode == InterestMode.Distance2D)
        {
            float dx = a.x - b.x;
            float dy = a.y - b.y;
            return dx * dx + dy * dy <= range * range;
        }

        float dx3 = a.x - b.x;
        float dy3 = a.y - b.y;
        float dz3 = a.z - b.z;
        return dx3 * dx3 + dy3 * dy3 + dz3 * dz3 <= range * range;
    }

    #endregion

    #region 连接事件

    private void OnRemoteConnected(int clientId)
    {
        if (lan.CurrentRole != PMR_LocalNetMgr.Role.Host) return;

        activeClientIds.Add(clientId);
        clientVisibleObjects[clientId] = new HashSet<uint>();

        foreach (var kv in spawnedObjects)
        {
            var behaviour = kv.Value;
            if (behaviour == null) continue;

            var t = behaviour.transform;
            float visRange = GetObjectVisRange(behaviour);

            if (interestMode == InterestMode.None || visRange <= 0)
            {
                var identity = behaviour.GetComponent<PMR_NetworkIdentity>();
                lan.SendTo(clientId, new SpawnMsg
                {
                    nid = behaviour.NetId,
                    key = identity.PrefabKey,
                    px = t.position.x, py = t.position.y, pz = t.position.z,
                    rx = t.rotation.x, ry = t.rotation.y, rz = t.rotation.z, rw = t.rotation.w,
                    oid = behaviour.OwnerClientId,
                    sid = identity != null ? identity.sceneId : 0
                });
            }
        }

        var syncVarObjects = new List<SyncVarObj>();
        foreach (var kv in spawnedObjects)
        {
            var b = kv.Value;
            if (b == null) continue;

            var changed = b.InternalGetChangedSyncVars();
            if (changed != null && changed.Count > 0)
            {
                syncVarObjects.Add(new SyncVarObj { netId = b.NetId, fields = changed.ToArray() });
            }
        }
        if (syncVarObjects.Count > 0)
            lan.SendTo(clientId, new SyncVarBatchMsg { objects = syncVarObjects.ToArray() });

        // 自动生成玩家 (syncMode=Auto 且已拖入playerPrefab)
        bool autoSpawn = syncMode == SyncMode.Auto;
        if (autoSpawn && playerPrefab != null)
        {
            var spawnPos = GetSpawnPosition();
            var player = SpawnInternal<PMR_NetMonoBehaviour>(playerPrefab, spawnPos, Quaternion.identity, clientId);
            if (player != null)
                Debug.Log($"[PMR_NetworkSync] AutoSpawn 客户端 #{clientId} -> {spawnPos}");
        }
    }

    private void OnRemoteDisconnected(int clientId)
    {
        activeClientIds.Remove(clientId);
        observerPositions.Remove(clientId);
        clientVisibleObjects.Remove(clientId);

        if (clientPlayerMap.TryGetValue(clientId, out var netId))
        {
            Despawn(netId);
            clientPlayerMap.Remove(clientId);
        }
        DespawnAllForClient(clientId);
    }

    #endregion

    #region 预制体获取

    /// <summary>获取预制体: 先查注册表, 后查 Resources/NetworkPrefabs/</summary>
    private GameObject GetPrefab(string key)
    {
        // 1. 静态注册表 (来自模块配置直接引用)
        var p = PMR_NetworkPrefabs.Get(key);
        if (p != null) return p;

        // 2. 本地缓存
        if (prefabCache.TryGetValue(key, out var cached) && cached != null)
            return cached;

        // 3. Resources 回退
        var path = $"NetworkPrefabs/{key}";
        var prefab = Resources.Load<GameObject>(path);
        if (prefab != null)
            prefabCache[key] = prefab;

        return prefab;
    }

    #endregion

    #region 角色切换

    private int nextSpawnIndex;

    /// <summary>从场景中获取出生点位置 (循环分配)</summary>
    private Vector3 GetSpawnPosition()
    {
        var spawns = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>(true);
        var points = new List<IPlayerSpawnPoint>();
        foreach (var mb in spawns)
        {
            if (mb is IPlayerSpawnPoint sp)
                points.Add(sp);
        }

        if (points.Count == 0)
        {
            Debug.LogWarning("[PMR_NetworkSync] 场景中无 PlayerSpawn, 使用 Vector3.zero 出生");
            return Vector3.zero;
        }
        var pos = points[nextSpawnIndex % points.Count].Position;
        nextSpawnIndex++;
        return pos;
    }

    public void SetAsHost()
    {
        IsServer = true;
        IsClient = false;
        LocalClientId = -1;

        bool autoSpawn = syncMode == SyncMode.Auto;
        if (autoSpawn && playerPrefab != null)
        {
            var spawnPos = GetSpawnPosition();
            var player = SpawnInternal<PMR_NetMonoBehaviour>(playerPrefab, spawnPos, Quaternion.identity, -1);
            if (player != null)
            {
                SetupLocalPlayerCamera(player.gameObject);
                Debug.Log($"[PMR_NetworkSync] AutoSpawn Host -> {spawnPos}");
            }
        }
    }

    public void SetAsClient(int localId)
    {
        IsServer = false;
        IsClient = true;
        LocalClientId = localId;
    }

    private void SetupLocalPlayerCamera(GameObject player)
    {
        if (player == null) return;

        if (playerCameraPrefab == null)
        {
            Camera childCamera = player.GetComponentInChildren<Camera>(true);
            if (childCamera != null)
                childCamera.gameObject.SetActive(true);
            return;
        }

        Transform parent = cameraAsChild ? player.transform : null;
        Vector3 position = cameraAsChild ? Vector3.zero : player.transform.position;
        Quaternion rotation = cameraAsChild ? Quaternion.identity : player.transform.rotation;
        GameObject cameraObject = Instantiate(playerCameraPrefab, position, rotation, parent);
        if (cameraAsChild)
            cameraObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    #endregion
}
