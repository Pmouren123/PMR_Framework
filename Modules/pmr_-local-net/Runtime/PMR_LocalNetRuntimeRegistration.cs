using UnityEngine;

namespace PMR
{
    internal static class PMR_LocalNetRuntimeRegistration
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            PMR_RuntimeRegistry.RegisterSystem<PMR_LocalNetMgr>();
            PMR_RuntimeRegistry.RegisterSystem<PMR_NetworkSync>();
            PMR_RuntimeRegistry.RegisterSystem<PMR_LanDiscovery>();
        }
    }
}
