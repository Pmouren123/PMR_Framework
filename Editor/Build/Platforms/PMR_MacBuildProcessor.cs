using UnityEditor;

namespace PMR.Editor
{
    internal sealed class PMR_MacBuildProcessor : PMR_PlatformBuildProcessor
    {
        public override PMR_BuildPlatform Platform => PMR_BuildPlatform.MacOS;
        public override BuildTarget Target => BuildTarget.StandaloneOSX;
        public override string OutputDescription => "macOS (.app)";
    }
}
