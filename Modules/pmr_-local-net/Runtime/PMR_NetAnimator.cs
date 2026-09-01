using System;
using System.Collections.Generic;
using PMR;
using UnityEngine;

/// <summary>
/// Animator 参数自动同步组件
/// 挂在 PMR_NetMonoBehaviour 子类所在对象上即可
/// </summary>
public class PMR_NetAnimator : MonoBehaviour
{
    [Tooltip("留空自动获取同对象上的 Animator")]
    [SerializeField] private Animator target;
    [SerializeField] private float syncInterval = 0.1f;
    [Tooltip("留空则同步所有 Float/Int/Bool 参数")]
    [SerializeField] private List<string> syncedParams = new();

    private Animator anim;
    private PMR_NetMonoBehaviour netBehaviour;
    private PMR_LocalNetMgr lan;

    private float timer;
    private readonly Dictionary<string, float> lastFloatVals = new();
    private readonly Dictionary<string, int> lastIntVals = new();
    private readonly Dictionary<string, bool> lastBoolVals = new();

    // 全局: netId -> 实例, 收到消息时分发
    private static readonly Dictionary<uint, PMR_NetAnimator> instances = new();
    private static bool msgRegistered;

    [Serializable]
    private class AnimSyncMsg
    {
        public uint netId;
        public AnimParamEntry[] entries;
    }

    [Serializable]
    private class AnimParamEntry
    {
        public string name;
        public byte type;  // 0=Float, 1=Int, 2=Bool
        public float fVal;
        public int iVal;
        public bool bVal;
    }

    private void Awake()
    {
        anim = target != null ? target : GetComponent<Animator>();
        netBehaviour = GetComponentInParent<PMR_NetMonoBehaviour>();
    }

    private void OnEnable()
    {
        if (!msgRegistered)
        {
            lan = PMR_Framework.GetSystem<PMR_LocalNetMgr>();
            if (lan != null)
            {
                lan.On<AnimSyncMsg>(OnAnimSync);
                msgRegistered = true;
            }
        }
    }

    private void Start()
    {
        if (netBehaviour != null && netBehaviour.NetId > 0)
            instances[netBehaviour.NetId] = this;
    }

    private void Update()
    {
        if (anim == null || netBehaviour == null) return;
        if (!netBehaviour.IsServer) return;

        timer += Time.deltaTime;
        if (timer < syncInterval) return;
        timer = 0f;

        SyncParams();
    }

    private void SyncParams()
    {
        var changed = new List<AnimParamEntry>();
        var filter = syncedParams.Count > 0 ? new HashSet<string>(syncedParams) : null;

        foreach (var param in anim.parameters)
        {
            if (filter != null && !filter.Contains(param.name))
                continue;

            var entry = CaptureParam(param);
            if (entry != null)
                changed.Add(entry);
        }

        if (changed.Count == 0) return;

        lan = PMR_Framework.GetSystem<PMR_LocalNetMgr>();
        if (lan == null) return;

        lan.Broadcast(new AnimSyncMsg
        {
            netId = netBehaviour.NetId,
            entries = changed.ToArray()
        });
    }

    private AnimParamEntry CaptureParam(AnimatorControllerParameter param)
    {
        return param.type switch
        {
            AnimatorControllerParameterType.Float =>
                CheckFloat(param.name, anim.GetFloat(param.nameHash), out var fVal)
                    ? new AnimParamEntry { name = param.name, type = 0, fVal = fVal }
                    : null,
            AnimatorControllerParameterType.Int =>
                CheckInt(param.name, anim.GetInteger(param.nameHash), out var iVal)
                    ? new AnimParamEntry { name = param.name, type = 1, iVal = iVal }
                    : null,
            AnimatorControllerParameterType.Bool =>
                CheckBool(param.name, anim.GetBool(param.nameHash), out var bVal)
                    ? new AnimParamEntry { name = param.name, type = 2, bVal = bVal }
                    : null,
            _ => null
        };
    }

    private bool CheckFloat(string name, float val, out float outVal)
    {
        outVal = val;
        if (!lastFloatVals.TryGetValue(name, out var prev)) { lastFloatVals[name] = val; return true; }
        if (Mathf.Abs(prev - val) < 0.001f) return false;
        lastFloatVals[name] = val;
        return true;
    }

    private bool CheckInt(string name, int val, out int outVal)
    {
        outVal = val;
        if (!lastIntVals.TryGetValue(name, out var prev)) { lastIntVals[name] = val; return true; }
        if (prev == val) return false;
        lastIntVals[name] = val;
        return true;
    }

    private bool CheckBool(string name, bool val, out bool outVal)
    {
        outVal = val;
        if (!lastBoolVals.TryGetValue(name, out var prev)) { lastBoolVals[name] = val; return true; }
        if (prev == val) return false;
        lastBoolVals[name] = val;
        return true;
    }

    private static void OnAnimSync(int clientId, AnimSyncMsg msg)
    {
        if (!instances.TryGetValue(msg.netId, out var target)) return;
        if (target.anim == null) return;

        foreach (var entry in msg.entries)
        {
            switch (entry.type)
            {
                case 0: target.anim.SetFloat(entry.name, entry.fVal); break;
                case 1: target.anim.SetInteger(entry.name, entry.iVal); break;
                case 2: target.anim.SetBool(entry.name, entry.bVal); break;
            }
        }
    }

    private void OnDestroy()
    {
        if (netBehaviour != null)
            instances.Remove(netBehaviour.NetId);
    }
}
