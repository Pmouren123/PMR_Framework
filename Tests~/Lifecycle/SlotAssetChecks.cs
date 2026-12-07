using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PMR_Model;

internal static class SlotAssetChecks
{
    public sealed class Asset : UnityEngine.Object { }
    public sealed class ResourceSlot : PMR_BaseSlot
    {
        public object Key = "test";
        public Asset Resource { get; private set; }
        protected override async Task OnLoadAsync(CancellationToken cancellationToken) =>
            Resource = await LoadAssetAsync<Asset>(Key);
        protected override void OnFill() => Resource = null;
    }
    public sealed class State : PMR_BaseModel { }

    private sealed class Lease<T> : IPMR_SlotAssetLease<T> where T : UnityEngine.Object
    {
        public T Asset { get; }
        public int Disposals;
        internal Lease(T asset) => Asset = asset;
        public void Dispose() => Disposals++;
    }

    private sealed class Loader : IPMR_SlotAssetLoader
    {
        internal readonly Asset Shared = new Asset();
        internal readonly List<Lease<Asset>> Leases = new List<Lease<Asset>>();
        internal readonly TaskCompletionSource<object> Gate = new TaskCompletionSource<object>();
        internal bool Pending;
        internal object LastKey;

        public async Task<IPMR_SlotAssetLease<T>> LoadAsync<T>(object key, CancellationToken cancellationToken)
            where T : UnityEngine.Object
        {
            LastKey = key;
            if (Pending) await Gate.Task; // Intentionally ignore cancellation to verify late lease cleanup.
            var lease = new Lease<Asset>(Shared);
            Leases.Add(lease);
            return (IPMR_SlotAssetLease<T>)(object)lease;
        }
    }

    internal static async Task<int> Run()
    {
        int checks = 0;
        void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        var model = new State();
        ((IPMR_ModelLifecycle)model).InitModel();
        try
        {
#if PMR_SLOT_CUSTOM_LOADER
            Check(PMR_SlotAssets.Backend == PMR_SlotAssetBackend.Custom, "Custom loader symbol selects Custom backend");
            PMR_SlotAssets.SetCustomLoader(null);
            var missing = model.DigSlot<ResourceSlot>();
            try { await missing.LoadAsync(); Check(false, "Custom mode needs a registered provider"); }
            catch (InvalidOperationException) { Check(!missing.IsValid && model.IsInitialized, "missing provider fails only its Slot"); }
            var loader = new Loader();
            PMR_SlotAssets.SetCustomLoader(loader);
            var first = model.DigSlot<ResourceSlot>();
            first.GetSlot().Key = "avatar";
            await first.LoadAsync();
            Check(Equals(loader.LastKey, "avatar") && ReferenceEquals(first.GetSlot().Resource, loader.Shared),
                "Slot helper routes resource keys and returns the loaded asset");
            var second = model.DigSlot<ResourceSlot>();
            await second.LoadAsync();
            first.Release();
            Check(loader.Leases[0].Disposals == 1 && loader.Leases[1].Disposals == 0 && second.IsLoaded,
                "shared asset leases are independently owned by their Slots");
            second.Release();
            Check(loader.Leases[1].Disposals == 1 && model.IsInitialized, "fill automatically disposes the second lease");

            var pendingLoader = new Loader { Pending = true };
            PMR_SlotAssets.SetCustomLoader(pendingLoader);
            var pending = model.DigSlot<ResourceSlot>();
            var oldSlot = pending.GetSlot();
            Task canceled = pending.LoadAsync();
            pending.Release();
            Check(canceled.IsCanceled, "Slot release cancels its public waiter");
            pendingLoader.Gate.SetResult(null);
            await pending.ReleaseCompletion;
            Check(pendingLoader.Leases[0].Disposals == 1 && oldSlot.Resource == null,
                "late custom-loader lease is disposed and never assigned to a released Slot");
#else
            Check(PMR_SlotAssets.Backend == PMR_SlotAssetBackend.Addressables, "default loader is Addressables");
#if !PMR_ADDRESSABLES
            var missingPackage = model.DigSlot<ResourceSlot>();
            try { await missingPackage.LoadAsync(); Check(false, "Addressables dependency must be explicit"); }
            catch (NotSupportedException)
            {
                Check(!missingPackage.IsValid && model.IsInitialized, "missing package does not affect Model readiness");
            }
#endif
#endif
        }
        finally
        {
            PMR_SlotAssets.SetCustomLoader(null);
            ((IPMR_ModelLifecycle)model).DisposeModel();
        }
        return checks;
    }
}
