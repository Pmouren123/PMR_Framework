using System;
using System.Linq;
using PMR;
using PMR.Editor;

internal class CodeSignals : PMR_EventCenter
{
    public PMR_Event<int> Changed { get; }
    public PMR_Event Ping = null;
    public CodeSignals() => throw new Exception("Static inspection must never construct centers");
}
internal sealed class InheritedCodeSignals : CodeSignals { }
internal sealed class OtherCodeSignals { public PMR_Event<int> Changed = null; }
internal sealed class FacadeCodeSignals : PMR_EventCenter
{
    public const string Changed = "changed";
    public const string Ping = "ping";
    public FacadeCodeSignals() { CreateEvent<int>(Changed); CreateEvent(Ping); }
}
internal static class FacadeCodeConsumer
{
    internal static void Send(FacadeCodeSignals center) { center.Invoke(FacadeCodeSignals.Changed, 7); center.Invoke(FacadeCodeSignals.Ping); }
    internal static void Bind(FacadeCodeSignals center)
    {
        var alias = center;
        alias.Register<int>(FacadeCodeSignals.Changed, OnChanged, 2);
        alias.Register(FacadeCodeSignals.Ping, OnPing);
        alias.UnRegister<int>(FacadeCodeSignals.Changed, OnChanged);
    }
    internal static void OnChanged(int value) { }
    internal static void OnPing() { }
}
internal sealed class CodeConsumer
{
    private PMR_Event<int> alias;
    private PMR_Event<int> Forward(CodeSignals center) => center.Changed;
    public void Bind(CodeSignals center)
    {
        var ev = center.Changed;
        ev.Register(OnChanged, 2);
        ev.Register(value => Console.WriteLine(value));
        ev.UnRegister(OnChanged);
        alias = center.Changed;
    }
    public void Raise(CodeSignals center, bool condition)
    {
        var ev = condition ? center.Changed : center.Changed;
        ev.Invoke(1);
        Forward(center).Invoke(2);
        alias.Invoke(3);
        center.Ping?.Invoke();
    }
    public void Other(OtherCodeSignals center) => center.Changed.Invoke(4);
    private void OnChanged(int value) { }
}
internal static class CodeIndexChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var index = PMR_EventCodeIndex.Build(new[] { typeof(CodeSignals).Assembly });
        var changed = index.GetSites(typeof(CodeSignals), "Changed");
        check(changed.Count(s => !s.Subscription && s.Caller.Name == "Raise") == 3,
            "Static callers resolve property, branch/local alias, forwarding helper and field alias");
        check(changed.Any(s => s.Subscription && s.Caller.Name == "Bind" && s.Callback?.Name == "OnChanged"),
            "Static subscribers include method groups and finite Register overload");
        check(changed.Any(s => s.Subscription && s.Callback != null && s.Callback.Name.Contains("<Bind>")),
            "Static subscribers include cached lambdas");
        check(changed.Count(s => s.Subscription && s.Caller.Name == "Bind") == 2,
            "UnRegister does not appear as a subscription and dataflow visits do not duplicate sites");
        check(!changed.Any(s => s.Caller.Name == "Other"), "Same event member name on another type is isolated");
        check(index.GetSites(typeof(CodeSignals), "Ping").Any(s => s.Caller.Name == "Raise"), "Fields and null-conditional Invoke are resolved");
        check(index.GetSites(typeof(InheritedCodeSignals), "Changed").Any(s => s.Caller.Name == "Raise"), "Inherited event members retain their code relationships");
        check(index.UnreadableMethods == 0, "Fixture methods can all be decoded without executing business code");
        var definitions = index.GetDefinitions(typeof(FacadeCodeSignals)).ToArray();
        check(definitions.Length == 2 && definitions.Any(d => d.Name == "changed" && d.EventType == typeof(PMR_Event<int>)),
            "Center definitions are indexed without public event fields or instance construction");
        var facade = index.GetSites(typeof(FacadeCodeSignals), FacadeCodeSignals.Changed);
        check(facade.Any(s => !s.Subscription && s.Caller.Name == "Send"), "Center Invoke API is indexed by event key and receiver type");
        check(facade.Count(s => s.Subscription && s.Callback?.Name == "OnChanged") == 1, "Center Register API resolves typed callbacks and aliases, excluding UnRegister");
        check(index.GetSites(typeof(FacadeCodeSignals), FacadeCodeSignals.Ping).Any(s => s.Subscription && s.Callback?.Name == "OnPing"),
            "Center untyped API remains separate from payload events");
    }
}
