using System;

namespace PMR_Model
{
    /// <summary>
    /// Optional fixed-shape Model data. The Model owns occupancy; subclasses own data access and cleanup.
    /// Do not retain resolved instances across FillSlot: the instance may serve a later occupancy.
    /// </summary>
    public abstract class BaseSlot
    {
        private SlotPosition position;
        internal bool IsDigging { get; private set; }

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

        /// <summary>Release this occupancy's resources and reset its data. May run after partial OnDig.</summary>
        protected abstract void OnFill();

        internal void Dig(SlotPosition next)
        {
            if (position != null)
                throw new InvalidOperationException("A Slot can have only one active Position.");
            position = next;
            IsDigging = true;
            try { OnDig(); }
            finally { IsDigging = false; }
        }

        internal void Fill()
        {
            if (position == null) return;
            // Keep the instance occupied throughout the callback; never recycle partially released data.
            try { OnFill(); }
            finally { position = null; }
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
