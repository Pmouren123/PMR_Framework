using System;
using System.Threading;

namespace PMR_Model
{
    /// <summary>An opaque, non-serializable handle for one Model-owned Slot occupancy.</summary>
    public sealed class SlotPosition
    {
        private static long nextId;
        private readonly object owner;

        internal SlotPosition(object owner, Type slotType)
        {
            this.owner = owner;
            SlotType = slotType;
            Id = Interlocked.Increment(ref nextId);
            IsValid = true;
        }

        public long Id { get; }
        public Type SlotType { get; }
        public bool IsValid { get; private set; }

        internal bool BelongsTo(object candidate) => ReferenceEquals(owner, candidate);
        internal void Invalidate() => IsValid = false;
        internal void Restore() => IsValid = true;

        public override string ToString() => SlotType.Name + " #" + Id + (IsValid ? string.Empty : " (filled)");
    }
}
