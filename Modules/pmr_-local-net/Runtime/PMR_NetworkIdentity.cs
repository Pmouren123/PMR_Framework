using UnityEngine;

/// <summary>网络身份数据组件 (由 PMR_NetMonoBehaviour 自动添加，无需手动挂载)</summary>
[DisallowMultipleComponent]
public sealed class PMR_NetworkIdentity : MonoBehaviour
{
    [SerializeField] private string prefabKey;

    /// <summary>场景对象唯一ID (0=动态生成对象, >0=场景预放置对象)</summary>
    public uint sceneId;

    /// <summary>可见范围 (0=全局可见, >0=距离剔除半径)</summary>
    public float visRange;

    public uint NetId { get; private set; }
    public int OwnerClientId { get; private set; }
    public string PrefabKey
    {
        get => prefabKey;
        set => prefabKey = value;
    }

    internal void SetIdentity(uint netId, int ownerId)
    {
        NetId = netId;
        OwnerClientId = ownerId;
    }
}
