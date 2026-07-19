using UnityEngine;

namespace PMR
{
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
        public TransportMode transportMode = TransportMode.Tcp;
        [Tooltip("玩家预制体 (拖入即可)")]
        public GameObject playerPrefab;
        [Tooltip("玩家摄像机预制体 (可选, 不填则使用Player子对象上的Camera)")]
        public GameObject playerCameraPrefab;
        [Tooltip("摄像机是否为玩家子对象")]
        public bool cameraAsChild = true;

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
