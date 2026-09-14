using UnityEngine;

namespace PMR
{
    internal static class PMR_UIBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            PMR_RuntimeRegistry.RegisterSystem<global::PMR_UISystem>(PMR_RegistrationScope.Global, 10);
        }
    }
}
