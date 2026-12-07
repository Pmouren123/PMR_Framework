using System;

namespace PMR_Model
{
    /// <summary>Dig and assign a Model's Position before OnInitModel. Does not start loading.</summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
    public sealed class DigOnInitAttribute : Attribute
    {
        public DigOnInitAttribute() { }
        public DigOnInitAttribute(Type slotType) { SlotType = slotType; }
        public Type SlotType { get; }
    }
}
