using System.Collections.Generic;

namespace PMR.Editor
{
    internal static class PMR_EventCenterDiagnostics
    {
        internal static IEnumerable<PMR_EventCenter> LiveCenters()
        {
            var owner = PMR_Framework.Instance;
            if (owner == null) yield break;
            foreach (var center in owner.EventCenters) yield return center;
            foreach (var scene in owner.SceneRuntimes)
                if (scene != null)
                    foreach (var center in scene.EventCenters) yield return center;
        }

        internal static string OwnerId(PMR_EventCenter center)
            => center.Scope == PMR_RegistrationScope.Global ? "global" : "scene:" + center.FrameworkKey;
    }
}
