using UnityEngine;

namespace PMR
{
    internal static class PMR_AudioRuntimeRegistration
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            PMR_RuntimeRegistry.RegisterSystem<PMR_AudioMgr>();
        }
    }
}
