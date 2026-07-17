using System;
using System.Collections.Generic;
using PMR;
using UnityEngine;

/// <summary>Animator 参数自动同步组件，挂到 PMR_NetMonoBehaviour 所在对象上即可</summary>
[RequireComponent(typeof(PMR_NetMonoBehaviour))]
public class PMR_NetAnimator : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private float syncInterval = 0.1f;
    [Tooltip("留空则同步所有 Float/Int/Bool 参数")]
    [SerializeField] private string[] syncedParams;

    private PMR_NetMonoBehaviour netBehaviour;
    private PMR_LocalNetMgr lan;
    private float timer;
    private readonly Dictionary<string, ParamSnapshot> lastSnapshot = new Dictionary<string, ParamSnapshot>();

    private static bool registered;

    #region 消息类型

    [Serializable]
    private struct ParamEntry
    {
        public string n;  // name
        public byte t;    // 0=Float, 1=Int, 2=Bool
        public float f;
        public int i;
        public bool b;
    }

    [Serializable]
    private class AnimSyncMsg
    {
        public uint nid;           // netId
        public ParamEntry[] p;     // params
    }

    private struct ParamSnapshot
    {
        public byte type;
        public float fVal;
        public int iVal;
        public bool bVal;
    }

    #endregion

    private void Awake()
    {
        netBehaviour = GetComponent<PMR_NetMonoBehaviour>();
        if (animator == null)
            animator = GetComponent<Animator>();
    }

    private void Start()
    {
        lan = PMR_Framework.GetSystem<PMR_LocalNetMgr>();
        if (lan == null) return;

        if (!registered)
        {
            lan.On<AnimSyncMsg>(OnAnimSync);
            registered = true;
        }

        if (netBehaviour.IsServer)
            CaptureSnapshot();
    }

    private void Update()
    {
        if (!netBehaviour.IsServer || animator == null) return;

        timer += Time.deltaTime;
        if (timer < syncInterval) return;
        timer = 0f;

        SyncParams();
    }

    private void OnDestroy()
    {
        if (lan != null)
            lan.Off<AnimSyncMsg>(OnAnimSync);
    }

    private void SyncParams()
    {
        var changed = new List<ParamEntry>();
        var currParams = GetTargetParams();

        foreach (var param in currParams)
        {
            var snapshot = new ParamSnapshot();
            switch (param.type)
            {
                case AnimatorControllerParameterType.Float:
                    snapshot.type = 0;
                    snapshot.fVal = animator.GetFloat(param.nameHash);
                    break;
                case AnimatorControllerParameterType.Int:
                    snapshot.type = 1;
                    snapshot.iVal = animator.GetInteger(param.nameHash);
                    break;
                case AnimatorControllerParameterType.Bool:
                    snapshot.type = 2;
                    snapshot.bVal = animator.GetBool(param.nameHash);
                    break;
                default:
                    continue;
            }

            if (HasChanged(param.name, snapshot))
            {
                lastSnapshot[param.name] = snapshot;
                changed.Add(new ParamEntry
                {
                    n = param.name,
                    t = snapshot.type,
                    f = snapshot.fVal,
                    i = snapshot.iVal,
                    b = snapshot.bVal
                });
            }
        }

        if (changed.Count > 0)
        {
            lan.Broadcast(new AnimSyncMsg
            {
                nid = netBehaviour.NetId,
                p = changed.ToArray()
            });
        }
    }

    private List<AnimatorControllerParameter> GetTargetParams()
    {
        var all = animator.parameters;
        if (syncedParams == null || syncedParams.Length == 0)
        {
            return new List<AnimatorControllerParameter>(all);
        }

        var result = new List<AnimatorControllerParameter>();
        var nameSet = new HashSet<string>(syncedParams);
        foreach (var p in all)
        {
            if (nameSet.Contains(p.name))
                result.Add(p);
        }
        return result;
    }

    private void CaptureSnapshot()
    {
        lastSnapshot.Clear();
        var currParams = GetTargetParams();
        foreach (var param in currParams)
        {
            var s = new ParamSnapshot();
            switch (param.type)
            {
                case AnimatorControllerParameterType.Float:
                    s.type = 0;
                    s.fVal = animator.GetFloat(param.nameHash);
                    break;
                case AnimatorControllerParameterType.Int:
                    s.type = 1;
                    s.iVal = animator.GetInteger(param.nameHash);
                    break;
                case AnimatorControllerParameterType.Bool:
                    s.type = 2;
                    s.bVal = animator.GetBool(param.nameHash);
                    break;
            }
            lastSnapshot[param.name] = s;
        }
    }

    private bool HasChanged(string name, ParamSnapshot current)
    {
        if (!lastSnapshot.TryGetValue(name, out var prev))
            return true;

        if (prev.type != current.type)
            return true;

        return current.type switch
        {
            0 => Mathf.Abs(prev.fVal - current.fVal) > 0.001f,
            1 => prev.iVal != current.iVal,
            2 => prev.bVal != current.bVal,
            _ => false
        };
    }

    private void OnAnimSync(int clientId, AnimSyncMsg msg)
    {
        if (msg.nid != netBehaviour.NetId) return;
        if (animator == null) return;

        foreach (var entry in msg.p)
        {
            switch (entry.t)
            {
                case 0: animator.SetFloat(entry.n, entry.f); break;
                case 1: animator.SetInteger(entry.n, entry.i); break;
                case 2: animator.SetBool(entry.n, entry.b); break;
            }
        }
    }
}
