using System;
using System.Reflection;
using PMR;

internal static class PlayerProgram
{
    private sealed class PlayerCenter : PMR_EventCenter
    {
        public PlayerCenter() { CreateEvent<int>("value"); CreateEvent("ping"); }
    }
    public static void Main()
    {
        int checks = 0;
        void Check(bool value) { if (!value) throw new Exception("Player diagnostic isolation failed: " + checks); checks++; }
        var type = typeof(PMR_Event);
        foreach (string name in new[] { "PMR_EventStats", "PMR_EventCallerTracker", "PMR_EventCallerInfo", "IPMR_EventCallerDiagnostics", "PMR_EventSubscriberInfo" })
            Check(type.Assembly.GetType("PMR." + name) == null);
        foreach (var eventType in new[] { type, typeof(PMR_Event<int>) })
        {
            Check(eventType.GetProperty("InvokeCount") == null);
            Check(eventType.GetMethod("GetCallers") == null);
            Check(eventType.GetMethod("GetSubscribers") == null);
            Check(eventType.GetField("callerTracker", BindingFlags.NonPublic | BindingFlags.Instance) == null);
            Check((eventType.GetMethod("Invoke").GetMethodImplementationFlags() & MethodImplAttributes.NoInlining) == 0);
        }
        var ev = new PMR_Event(); int count = 0;
        ev.Register(() => { count++; ev.Invoke(); }, 1); ev.Invoke();
        Check(count == 1 && ev.SubscriberCount == 0);
        var value = new PMR_Event<int>(); int sum = 0;
        value.Register(v => sum += v, 2); value.Invoke(3); value.Invoke(3); value.Invoke(3);
        Check(sum == 6 && value.SubscriberCount == 0);
        var center = new PlayerCenter(); center.Bind(PMR_RegistrationScope.Global, "");
        int received = 0, pings = 0;
        UnityEngine.Events.UnityAction<int> callback = v => received += v;
        center.Register<int>("value", callback); center.Invoke("value", 5); center.UnRegister<int>("value", callback); center.Invoke("value", 5);
        center.Register("ping", () => pings++, 1); center.Invoke("ping"); center.Invoke("ping");
        Check(received == 5 && pings == 1 && center.HasEvent<int>("value"));
        Check((typeof(PMR_EventCenter).GetMethod("Invoke", new[] { typeof(string) }).GetMethodImplementationFlags() & MethodImplAttributes.NoInlining) == 0);
        center.Release();
        value.Register(v => sum += v); value.Clear(); value.Invoke(3);
        Check(sum == 6 && value.SubscriberCount == 0);
        Console.WriteLine("PASS: " + checks + " Player macro / dispatch checks (without Editor or diagnostic symbols)");
    }
}
