#if PMR_ADDRESSABLES
using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace PMR_Model
{
    internal sealed class PMR_AddressableSlotAssetLoader : IPMR_SlotAssetLoader
    {
        public async Task<IPMR_SlotAssetLease<T>> LoadAsync<T>(object key, CancellationToken cancellationToken)
            where T : UnityEngine.Object
        {
            cancellationToken.ThrowIfCancellationRequested();
            var handle = Addressables.LoadAssetAsync<T>(key);
            var lease = new Lease<T>(handle);
            try
            {
                if (!handle.IsDone)
                {
                    // Completed works on WebGL, where AsyncOperationHandle.Task is unavailable.
                    var completion = new TaskCompletionSource<object>();
                    handle.Completed += _ => completion.TrySetResult(null);
                    await completion.Task;
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (handle.Status != AsyncOperationStatus.Succeeded)
                    throw handle.OperationException ?? new InvalidOperationException("Slot resource loading failed: " + key);
                if (handle.Result == null)
                    throw new InvalidOperationException("Slot resource loading returned no asset: " + key);
                return lease;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        private sealed class Lease<T> : IPMR_SlotAssetLease<T> where T : UnityEngine.Object
        {
            private AsyncOperationHandle<T> handle;
            private bool released;
            internal Lease(AsyncOperationHandle<T> handle) => this.handle = handle;
            public T Asset => !released && handle.IsValid()
                ? handle.Result : throw new ObjectDisposedException("Slot resource lease");

            public void Dispose()
            {
                if (released) return;
                released = true;
                if (handle.IsValid()) Addressables.Release(handle);
                handle = default;
            }
        }
    }
}
#endif
