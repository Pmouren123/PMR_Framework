using System;

namespace PMR_Model
{
    /// <summary>A property/field based Slot. Access its data through SlotPosition&lt;TSlot&gt;.GetSlot().</summary>
    public abstract class PMR_BaseSlot : BaseSlot
    {
        public override Type DataType => GetType();
        public override object ReadData() => this;

        public override void ModifyData(object data) => throw new NotSupportedException(
            "Modify this Slot through its typed fields/properties, or override ModifyData for explicit restoration.");

        protected override void OnFill() { }

        // Arbitrary user properties have no safe, automatic reset contract. Never reuse their backing instance.
        internal override bool CanReuse => false;
    }
}
