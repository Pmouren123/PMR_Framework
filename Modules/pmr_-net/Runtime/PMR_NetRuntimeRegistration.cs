using UnityEngine;

namespace PMR
{
    internal static class PMR_NetRuntimeRegistration
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            PMR_RuntimeRegistry.RegisterSystem<PMR_NetMgr>();
        }
    }
}
