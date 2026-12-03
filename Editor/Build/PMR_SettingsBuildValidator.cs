using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace PMR.Editor
{
    public sealed class PMR_SettingsBuildValidator : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1200;
        public void OnPreprocessBuild(BuildReport report) => PMR_BuildPolicy.Validate(report.summary.platform);
    }
}
