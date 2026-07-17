using UnityEngine;

namespace PMR
{
    [CreateAssetMenu(fileName = "PMR_Inventory", menuName = "PMR_Framework/Inventory")]
    public class PMR_Inventory : ScriptableObject
    {
        [Header("UI模块")]
        public PMR_Panel panelDatabase;
        public bool dontDestroyOnLoad = true;
        public bool createCanvasIfMissing = true;

        [Header("音频模块")]
        public PMR_AudioConfig audioConfig;
    }
}
