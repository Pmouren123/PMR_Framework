using UnityEditor;

namespace PMR.Editor
{
    internal sealed class PMR_WebGlBuildProcessor : PMR_PlatformBuildProcessor
    {
        public override PMR_BuildPlatform Platform => PMR_BuildPlatform.WebGL;
        public override BuildTarget Target => BuildTarget.WebGL;
        public override string OutputDescription => "WebGL web directory";
        public override bool RequiresIl2Cpp => true;
    }
}
