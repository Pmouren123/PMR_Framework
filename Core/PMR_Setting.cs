using UnityEngine;

namespace PMR
{
    public enum SyncMode { Auto, Manual }

    [CreateAssetMenu(fileName = "PMR_Setting", menuName = "PMR_Framework/Setting")]
    public class PMR_Setting : ScriptableObject
    {
        [Header("核心模块")]
        public bool enableModelMgr = true;
        public bool enableSystemMgr = true;

        [Header("框架事件")]
        public bool enableFrameworkEvents = true;

        [Header("服务器模式 (HTTP/WebSocket)")]
        public bool enableServerNet = false;

        [Header("局域网联机 (Host/Client)")]
        public bool enableLocalNet = false;
        [Tooltip("传输协议: Tcp/Udp/Kcp(可靠UDP)/Ws(WebSocket)")]
        public TransportMode transportMode = TransportMode.Tcp;
        [Tooltip("Host监听端口")]
        public int hostPort = 7777;
        [Tooltip("心跳间隔(秒)")]
        public float heartbeatInterval = 3f;
        [Tooltip("心跳超时(秒)")]
        public float heartbeatTimeout = 10f;

        [Header("同步配置")]
        [Tooltip("Auto: 连入自动生成玩家 | Manual: 手动控制")]
        public SyncMode syncMode = SyncMode.Auto;
        [Tooltip("玩家预制体 (SyncMode=Auto 时生效)")]
        public GameObject playerPrefab;
        [Tooltip("玩家摄像机预制体 (SyncMode=Auto 时生效, 不填则使用Player子Camera)")]
        public GameObject playerCameraPrefab;
        [Tooltip("摄像机是否为玩家子对象")]
        public bool cameraAsChild = true;

        [Header("房间发现")]
        [Tooltip("UDP广播端口")]
        public int roomBroadcastPort = 7777;
        [Tooltip("广播间隔(秒)")]
        public float roomBroadcastInterval = 3f;
        [Tooltip("房间最大人数")]
        public int roomMaxPlayers = 4;
        [Tooltip("是否需要密码")]
        public bool roomRequirePassword = false;

        [Header("物理同步")]
        [Tooltip("速度变化低于此值不发(Rigidbody)")]
        public float physicsVelocityThreshold = 0.01f;
        [Tooltip("Position校准间隔(秒)")]
        public float physicsCalibrateInterval = 1f;
        [Range(0f, 1f)]
        [Tooltip("校准强度(0=信任本地物理, 1=强制拉回)")]
        public float physicsCalibrateStrength = 0.3f;

        [Header("网络优化")]
        [Tooltip("超过此字节数启用GZip压缩")]
        public int compressThreshold = 256;
        [Tooltip("单帧最大合并消息数")]
        public int batchMaxMessages = 50;

        [Header("音频")]
        public bool enableAudio = true;

        [Header("UI")]
        public bool enableUI = true;

        [Header("存储")]
        public bool enableStorage = true;
        [Tooltip("JSON/Binary 文件存储路径 (默认 Application.persistentDataPath/PMR_Saves)")]
        public string storagePath;

        [Header("资源库")]
        public PMR_Inventory inventory;
    }
}
