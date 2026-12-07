using System;
using System.Threading;
using System.Threading.Tasks;

namespace PMR_Model
{
    /// <summary>Default Slot resource loading. Resource lifetime is owned by the calling Slot.</summary>
    public static class PMR_SlotAssets
    {
        private static IPMR_SlotAssetLoader customLoader;
#if PMR_ADDRESSABLES
        private static readonly IPMR_SlotAssetLoader addressables = new PMR_AddressableSlotAssetLoader();
#endif

        public static PMR_SlotAssetBackend Backend
        {
            get
            {
#if PMR_SLOT_CUSTOM_LOADER
                return PMR_SlotAssetBackend.Custom;
#else
                return PMR_SlotAssetBackend.Addressables;
#endif
            }
        }

        /// <summary>Register before loading in Custom mode. Null removes the registration.</summary>
        public static void SetCustomLoader(IPMR_SlotAssetLoader loader) => customLoader = loader;

        internal static Task<IPMR_SlotAssetLease<T>> LoadAsync<T>(object key, CancellationToken cancellationToken)
            where T : UnityEngine.Object
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            cancellationToken.ThrowIfCancellationRequested();
            if (Backend == PMR_SlotAssetBackend.Custom)
            {
                if (customLoader == null)
                    throw new InvalidOperationException("Register a Slot resource loader with PMR_SlotAssets.SetCustomLoader before loading in Custom mode.");
                return customLoader.LoadAsync<T>(key, cancellationToken);
            }
#if PMR_ADDRESSABLES
            return addressables.LoadAsync<T>(key, cancellationToken);
#else
            throw new NotSupportedException("The Addressables package is required for the default Slot resource loader.");
#endif
        }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() => customLoader = null;
#endif
    }
}
