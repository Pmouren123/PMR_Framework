using UnityEngine;

namespace PMR
{
    internal static class PMR_StorageRuntimeRegistration
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            PMR_RuntimeRegistry.RegisterSystem<PMR_StorageMgr>();
            PMR_RuntimeRegistry.RegisterSystemBinding<PMR_StorageMgr>((services, system) =>
            {
                services.RegisterInstance<IPMR_PersistenceService>(system);
            });
        }
    }
}
