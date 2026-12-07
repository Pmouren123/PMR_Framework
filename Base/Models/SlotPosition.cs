using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PMR_Model
{
    /// <summary>A non-serializable entry point for one Model-owned Slot occupancy. Use on Unity's main thread.</summary>
    public class SlotPosition
    {
        private static long nextId;
        private readonly object owner;
        private readonly WeakReference<PMR_BaseModel> model;
        private LoadState load;
        private TaskCompletionSource<object> release = NewCompletion();

        internal SlotPosition(object owner, Type slotType, PMR_BaseModel model)
        {
            this.owner = owner;
            this.model = new WeakReference<PMR_BaseModel>(model);
            SlotType = slotType;
            Id = Interlocked.Increment(ref nextId);
            IsValid = true;
        }

        public long Id { get; }
        public Type SlotType { get; }
        public bool IsValid { get; private set; }
        public bool IsLoaded => IsValid && load != null && load.Completion.Task.Status == TaskStatus.RanToCompletion;
        public bool IsLoading => IsValid && load != null && !load.Completion.Task.IsCompleted;
        /// <summary>Completes after fill cleanup, including a loader still draining after Release.</summary>
        public Task ReleaseCompletion => release.Task;

        public BaseSlot GetSlot() => ResolveModel().GetSlot(this);

        public bool TryGetSlot(out BaseSlot slot)
        {
            slot = null;
            return IsValid && model.TryGetTarget(out PMR_BaseModel target) && target.TryGetSlot(this, out slot);
        }

        /// <summary>Load once per occupancy. Concurrent and repeated callers share the same Task.</summary>
        public Task LoadAsync()
        {
            PMR_BaseModel target = ResolveModel();
            BaseSlot slot = target.GetSlot(this);
            if (load != null) return load.Completion.Task;
            var state = new LoadState();
            load = state;
            _ = RunLoadAsync(target, slot, state);
            return state.Completion.Task;
        }

        /// <summary>End this occupancy through its Model. Repeated releases are harmless.</summary>
        public bool Release() => IsValid && model.TryGetTarget(out PMR_BaseModel target) && target.FillSlot(this);

        private PMR_BaseModel ResolveModel()
        {
            if (!IsValid || !model.TryGetTarget(out PMR_BaseModel target))
                throw new InvalidOperationException("SlotPosition is no longer valid.");
            return target;
        }

        private async Task RunLoadAsync(PMR_BaseModel target, BaseSlot slot, LoadState state)
        {
            Exception failure = null;
            try { await slot.BeginLoad(state.Cancellation.Token); }
            catch (Exception error) { failure = error; }

            // FinishFill runs only after the asynchronous callback can no longer write to the old Slot.
            state.Running = false;
            try { slot.EndLoad(); }
            catch (Exception error) { failure = Combine(failure, error); }

            bool current = ReferenceEquals(load, state) && IsValid;
            if (failure != null && current)
            {
                state.Failing = true;
                try { target.FillSlot(this); }
                catch (Exception error) { failure = Combine(failure, error); }
            }
            if (failure != null && !(failure is OperationCanceledException))
            {
                if (!state.Completion.TrySetException(failure)) Debug.LogException(failure);
            }
            else if (!current || failure is OperationCanceledException)
                state.Completion.TrySetCanceled();
            else state.Completion.TrySetResult(null);
            state.Cancellation.Dispose();
        }

        private static Exception Combine(Exception first, Exception second) =>
            first == null ? second : new AggregateException(first, second);

        internal void CancelLoading()
        {
            if (load != null && load.Running) load.Cancellation.Cancel();
        }

        internal Action<Exception> GetReleaseCallback()
        {
            TaskCompletionSource<object> completion = release;
            return error =>
            {
                if (error == null) completion.TrySetResult(null);
                else
                {
                    completion.TrySetException(error);
                    _ = completion.Task.Exception;
                }
            };
        }

        internal bool BelongsTo(object candidate) => ReferenceEquals(owner, candidate);
        internal void Invalidate()
        {
            IsValid = false;
            if (load != null && !load.Failing) load.Completion.TrySetCanceled();
        }
        internal void Restore()
        {
            if (!IsValid)
            {
                load = null;
                release = NewCompletion();
            }
            IsValid = true;
        }

        private sealed class LoadState
        {
            internal bool Running = true;
            internal bool Failing;
            internal readonly CancellationTokenSource Cancellation = new CancellationTokenSource();
            internal readonly TaskCompletionSource<object> Completion =
                new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private static TaskCompletionSource<object> NewCompletion() =>
            new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);

        public override string ToString() => SlotType.Name + " #" + Id + (IsValid ? string.Empty : " (filled)");
    }

    public sealed class SlotPosition<TSlot> : SlotPosition where TSlot : BaseSlot
    {
        internal SlotPosition(object owner, PMR_BaseModel model) : base(owner, typeof(TSlot), model) { }
        public new TSlot GetSlot() => (TSlot)base.GetSlot();
        public bool TryGetSlot(out TSlot slot)
        {
            bool found = base.TryGetSlot(out BaseSlot value);
            slot = value as TSlot;
            return found && slot != null;
        }
    }
}
