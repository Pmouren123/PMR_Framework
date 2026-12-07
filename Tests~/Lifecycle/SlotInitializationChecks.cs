using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using PMR_Model;

internal static class SlotInitializationChecks
{
    public sealed class Inventory : PMR_BaseSlot
    {
        public static int Created, Loads, Fills;
        public Inventory() { Created++; }
        public int Capacity = 20;
        protected override Task OnLoadAsync(CancellationToken token)
        { Loads++; return Task.CompletedTask; }
        protected override void OnFill() { Fills++; }
    }

    public abstract class Parent : PMR_BaseModel
    {
        [DigOnInit] private SlotPosition<Inventory> backpack;
        public SlotPosition<Inventory> ParentPosition => backpack;
    }

    public sealed class State : Parent
    {
        [DigOnInit] private SlotPosition<Inventory> backpack;
        [DigOnInit(typeof(Inventory))] private SlotPosition untyped;
        private SlotPosition<Inventory> manual;
        public SlotPosition<Inventory> Position => backpack;
        public SlotPosition Untyped => untyped;
        public SlotPosition Manual => manual;
        public bool HookSawPositions, DisposeSawPositions, Fail;
        protected override void OnInitModel()
        {
            HookSawPositions = backpack.IsValid && ParentPosition.IsValid && untyped.IsValid;
            if (Fail) throw new InvalidOperationException("Model init failed");
        }
        protected override void OnDisposeModel()
        { DisposeSawPositions = backpack != null && backpack.IsValid; }
        public void DigManual() => manual = DigSlot<Inventory>();
    }

    public sealed class Broken : PMR_BaseSlot
    {
        protected override void OnDig() => throw new InvalidOperationException("Slot dig failed");
    }

    public sealed class BrokenState : Parent
    {
        [DigOnInit] private SlotPosition<Broken> broken;
        public bool HookCalled;
        protected override void OnInitModel() { HookCalled = true; }
    }

#if !PMR_SLOT_GENERATED || PMR_SLOT_INVALID_AOT
    public sealed class MissingType : PMR_BaseModel { [DigOnInit] private SlotPosition value; }
    public sealed class ReadOnly : PMR_BaseModel { [DigOnInit] private readonly SlotPosition<Inventory> value; }
    public sealed class WrongType : PMR_BaseModel { [DigOnInit(typeof(Broken))] private SlotPosition<Inventory> value; }
    public sealed class StaticField : PMR_BaseModel { [DigOnInit] private static SlotPosition<Inventory> value; }
#endif

    private static void Init(PMR_BaseModel model) => ((IPMR_ModelLifecycle)model).InitModel();
    private static void Dispose(PMR_BaseModel model) => ((IPMR_ModelLifecycle)model).DisposeModel();
    private static Exception Failure(Action action)
    {
        try { action(); }
        catch (Exception error) { return error; }
        throw new Exception("Expected Slot initialization failure");
    }

    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
#if PMR_SLOT_GENERATED
        MethodInfo install = typeof(State).Assembly.GetType("PMR.Generated.__PMRRegistrations", true)
            .GetMethod("Install", BindingFlags.NonPublic | BindingFlags.Static);
        install.Invoke(null, null);
        install.Invoke(null, null);
        Check(Inventory.Created == 0, "generated installation/replay retains declarations without constructing Slots");
#endif
        var state = new State();
        Check(state.Position == null && state.SlotCount == 0, "DigOnInit does not run in the constructor");
        Init(state);
        Check(state.HookSawPositions && state.IsInitialized && state.SlotCount == 3,
            "private typed and untyped fields, including hidden base fields, are ready before the hook");
        Check(state.Manual == null && Inventory.Loads == 0 && !state.Position.IsLoaded,
            "the attribute is optional and dig does not automatically load");
        Check(state.Position.GetSlot().Capacity == 20 && state.Untyped.GetSlot() is Inventory &&
            !ReferenceEquals(state.Position, state.ParentPosition), "each annotated field gets its own typed occupancy");
        SlotPosition first = state.Position;
        Init(state);
        Check(ReferenceEquals(first, state.Position) && state.SlotCount == 3, "repeated init does not dig twice");
        state.DigManual();
        Check(state.Manual.IsValid && state.SlotCount == 4, "unmarked fields retain manual DigSlot behavior");
        state.Position.LoadAsync().GetAwaiter().GetResult();
        Check(state.Position.IsLoaded && Inventory.Loads == 1, "annotated Position uses normal explicit loading");
        var other = new State(); Init(other);
        Check(!ReferenceEquals(state.Position, other.Position) &&
            Failure(() => other.GetSlot(state.Position)) is ArgumentException, "initializers preserve Model ownership");
        Dispose(state);
        Check(state.DisposeSawPositions && !first.IsValid && state.SlotCount == 0,
            "dispose hook can read automatic Slots before framework cleanup");
        int fills = Inventory.Fills;
        Dispose(state);
        Check(Inventory.Fills == fills, "repeated disposal does not release Slots twice");
        Init(state);
        Check(state.Position.IsValid && !ReferenceEquals(first, state.Position) && !first.IsValid && state.SlotCount == 3,
            "a new lifecycle assigns new Positions without reviving old handles");
        Dispose(state); Dispose(other);

        var failedHook = new State { Fail = true };
        Exception hookError = Failure(() => Init(failedHook));
        Check(hookError is InvalidOperationException && !failedHook.IsInitialized && failedHook.SlotCount == 0 &&
            !failedHook.Position.IsValid, "hook failure rolls back all automatic occupancies");
        failedHook.Fail = false; Init(failedHook);
        Check(failedHook.IsInitialized && failedHook.Position.IsValid, "explicit retry reassigns automatic fields");
        Dispose(failedHook);

        var failedDig = new BrokenState();
        Exception digError = Failure(() => Init(failedDig));
        Check(digError is InvalidOperationException && digError.Message == "Slot dig failed" &&
            !failedDig.IsInitialized && failedDig.SlotCount == 0 && !failedDig.ParentPosition.IsValid && !failedDig.HookCalled,
            "dig failure preserves its original exception and rolls back prior fields before the Model hook");
#if !PMR_SLOT_GENERATED
        foreach (PMR_BaseModel invalid in new PMR_BaseModel[] { new MissingType(), new ReadOnly(), new WrongType(), new StaticField() })
        {
            Check(Failure(() => Init(invalid)) is ArgumentException or InvalidOperationException &&
                !invalid.IsInitialized && invalid.SlotCount == 0, "invalid annotated declarations fail and roll back");
        }
#endif
        return checks;
    }
}
