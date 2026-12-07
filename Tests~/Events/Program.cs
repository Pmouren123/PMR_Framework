using System;
using System.Reflection;
using PMR;
using UnityEngine.Events;

internal class Signals : PMR_EventCenter
{
    internal readonly PMR_Event Ping;
    internal readonly PMR_Event<int> Value;
    public Signals() { Ping = CreateEvent(nameof(Ping)); Value = CreateEvent<int>(nameof(Value)); }
}
[RegisterEventCenter]
internal sealed class GlobalSignals : Signals { public GlobalSignals() { Constructions++; } public static int Constructions; }
[RegisterEventCenter(FrameworkType.Scene)]
internal sealed class SceneSignals : Signals { }
[RegisterEventCenter(FrameworkType.Scene, " A ")]
internal sealed class KeyedSignals : Signals { }
internal sealed class ThrowingEvent : IPMR_Event
{
    public int SubscriberCount => 0;
    public int InvokeCount => 0;
    public System.Collections.Generic.IReadOnlyList<PMR_EventSubscriberInfo> GetSubscribers() => Array.Empty<PMR_EventSubscriberInfo>();
    public void Clear() => throw new InvalidOperationException("expected cleanup failure");
}
internal sealed class BrokenSignals : Signals
{ public BrokenSignals() { OwnEvent("Broken", new ThrowingEvent()); } }
internal sealed class RecordingSignals : PMR_EventCenter
{
    internal PMR_Event<int> Changed { get; }
    internal PMR_Event Empty { get; }
    internal PMR_Event<int> Unowned { get; } = new PMR_Event<int>();
    public RecordingSignals() { Changed = CreateEvent<int>(nameof(Changed)); Empty = CreateEvent(nameof(Empty)); }
}
internal static class Program
{
    private static int checks;
    private static void Check(bool value, string message)
    { if (!value) throw new Exception(message); checks++; }
    public static void Main()
    {
        Check(!PMR_EventStats.Enabled && !PMR_EventStats.CaptureCallers, "Recording defaults off");
        var unrecorded = new PMR_Event<int>(); int delivered = 0;
        unrecorded.Register(v => delivered += v); unrecorded.Invoke(2);
        Check(delivered == 2 && unrecorded.InvokeCount == 0 && unrecorded.GetCallers().Count == 0,
            "Normal delivery and subscription do not depend on recording");
        PMR_EventStats.Enabled = true;
        CodeIndexChecks.Run(Check);
        var facadeOwner = new PMR_EventCenterMgr(PMR_RegistrationScope.Global);
        var facade = new FacadeCodeSignals();
        bool unboundRejected = false;
        try { facade.Invoke(FacadeCodeSignals.Ping); } catch (InvalidOperationException) { unboundRejected = true; }
        Check(unboundRejected, "Center public operations require registration");
        facadeOwner.Register(facade);
        Check(facade.HasEvent(FacadeCodeSignals.Ping) && facade.HasEvent<int>(FacadeCodeSignals.Changed) && !facade.HasEvent<string>(FacadeCodeSignals.Changed), "Center event existence validates payload types");
        int facadeSum = 0, facadePings = 0;
        UnityAction<int> onValue = v => facadeSum += v;
        UnityAction onPing = () => facadePings++;
        facade.Register<int>(FacadeCodeSignals.Changed, onValue, 2);
        facade.Register(FacadeCodeSignals.Ping, onPing);
        facade.Invoke(FacadeCodeSignals.Changed, 3); facade.Invoke(FacadeCodeSignals.Changed, 3); facade.Invoke(FacadeCodeSignals.Changed, 3);
        facade.Invoke(FacadeCodeSignals.Ping); facade.UnRegister(FacadeCodeSignals.Ping, onPing); facade.Invoke(FacadeCodeSignals.Ping);
        Check(facadeSum == 6 && facadePings == 1, "Center APIs dispatch typed and untyped events, finite counts and unsubscribe");
        bool missingRejected = false, typeRejected = false;
        try { facade.Invoke("missing"); } catch (System.Collections.Generic.KeyNotFoundException) { missingRejected = true; }
        try { facade.Invoke(FacadeCodeSignals.Changed, "wrong"); } catch (InvalidOperationException) { typeRejected = true; }
        Check(missingRejected && typeRejected, "Center APIs reject missing names and wrong payloads");
        PMR_EventStats.CaptureCallers = true;
        InvokeFacade(facade);
        var facadeCallers = ((PMR_Event<int>)facade.Events[FacadeCodeSignals.Changed]).GetCallers();
        Check(facadeCallers.Count == 1 && facadeCallers[0].MethodName == "Program.InvokeFacade", "Center facade recording attributes the business caller");
        facadeOwner.Clear(); facade.UnRegister<int>(FacadeCodeSignals.Changed, onValue);
        bool releasedRejected = false;
        try { facade.Invoke(FacadeCodeSignals.Ping); } catch (ObjectDisposedException) { releasedRejected = true; }
        Check(releasedRejected && !facade.HasEvent(FacadeCodeSignals.Ping), "Released centers reject dispatch but permit safe late unsubscribe");
        PMR_EventStats.CaptureCallers = false;
        typeof(Program).Assembly.GetType("PMR.Generated.__PMRRegistrations", true)
            .GetMethod("Install", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        Check(GlobalSignals.Constructions == 0, "Generated declaration must not construct a center");
        var global = new PMR_EventCenterMgr(PMR_RegistrationScope.Global);
        var a = new PMR_EventCenterMgr(PMR_RegistrationScope.Scene, "A");
        var b = new PMR_EventCenterMgr(PMR_RegistrationScope.Scene, "B");
        global.CreateRegistered(); a.CreateRegistered(); b.CreateRegistered();
        Check(GlobalSignals.Constructions == 1, "One Global construction");
        Check(a.Get<GlobalSignals>() == null && global.Get<SceneSignals>() == null, "Lookup never crosses scope");
        Check(a.Get<KeyedSignals>() != null && b.Get<KeyedSignals>() == null, "Trimmed scene key filter");
        Check(!ReferenceEquals(a.Get<SceneSignals>(), b.Get<SceneSignals>()), "Scene centers must be isolated");
        Check(a.Get<SceneSignals>().Scope == PMR_RegistrationScope.Scene && a.Get<SceneSignals>().FrameworkKey == "A", "Bound ownership");
        int ac = 0, bc = 0, gc = 0;
        var sa = a.Get<SceneSignals>(); var sb = b.Get<SceneSignals>(); var sg = global.Get<GlobalSignals>();
        sa.Value.Register(v => ac += v); sb.Value.Register(v => bc += v); sg.Value.Register(v => gc += v);
        sa.Value.Invoke(3);
        Check(ac == 3 && bc == 0 && gc == 0, "No event delivery across owners");
        a.Clear(); a.Clear();
        Check(sa.Value.SubscriberCount == 0 && sa.Value.InvokeCount == 0 && !sa.IsRegistered, "Scene cleanup resets subscribers and stats");
        Check(sb.Value.SubscriberCount == 1 && sg.Value.SubscriberCount == 1, "Scene cleanup preserves other owners");
        Check(!b.Register(sa), "Released center cannot be rebound");
        Check(b.Create<SceneSignals>() == null, "Declared centers cannot be manually created");
        Check(!global.Register(sb), "Live centers cannot move owners");
        var manual = global.Create<Signals>();
        Check(manual != null && global.Create<Signals>() == null, "Manual creation enforces uniqueness");
        Check(global.Destroy<Signals>() && !global.Destroy<Signals>(), "Explicit destruction is idempotent");
        var broken = b.Create<BrokenSignals>(); broken.Ping.Register(() => { });
        bool failed = false;
        try { b.Clear(); } catch (AggregateException) { failed = true; }
        Check(failed && broken.Ping.SubscriberCount == 0 && sb.Value.SubscriberCount == 0 && b.Snapshot().Count == 0,
            "Cleanup continues after custom event failure");
        global.Clear();

        var ev = new PMR_Event(); int afterClear = 0;
        ev.Register(ev.Clear); ev.Register(() => afterClear++); ev.Invoke();
        Check(afterClear == 0 && ev.SubscriberCount == 0, "Clear during dispatch stops removed listeners");
        int once = 0;
        ev.Register(() => { once++; ev.Invoke(); }, 1); ev.Invoke();
        Check(once == 1 && ev.SubscriberCount == 0, "Recursive one-shot is consumed before callback");
        ev.Clear(); int depth = 0, nested = 0;
        ev.Register(() => { if (depth++ == 0) ev.Invoke(); }); ev.Register(() => nested++); ev.Invoke();
        Check(nested == 2, "Recursive dispatch owns an independent snapshot");
        ev.Clear(); int tail = 0;
        ev.Register(() => throw new InvalidOperationException("expected listener failure")); ev.Register(() => tail++); ev.Invoke();
        Check(tail == 1 && UnityEngine.Debug.Errors == 1, "Listener exception isolation");
        ev.Clear(); UnityAction repeat = () => tail++;
        ev.Register(repeat); ev.Register(repeat);
        Check(ev.SubscriberCount == 1, "Duplicate listeners remain unique");
        PMR_EventStats.Enabled = false; ev.Invoke();
        Check(ev.InvokeCount == 0 && tail == 2, "Stats toggle does not affect delivery"); PMR_EventStats.Enabled = true;
        var value = new PMR_Event<int>(); int sum = 0;
        value.Register(v => { sum += v; value.Invoke(v); }, 1); value.Invoke(4);
        Check(sum == 4 && value.SubscriberCount == 0, "Generic recursive one-shot");
        value.Register(_ => value.Clear()); value.Register(v => sum += v); value.Invoke(8);
        Check(sum == 4 && value.SubscriberCount == 0, "Generic clear during dispatch");
        value.Register(v => sum += v, 2); value.Invoke(1); value.Invoke(1); value.Invoke(1);
        Check(sum == 6 && value.SubscriberCount == 0, "Finite generic trigger count");
        PMR_RuntimeRegistry.Reset();
        var recorderOwner = new PMR_EventCenterMgr(PMR_RegistrationScope.Global);
        var recordingCenter = new RecordingSignals();
        PMR_EventStats.CaptureCallers = true;
        recordingCenter.Changed.Invoke(1);
        Check(recordingCenter.Changed.InvokeCount == 0 && recordingCenter.Changed.GetCallers().Count == 0, "Unregistered centers do not record");
        recorderOwner.Register(recordingCenter);
        recordingCenter.Unowned.Invoke(1);
        var standalone = new PMR_Event<int>(); standalone.Invoke(1);
        Check(standalone.InvokeCount == 0 && recordingCenter.Unowned.InvokeCount == 0, "Standalone and unowned events are excluded even during recording");
        var observed = recordingCenter.Changed;
        PMR_EventStats.CaptureCallers = true;
        Observe(observed); Observe(observed);
        var callers = observed.GetCallers();
        Check(callers.Count == 1 && callers[0].MethodName == "Program.Observe" && callers[0].InvokeCount == 2,
            "Observed caller is the business method and aggregates its call site");
        Check(callers[0].SourceFile.EndsWith("Program.cs") && callers[0].SourceLine > 0, "Debug symbols provide source location");
        PMR_EventStats.CaptureCallers = false; Observe(observed);
        Check(observed.GetCallers()[0].InvokeCount == 2 && observed.InvokeCount == 3, "Capture pause preserves delivery and counting");
        observed.Clear(); Check(observed.GetCallers().Count == 0, "Cleanup clears caller history");
        var empty = recordingCenter.Empty; PMR_EventStats.CaptureCallers = true; ObserveEmpty(empty);
        Check(empty.GetCallers().Count == 1 && empty.GetCallers()[0].MethodName == "Program.ObserveEmpty", "Calls with zero subscribers are recorded");
        PMR_EventStats.Enabled = false; ObserveEmpty(empty);
        Check(empty.GetCallers()[0].InvokeCount == 1, "Disabling stats also stops call stack capture");
        PMR_EventStats.Enabled = true;
        recorderOwner.Clear(); Observe(observed);
        Check(observed.InvokeCount == 0 && observed.GetCallers().Count == 0, "Released centers no longer record even if retained events invoke");
        PMR_EventStats.Enabled = false; PMR_EventStats.CaptureCallers = false;
        Check(!PMR_RuntimeRegistry.TryGetEventCenterRegistration(typeof(GlobalSignals), out _), "Registry reset clears declarations");
        Console.WriteLine("PASS: " + checks + " event center / event / generated registration checks");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Observe(PMR_Event<int> ev) => ev.Invoke(1);
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void ObserveEmpty(PMR_Event ev) => ev.Invoke();
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void InvokeFacade(FacadeCodeSignals center) => center.Invoke(FacadeCodeSignals.Changed, 1);
}
