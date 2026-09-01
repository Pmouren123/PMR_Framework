using PMR;
using UnityEngine;

internal static class PMR_UIRuntimeRegistration
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        PMR_RuntimeRegistry.RegisterSystem<PMR_UIMgr>();
        PMR_RuntimeRegistry.RegisterSystem<PMR_UIKitMgr>();
    }
}
