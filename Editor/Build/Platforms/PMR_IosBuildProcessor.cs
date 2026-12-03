using UnityEditor;

namespace PMR.Editor
{
    internal sealed class PMR_IosBuildProcessor : PMR_PlatformBuildProcessor
    {
        public override PMR_BuildPlatform Platform => PMR_BuildPlatform.IOS;
        public override BuildTarget Target => BuildTarget.iOS;
        public override string OutputDescription => "Xcode project（在 macOS/Xcode 完成签名与归档）";
        public override bool RequiresIl2Cpp => true;
    }
}
