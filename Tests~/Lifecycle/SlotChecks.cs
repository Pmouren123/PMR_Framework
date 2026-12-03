using System;
using PMR_Model;

internal static class SlotChecks
{
    public sealed class DataSlot : BaseSlot<int>
    {
        public static int Created, Fills;
        public int Value;
        public Action Release;
        public DataSlot() { Created++; }
        public override int Read() => Value;
        public override void Modify(int data) => Value = data;
        protected override void OnDig() { Value = 1; }
        protected override void OnFill()
        {
            Fills++;
            Value = 0;
            Action callback = Release;
            Release = null;
            callback?.Invoke();
        }
    }

    public sealed class OtherSlot : BaseSlot<string>
    {
        public override string Read() => "other";
        public override void Modify(string data) { }
        protected override void OnFill() { }
    }

    public sealed class BrokenDig : BaseSlot<int>
    {
        public static int Fills;
        public override int Read() => 0;
        public override void Modify(int data) { }
        protected override void OnDig() => throw new InvalidOperationException("dig failed");
        protected override void OnFill() { Fills++; }
    }

    public sealed class State : PMR_BaseModel
    {
        public Action<State> Initialize;
        public Action Release;
        protected override void OnInitModel() => Initialize?.Invoke(this);
        protected override void OnDisposeModel() => Release?.Invoke();
    }

    private static void Init(State state) => ((IPMR_ModelLifecycle)state).InitModel();
    private static void Dispose(State state) => ((IPMR_ModelLifecycle)state).DisposeModel();

    private static Exception Failure(Action action)
    {
        try { action(); }
        catch (Exception error) { return error; }
        throw new Exception("Expected failure");
    }

    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        DataSlot.Created = DataSlot.Fills = 0;
        var owner = new State();
        Check(Failure(() => owner.DigSlot<DataSlot>()) is InvalidOperationException, "inactive Model rejects digging");
        Init(owner);
        Check(owner.SlotCount == 0 && owner.Positions.Count == 0, "Slots remain optional");
        owner.Set("ordinary", 7);
        Check(owner.Get<int>("ordinary") == 7, "ordinary Model data API remains usable");

        var first = owner.DigSlot<DataSlot>();
        var slot = owner.GetSlot<DataSlot>(first);
        Check(first.IsValid && owner.SlotCount == 1 && slot.Read() == 1, "dig stores Position and initializes Slot");
        slot.Modify(42);
        Check((int)owner.GetSlot(first).ReadData() == 42, "typed and untyped access share data");
        Check(Failure(() => slot.ModifyData("wrong")) is ArgumentException && slot.Read() == 42, "wrong data type cannot modify Slot");
        Check(Failure(() => owner.GetSlot<OtherSlot>(first)) is InvalidCastException, "typed lookup rejects mismatch");
        Check(!owner.TryGetSlot<OtherSlot>(first, out _), "Try lookup rejects mismatch without throwing");

        var foreign = new State(); Init(foreign);
        Check(Failure(() => foreign.GetSlot(first)) is ArgumentException, "foreign Model cannot resolve Position");
        Check(Failure(() => foreign.FillSlot(first)) is ArgumentException && first.IsValid, "foreign fill cannot invalidate Position");
        Check(!foreign.TryGetSlot<BaseSlot>(first, out _), "foreign Try lookup is false");

        var second = owner.DigSlot<DataSlot>();
        Check(!ReferenceEquals(slot, owner.GetSlot(second)), "simultaneous Positions use different Slot instances");
        Check(owner.FillSlot(first) && !first.IsValid && slot.Value == 0, "fill clears data and invalidates Position");
        Check(!owner.FillSlot(first) && !owner.FillSlot(null), "repeated and null fills are harmless");
        var reused = owner.DigSlot<DataSlot>();
        Check(ReferenceEquals(slot, owner.GetSlot(reused)) && reused.Id != first.Id && slot.Value == 1, "filled instance reuses with a new Position and new initialization");
        Check(!owner.TryGetSlot<BaseSlot>(first, out _) && !owner.FillSlot(first) && reused.IsValid, "old handle cannot access or release new occupancy");

        slot.Release = () => throw new InvalidOperationException("release failed");
        Check(Failure(() => owner.FillSlot(reused)) is InvalidOperationException && !reused.IsValid, "failed release invalidates handle without retry");
        var fresh = owner.DigSlot<DataSlot>();
        Check(!ReferenceEquals(slot, owner.GetSlot(fresh)), "failed releases are never recycled");
        int fillsBefore = DataSlot.Fills;
        owner.GetSlot<DataSlot>(second).Release = () =>
        {
            Check(!fresh.IsValid && owner.SlotCount == 0, "bulk fill invalidates every handle before callbacks");
            Check(Failure(() => owner.DigSlot<DataSlot>()) is InvalidOperationException, "bulk release rejects reentrant digs");
            owner.FillAllSlots();
            throw new Exception("bulk failure");
        };
        Check(Failure(owner.FillAllSlots) is AggregateException && DataSlot.Fills == fillsBefore + 2,
            "bulk fill continues other releases and aggregates errors");
        owner.FillAllSlots();
        Check(DataSlot.Fills == fillsBefore + 2, "bulk cleanup is not retried");

        var beforeBroken = owner.SlotCount;
        Check(Failure(() => owner.DigSlot<BrokenDig>()) is InvalidOperationException &&
            owner.SlotCount == beforeBroken && BrokenDig.Fills == 1, "failed OnDig cleans partial resources and removes Position");

        SlotPosition rollback = null;
        var failedInit = new State { Initialize = state =>
        {
            rollback = state.DigSlot<DataSlot>();
            throw new InvalidOperationException("Model init failed");
        } };
        Check(Failure(() => Init(failedInit)) is InvalidOperationException && !rollback.IsValid && failedInit.SlotCount == 0,
            "Model initialization rollback fills acquired Slots");

        var last = owner.DigSlot<DataSlot>();
        owner.Release = () =>
        {
            Check(owner.GetSlot<DataSlot>(last) != null, "dispose hook can read Slots before automatic cleanup");
            throw new Exception("Model hook failed");
        };
        Check(Failure(() => Dispose(owner)) is AggregateException && !last.IsValid && owner.SlotCount == 0 && owner.DataCount == 0,
            "throwing Model hook still clears Slots and ordinary data");
        Check(Failure(() => owner.DigSlot<DataSlot>()) is InvalidOperationException, "disposed Model rejects digging");
        Dispose(owner);
        owner.Release = null; Init(owner);
        var restarted = owner.DigSlot<DataSlot>();
        Check(restarted.IsValid && !owner.TryGetSlot<BaseSlot>(last, out _), "new Model lifecycle cannot revive old Positions");
        Dispose(owner); Dispose(foreign);
        return checks;
    }
}
