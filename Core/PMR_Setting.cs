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

        [Header("资源库")]
        public PMR_Inventory inventory;
    }
}
