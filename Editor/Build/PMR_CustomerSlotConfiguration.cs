using UnityEditor;

namespace PMR.Editor
{
    public sealed class PMR_CustomerSlotConfiguration : PMR_SlotLoaderConfiguration
    {
        public override string Id => PMR_SlotLoaderRegistry.CustomerId;
        public override string DisplayName => "Customer";
        public override int Order => int.MaxValue;
        public override void DrawSettings() => EditorGUILayout.HelpBox(
            "由项目或其他模块实现 IPMR_SlotAssetLoader，并在首次加载前调用 PMR_SlotAssets.SetCustomLoader 注册。资源释放由 Slot 管理。", MessageType.Info);
    }
}
