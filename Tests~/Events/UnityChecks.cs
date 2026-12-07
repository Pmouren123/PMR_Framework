// Execute through Unity MCP's execute_code in Play Mode. Inspect with pmr_debugger, then call Cleanup().
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using PMR;
using PMR.UnityMCP.Editor.Tools.Scripting;
using UnityEngine;
using UnityEngine.SceneManagement;

public class PMRLiveSignals : PMR_EventCenter
{
    public PMR_Event<int> Changed { get; }
    public PMRLiveSignals() { Changed = CreateEvent<int>(nameof(Changed)); }
}
public sealed class PMRLiveAutomaticSignals : PMRLiveSignals { }
public sealed class PMRLiveFailedSignals : PMRLiveSignals
{ public PMRLiveFailedSignals() { throw new InvalidOperationException("expected event center construction failure"); } }

public sealed class LiveEventCenterChecks : IPMRCommand
{
    private static readonly List<GameObject> objects = new List<GameObject>();
    private static readonly List<Scene> scenes = new List<Scene>();
    private static int checks;
    private static void Check(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); checks++; }

    public void Execute(ExecutionContext ctx)
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode is required.");
        if (MainFrameWork.Instance == null || !MainFrameWork.Instance.IsInitialized)
            throw new InvalidOperationException("An initialized Global framework is required.");
        if (MainFrameWork.HasEventCenter<PMRLiveSignals>()) throw new InvalidOperationException("Already running.");
        try
        {
            PMR_RuntimeRegistry.RegisterEventCenter<PMRLiveAutomaticSignals>(PMR_RegistrationScope.Scene);
            var global = MainFrameWork.CreateEventCenter<PMRLiveSignals>();
            Check(global != null && global.Scope == PMR_RegistrationScope.Global, "Global facade creation");
            var a = MakeScene(ctx, "__PMREventA");
            var b = MakeScene(ctx, "__PMREventB");
            Check(a.IsEntered && b.IsEntered, "Two entered Scene owners");
            Check(a.GetEventCenter<PMRLiveAutomaticSignals>() != null && b.GetEventCenter<PMRLiveAutomaticSignals>() != null,
                "Declarations are automatically created on Scene enter");
            var ca = a.CreateEventCenter<PMRLiveSignals>();
            var cb = b.CreateEventCenter<PMRLiveSignals>();
            Check(ca != null && cb != null && !ReferenceEquals(ca, cb) && !ReferenceEquals(ca, global), "Same type, three independent owners");
            Check(ca.FrameworkKey == "__PMREventA" && cb.FrameworkKey == "__PMREventB", "Scene key binding");
            int av = 0, bv = 0, gv = 0;
            ca.Changed.Register(v => av += v); cb.Changed.Register(v => bv += v); global.Changed.Register(v => gv += v);
            ca.Changed.Invoke(2);
            Check(av == 2 && bv == 0 && gv == 0, "Scene delivery isolation");
            Check(!a.RegisterEventCenter(global) && !MainFrameWork.RegisterEventCenter(ca), "An instance cannot change owner");
            ca.Changed.Clear();
            int afterExit = 0;
            ca.Changed.Register(_ => a.Exit()); ca.Changed.Register(_ => afterExit++);
            ca.Changed.Invoke(1);
            Check(!a.IsEntered && afterExit == 0 && ca.Changed.SubscriberCount == 0 && !ca.IsRegistered,
                "Exit during dispatch clears subscriptions and skips removed callbacks");
            Check(a.GetEventCenter<PMRLiveSignals>() == null && cb.Changed.SubscriberCount == 1 && global.Changed.SubscriberCount == 1,
                "Exit only cleans its owner");
            a.Enter();
            Check(a.GetEventCenter<PMRLiveAutomaticSignals>() != null && a.GetEventCenter<PMRLiveSignals>() == null,
                "Re-entry recreates declared centers only");
            Check(!a.RegisterEventCenter(ca), "Released instances cannot be registered again");
            PMR_RuntimeRegistry.RegisterEventCenter<PMRLiveFailedSignals>(PMR_RegistrationScope.Scene, "__PMREventFailure");
            var failed = MakeScene(ctx, "__PMREventFailure", false);
            bool threw = false;
            try { failed.Enter(); }
            catch (Exception error) { threw = error.ToString().Contains("expected event center construction failure"); }
            Check(threw && !failed.IsEntered && failed.EventCenters.Count == 0, "Failed Scene entry rolls back centers and retains constructor failure");
            Check(b.IsEntered && cb.IsRegistered && global.IsRegistered, "Failed Scene startup preserves other owners");
            // Leave a subscriber on A too, for scoped diagnostic readback.
            a.GetEventCenter<PMRLiveAutomaticSignals>().Changed.Register(_ => { });
            ctx.Log("PASS: " + checks + " real Unity Global/Scene event center lifecycle checks. Diagnostic fixtures remain until Cleanup().");
        }
        catch { Cleanup(); throw; }
    }

    private static ScenesFramework MakeScene(ExecutionContext ctx, string name, bool enter = true)
    {
        var scene = SceneManager.CreateScene(name);
        scenes.Add(scene);
        var root = new GameObject(name);
        ctx.RegisterObjectCreation(root);
        objects.Add(root);
        SceneManager.MoveGameObjectToScene(root, scene);
        var owner = root.AddComponent<ScenesFramework>();
        if (enter) owner.Enter();
        return owner;
    }

    public static void Cleanup()
    {
        foreach (var root in objects)
        {
            if (root == null) continue;
            var owner = root.GetComponent<ScenesFramework>();
            if (owner != null) owner.Exit();
            UnityEngine.Object.Destroy(root);
        }
        objects.Clear();
        foreach (var scene in scenes)
            if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
        scenes.Clear();
        MainFrameWork.DestroyEventCenter<PMRLiveSignals>();
        var registrations = (IDictionary)typeof(PMR_RuntimeRegistry)
            .GetField("eventCenters", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        registrations.Remove(typeof(PMRLiveAutomaticSignals)); registrations.Remove(typeof(PMRLiveFailedSignals));
    }
}
