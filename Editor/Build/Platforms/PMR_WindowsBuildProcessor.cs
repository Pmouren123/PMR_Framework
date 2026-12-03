using UnityEditor;

namespace PMR.Editor
{
    internal sealed class PMR_WindowsBuildProcessor : PMR_PlatformBuildProcessor
    {
        public override PMR_BuildPlatform Platform => PMR_BuildPlatform.Windows;
        public override BuildTarget Target => BuildTarget.StandaloneWindows64;
        public override string OutputDescription => "Windows x64 (.exe)";
    }
}
