using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PMR;

namespace PMR_Model
{
    /// <summary>
    /// Optional fixed-shape Model data. The Model owns occupancy; subclasses own data access and cleanup.
    /// Do not retain resolved instances across FillSlot: the instance may serve a later occupancy.
    /// </summary>
    public abstract class BaseSlot
    {
        private SlotPosition position;
        private List<IDisposable> ownedResources;
        private bool fillRequested;
        private Action<Exception> releaseFinished;
        private Exception cancellationFailure;
        private bool cancelingLoad;
        private CancellationToken loadCancellation;
        internal bool IsDigging { get; private set; }
        internal bool IsLoading { get; private set; }
        internal virtual bool CanReuse => true;

        public abstract Type DataType { get; }
        public abstract object ReadData();
        public abstract void ModifyData(object data);

        /// <summary>
        /// Return detached, restorable data for an undoable fill. Override for Slots that support Editor Undo.
        /// Resource Slots must capture a recipe to reacquire resources, not an already released handle.
        /// </summary>
        public virtual object CaptureUndoState() => throw new NotSupportedException(
            GetType().FullName + " must implement CaptureUndoState before an undoable fill.");

        /// <summary>Restore captured data. Override when reconstruction needs more than ModifyData.</summary>
        public virtual void RestoreUndoState(object state) => ModifyData(state);

        /// <summary>Initialize this occupancy, including when the instance is reused after filling.</summary>
        protected virtual void OnDig() { }

        /// <summary>Load this occupancy's data. Observe cancellation before publishing results.</summary>
        protected virtual Task OnLoadAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <summary>Load with the project default backend and automatically retain the resource until fill.</summary>
        protected async Task<T> LoadAssetAsync<T>(object key) where T : UnityEngine.Object
        {
            if (position == null || !IsLoading || fillRequested)
                throw new InvalidOperationException("Load Slot resources from an active OnLoadAsync hook.");
            CancellationToken cancellation = loadCancellation;
            cancellation.ThrowIfCancellationRequested();
            IPMR_SlotAssetLease<T> lease = await PMR_SlotAssets.LoadAsync<T>(key, cancellation);
            if (lease == null) throw new InvalidOperationException("The Slot resource loader returned no lease.");
            try
            {
                cancellation.ThrowIfCancellationRequested();
                T asset = lease.Asset;
                if (asset == null) throw new InvalidOperationException("The Slot resource loader returned no asset.");
                Own(lease);
                return asset;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        /// <summary>Transfer a resource lease to this occupancy. It is disposed automatically on fill.</summary>
        protected T Own<T>(T resource) where T : IDisposable
        {
            if (position == null || (fillRequested && !IsLoading))
                throw new InvalidOperationException("The Slot is not accepting resources.");
            if (resource == null) throw new ArgumentNullException(nameof(resource));
            if (ownedResources == null) ownedResources = new List<IDisposable>();
            ownedResources.Add(resource);
            return resource;
        }

        /// <summary>Release this occupancy's resources and reset its data. May run after partial OnDig.</summary>
        protected abstract void OnFill();

        internal void Dig(SlotPosition next)
        {
            if (position != null)
                throw new InvalidOperationException("A Slot can have only one active Position.");
            position = next;
            releaseFinished = next.GetReleaseCallback();
            fillRequested = false;
            cancellationFailure = null;
            IsDigging = true;
            try { OnDig(); }
            finally { IsDigging = false; }
        }

        internal void Fill()
        {
            if (position == null) return;
            fillRequested = true;
            cancelingLoad = true;
            try { position.CancelLoading(); }
            catch (Exception error) { cancellationFailure = error; }
            finally { cancelingLoad = false; }
            // A loader may ignore cancellation. Keep this instance isolated until it actually exits.
            if (position != null && !IsLoading) FinishFill();
            else if (cancellationFailure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cancellationFailure).Throw();
            }
        }

        internal Task BeginLoad(CancellationToken cancellationToken)
        {
            IsLoading = true;
            loadCancellation = cancellationToken;
            return OnLoadAsync(cancellationToken) ?? throw new InvalidOperationException("OnLoadAsync returned null.");
        }

        internal void EndLoad()
        {
            IsLoading = false;
            if (fillRequested && !cancelingLoad) FinishFill();
        }

        private void FinishFill()
        {
            var errors = new PMR_LifecycleErrors();
            // Keep the instance occupied throughout the callback; never recycle partially released data.
            try
            {
                Exception fillError = cancellationFailure;
                try { OnFill(); }
                catch (Exception error)
                {
                    fillError = fillError == null ? error : new AggregateException(fillError, error);
                }
                if (ownedResources != null)
                    for (int i = ownedResources.Count - 1; i >= 0; i--)
                        errors.Capture(ownedResources[i].Dispose, GetType().FullName + " owned resource");
                if (fillError != null) errors.Rethrow(fillError, GetType().FullName + " cleanup failed");
                errors.ThrowIfAny(GetType().FullName + " cleanup failed");
                releaseFinished(null);
            }
            catch (Exception error)
            {
                releaseFinished(error);
                throw;
            }
            finally
            {
                ownedResources?.Clear();
                position = null;
                releaseFinished = null;
                cancellationFailure = null;
            }
        }
    }

    /// <summary>Typed read/modify contract. TData defines the fixed data shape; collections belong inside it.</summary>
    public abstract class BaseSlot<TData> : BaseSlot
    {
        public sealed override Type DataType => typeof(TData);
        public abstract TData Read();
        public abstract void Modify(TData data);

        public sealed override object ReadData() => Read();

        public sealed override void ModifyData(object data)
        {
            if (data == null && (!typeof(TData).IsValueType || Nullable.GetUnderlyingType(typeof(TData)) != null))
            {
                Modify(default);
                return;
            }
            if (!(data is TData typed))
                throw new ArgumentException("Expected Slot data of type " + typeof(TData).FullName + ".", nameof(data));
            Modify(typed);
        }
    }
}
