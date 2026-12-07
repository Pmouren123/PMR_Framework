using PMR_Model;
using UnityEditor;

namespace PMR.Editor
{
    public sealed class PMR_NativeAddressablesSlotConfiguration : PMR_SlotLoaderConfiguration
    {
        public override string Id => PMR_SlotLoaderRegistry.AddressablesId;
        public override string DisplayName => "Addressables";
        public override int Order => 0;
        public override PMR_SlotAssetBackend Backend => PMR_SlotAssetBackend.Addressables;
        public override void DrawSettings() => EditorGUILayout.HelpBox("直接使用 Addressables Key 加载资源，资源引用随 Slot 释放。", MessageType.Info);
    }
}
