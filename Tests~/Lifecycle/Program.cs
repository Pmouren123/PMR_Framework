using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using PMR;
using PMR_Model;
using PMR_System;

internal static class Program
{
    private static int checks;
    private static readonly List<string> calls = new List<string>();
    private static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); checks++; }

    private sealed class Host : PMR_BaseSystem, IUpdateSystem, ILateUpdateSystem, IFixedUpdateSystem, IAsyncInitSystem
    {
        public string Id;
        public int Order;
        public Action Init, Dispose, Tick;
        public int InitCount, DisposeCount, UnregisterCount;
        public Action<float> Progress;
        public T ReadModel<T>() where T : class => GetLocalModel<T>();
        public T ReadSystem<T>() where T : class, ISystem => GetLocalSystem<T>();
        public override int Priority => Order;
        protected override void OnInitSystem() { InitCount++; Init?.Invoke(); }
        protected override void OnDisposeSystem() { DisposeCount++; calls.Add("dispose:" + Id); Dispose?.Invoke(); }
        protected override void OnUnregisterSystem(PMR_SystemRegistrationInfo info) => UnregisterCount++;
        public void OnSystemUpdate() { calls.Add(Id); Tick?.Invoke(); }
        public void OnSystemLateUpdate() => calls.Add("late:" + Id);
        public void OnSystemFixedUpdate() => calls.Add("fixed:" + Id);
        public IEnumerator OnAsyncInit(Action<float> progress = null)
        { calls.Add("async:" + Id); Progress = progress; progress?.Invoke(0.5f); yield return null; }
    }
    private interface IData { }
    private sealed class Data : PMR_BaseModel, IData
    {
        public static Action<Data> Initializing;
        public int InitCount, DisposeCount;
        protected override void OnInitModel() { InitCount++; Initializing?.Invoke(this); }
        protected override void OnDisposeModel() => DisposeCount++;
    }
    private sealed class OtherData : PMR_BaseModel { }

    private static void Run(IEnumerator routine)
    {
        try
        {
            while (routine.MoveNext())
                if (routine.Current is IEnumerator child) Run(child);
        }
        finally { (routine as IDisposable)?.Dispose(); }
    }

    public static void Main()
    {
        var scheduler = new PMR_RuntimeScheduler();
        var manager = new PMR_SystemMgr(scheduler);
        PMR_Framework.Instance = new PMR_Framework { SystemMgr = manager };
        var first = new Host { Id = "first", Order = -1 };
        var second = new Host { Id = "second" };
        var third = new Host { Id = "third" };
        manager.RegisterSystem(second);
        manager.RegisterSystem(first);
        manager.RegisterSystem(third);
        Check(ReferenceEquals(manager.GetSystem<Host>(), first) && first.InitCount == 0, "query must not initialize");
        scheduler.UpdateSystems(manager);
        Check(calls.Count == 0, "uninitialized Systems must not tick");
        Check(manager.TryGetSystem(PMR_RegistrationScope.Global, "", out Host cached) && ReferenceEquals(cached, first) && first.InitCount == 0, "cached query has no initialization side effects");
        Check(scheduler.InitializeSystem<Host>(manager, PMR_RegistrationScope.Global, "", null) && first.InitCount == 1, "explicit initialization uses existing target");
        scheduler.InitializeSystem<Host>(manager, PMR_RegistrationScope.Global, "", null);
        Check(first.InitCount == 1, "initialization is idempotent");
        scheduler.InitializeSystem(second, PMR_RegistrationScope.Scene);
        scheduler.InitializeSystem(third, PMR_RegistrationScope.Scene);
        calls.Clear(); scheduler.UpdateSystems(manager);
        Check(string.Join(",", calls) == "first,second,third", "priority and equal-priority registration order");
        calls.Clear(); first.enabled = false; scheduler.LateUpdateSystems(manager); scheduler.FixedUpdateSystems(manager);
        Check(string.Join(",", calls) == "late:first,late:second,late:third,fixed:first,fixed:second,fixed:third", "Unity enabled flag does not control PMR lifecycle");
        var added = new Host { Id = "added" };
        first.Tick = () => { manager.UnRegisterSystem(second); manager.RegisterSystem(added); scheduler.InitializeSystem(added, PMR_RegistrationScope.Scene); };
        calls.Clear(); scheduler.UpdateSystems(manager);
        Check(string.Join(",", calls) == "first,dispose:second,third", "removed Systems skip current snapshot; new Systems wait");
        first.Tick = null; calls.Clear(); scheduler.UpdateSystems(manager);
        Check(string.Join(",", calls) == "first,third,added", "new registration joins next tick");
        Check(second.DisposeCount == 1 && second.UnregisterCount == 1, "unregistration owns exactly one release");
        first.Tick = () => { manager.UnRegisterSystem(added); manager.RegisterSystem(added); scheduler.InitializeSystem(added, PMR_RegistrationScope.Scene); };
        calls.Clear(); scheduler.UpdateSystems(manager);
        Check(string.Join(",", calls) == "first,dispose:added,third", "re-registering the same instance invalidates its old dispatch entry");
        first.Tick = null;
        third.Destroyed = true; scheduler.UpdateSystems(manager);
        Check(!manager.IsRegistered(third) && third.DisposeCount == 1, "destroyed Unity component is pruned and disposed");
        var scene = new Host { Id = "scene" };
        manager.RegisterSystem(scene, PMR_RegistrationScope.Scene, "Battle");
        Check(manager.GetSystem<Host>(PMR_RegistrationScope.Scene, "Missing") == null, "no cross-scene lookup");
        scheduler.InitializeSystem<Host>(manager, PMR_RegistrationScope.Scene, "Battle", null);
        manager.UnRegisterSceneSystems("Battle");
        Check(scene.DisposeCount == 1 && scene.UnregisterCount == 1 && manager.IsRegistered(first), "scene release uses scheduler without touching global Systems");
        var reentrant = new Host { Id = "reentrant" };
        manager.RegisterSystem(reentrant);
        reentrant.Init = () => manager.UnRegisterSystem(reentrant);
        scheduler.InitializeSystem(reentrant, PMR_RegistrationScope.Scene);
        Check(!reentrant.IsInitialized && reentrant.DisposeCount == 1, "unregistration during init cannot leave a ready orphan");
        var recursive = new Host { Id = "recursive" };
        recursive.Dispose = () => scheduler.DisposeSystem(recursive);
        scheduler.InitializeSystem(recursive, PMR_RegistrationScope.Scene); scheduler.DisposeSystem(recursive);
        Check(recursive.DisposeCount == 1, "recursive disposal is guarded");
        var retry = new Host { Id = "retry", Init = () => throw new InvalidOperationException() };
        try { scheduler.InitializeSystem(retry, PMR_RegistrationScope.Scene); } catch (InvalidOperationException) { }
        retry.Init = null; scheduler.InitializeSystem(retry, PMR_RegistrationScope.Scene);
        Check(retry.IsInitialized && retry.InitCount == 2, "failed init releases reentrancy guard for retry");
        var services = new PMR_ServiceContainer();
        using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Scene, "Outer", null))
        {
            Check(scheduler.TryCall<Host>(manager, PMR_RegistrationScope.Global, "", services, target =>
            {
                Check(ReferenceEquals(target, first) && PMR_RuntimeContext.CurrentScope == PMR_RegistrationScope.Global &&
                    ReferenceEquals(PMR_RuntimeContext.CurrentServices, services), "business call uses the selected owner context");
            }), "business call resolves its ready System");
            Check(PMR_RuntimeContext.CurrentScope == PMR_RegistrationScope.Scene && PMR_RuntimeContext.CurrentSceneName == "Outer", "business call restores caller context");
        }
        Check(scheduler.TryQuery(manager, PMR_RegistrationScope.Global, "", services, (Host target) => target.Id, out string id) && id == "first", "typed business query returns its value");
        Check(!scheduler.TryCall<Host>(manager, PMR_RegistrationScope.Scene, "Missing", services, _ => throw new Exception()), "missing scene does not create or fall back");
        try { scheduler.TryCall<Host>(manager, PMR_RegistrationScope.Global, "", services, _ => throw new InvalidOperationException("business")); }
        catch (InvalidOperationException error) { Check(error.Message == "business", "business exceptions propagate without being swallowed"); }
        Check(PMR_RuntimeContext.CurrentServices == null, "exception restores runtime context");
        var lazy = new Host { Id = "lazy" };
        manager.RegisterSystem(lazy, PMR_RegistrationScope.Scene, "Lazy");
        Check(!scheduler.TryCall<Host>(manager, PMR_RegistrationScope.Scene, "Lazy", services, _ => throw new Exception()) && lazy.InitCount == 0, "business dispatch never initializes a deferred System");
        Check(scheduler.InitializeSystem<Host>(manager, PMR_RegistrationScope.Scene, "Lazy", services), "explicit scene initialization succeeds");
        Check(scheduler.TryCall<Host>(manager, PMR_RegistrationScope.Scene, "Lazy", services, target => Check(target.IsInitialized, "call runs after initialization")) && lazy.InitCount == 1, "business dispatch uses ready System");
        Check(!scheduler.InitializeSystem<Host>(manager, PMR_RegistrationScope.Scene, "Missing", services), "explicit initialization never creates or falls back");
        manager.UnRegisterSceneSystems("Lazy");
        calls.Clear(); Run(scheduler.AsyncInitSystems(manager));
        Check(string.Join(",", calls) == "async:first,async:added" && scheduler.AsyncInitProgress == 1f && !scheduler.IsAsyncInitializing, "async snapshot follows manager order and completes");
        var asyncBatch = scheduler.AsyncInitSystems(manager);
        Check(asyncBatch.MoveNext(), "async batch starts");
        Run((IEnumerator)asyncBatch.Current); scheduler.CancelAsyncInitialization(); first.Progress(1f);
        Check(!asyncBatch.MoveNext() && scheduler.AsyncInitProgress == 0f && !scheduler.IsAsyncInitializing, "cancellation invalidates stale callbacks");
        calls.Clear(); manager.Dispose();
        Check(string.Join(",", calls) == "dispose:added,dispose:first" && manager.Count == 0, "shutdown reverses System order");

        var models = new PMR_ModelMgr(scheduler);
        PMR_Framework.Instance.ModelMgr = models;
        var global = models.CreateModel<Data>();
        var battle = models.CreateModel<Data>(PMR_RegistrationScope.Scene, "Battle");
        var other = models.CreateModel<Data>(PMR_RegistrationScope.Scene, "Other");
        var owned = new Host { Id = "owned" };
        manager.RegisterSystem(owned, PMR_RegistrationScope.Scene, "Battle");
        scheduler.InitializeSystem(owned, PMR_RegistrationScope.Scene);
        Check(ReferenceEquals(owned.ReadModel<Data>(), battle) && ReferenceEquals(owned.ReadSystem<Host>(), owned), "System dependency helpers use their own scene");
        var globalHost = new Host { Id = "global" };
        var otherHost = new Host { Id = "other" };
        manager.RegisterSystem(globalHost);
        manager.RegisterSystem(otherHost, PMR_RegistrationScope.Scene, "Other");
        scheduler.InitializeSystem(globalHost, PMR_RegistrationScope.Scene);
        scheduler.InitializeSystem(otherHost, PMR_RegistrationScope.Scene);
        using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Scene, "Other", services))
        {
            Check(ReferenceEquals(owned.ReadModel<Data>(), battle) && ReferenceEquals(owned.ReadSystem<Host>(), owned), "local ownership ignores another additive scene's ambient context");
            Check(ReferenceEquals(globalHost.ReadModel<Data>(), global) && ReferenceEquals(globalHost.ReadSystem<Host>(), globalHost), "Global local lookup ignores scene context");
        }
        Check(scheduler.TryQuery(manager, PMR_RegistrationScope.Scene, "Battle", services, (Host h) => h.ReadModel<Data>(), out Data battleResult) && ReferenceEquals(battleResult, battle), "Battle dispatch resolves Battle local dependencies");
        Check(scheduler.TryQuery(manager, PMR_RegistrationScope.Scene, "Other", services, (Host h) => h.ReadModel<Data>(), out Data otherResult) && ReferenceEquals(otherResult, other), "Other additive scene resolves its own same-type dependencies");
        owned.Dispose = () => Check(ReferenceEquals(owned.ReadModel<Data>(), battle), "owner Model remains accessible during System disposal");
        manager.UnRegisterSceneSystems("Battle");
        Check(!manager.IsRegistered(owned) && manager.IsRegistered(otherHost) && manager.IsRegistered(globalHost), "exiting one additive scene preserves the other and Global");
        Check(global.InitCount == 1 && battle.InitCount == 1 && !ReferenceEquals(global, battle), "models are owner-isolated and initialized once");
        Check(ReferenceEquals(models.GetModel<IData>(), global) && models.GetModel<IData>() == global, "cached interface model lookup");
        Check(!models.TryCreateModel<Data>(out _) && !models.HasModel<OtherData>(), "duplicate creation and absent model queries");
        models.ClearSceneModels("Battle");
        Check(battle.DisposeCount == 1 && global.DisposeCount == 0 && other.DisposeCount == 0, "scene Model release stays within its owner");
        Check(owned.ReadModel<Data>() == null && ReferenceEquals(otherHost.ReadModel<Data>(), other), "missing local model never falls back to another owner");
        global.Set("coins", 5); models.DestroyModel<IData>();
        Check(global.DisposeCount == 1 && global.DataCount == 0 && !models.HasModel<Data>(), "destroy clears every mapping and model store");
        var deferred = new Data();
        models.RegisterModel(typeof(Data), deferred, PMR_RegistrationScope.Global, "", false);
        Check(models.GetModel<Data>() == deferred && deferred.InitCount == 0, "model query preserves deferred initialization");
        Check(ReferenceEquals(models.GetModel<IData>(), deferred) && ReferenceEquals(models.GetModel<IData>(), deferred) && deferred.InitCount == 0, "cached model interface queries never initialize");
        Data.Initializing = model =>
        {
            Check(ReferenceEquals(models.GetModel<Data>(), model), "model query returns in-progress instance");
            Check(!models.InitializeModel<Data>(), "circular explicit initialization does not re-enter hook");
        };
        Check(models.InitializeModel<IData>(), "explicit model initialization succeeds"); Data.Initializing = null;
        Check(deferred.InitCount == 1 && deferred.IsInitialized, "model circular lookup initializes once");
        models.DestroyModel<Data>();
        Data.Initializing = model => models.DestroyModel<Data>();
        var removed = models.CreateModel<Data>(); Data.Initializing = null;
        Check(!removed.IsInitialized && removed.DisposeCount == 1 && !models.HasModel<Data>(), "model removed during init is disposed after the hook");
        models.Clear(); models.Clear();
        Check(other.DisposeCount == 1 && models.UniqueCount == 0, "model shutdown disposes once");
        manager.Dispose();

        var destroyedHost = new Host { Id = "destroyed without bridge" };
        manager.RegisterSystem(destroyedHost);
        scheduler.NotifySystemRegistered(destroyedHost, manager.GetRegistration(destroyedHost));
        scheduler.InitializeSystem(destroyedHost, PMR_RegistrationScope.Scene);
        Check(destroyedHost.gameObject.Components.Count == 1, "System registration adds no lifecycle companion");
        destroyedHost.Destroyed = true;
        scheduler.UpdateSystems(manager);
        scheduler.LateUpdateSystems(manager);
        Check(destroyedHost.DisposeCount == 1 && destroyedHost.UnregisterCount == 1 && !manager.IsRegistered(destroyedHost),
            "scheduler releases a destroyed System once without a Unity bridge");
        var destroyedFirst = new Host { Id = "destroyed sibling" };
        var destroyedFailing = new Host { Id = "destroyed failing", Dispose = () => throw new InvalidOperationException("expected prune failure") };
        foreach (var host in new[] { destroyedFirst, destroyedFailing })
        {
            manager.RegisterSystem(host);
            scheduler.InitializeSystem(host, PMR_RegistrationScope.Scene);
            host.Destroyed = true;
        }
        Exception pruneFailure = null;
        try { scheduler.UpdateSystems(manager); } catch (AggregateException error) { pruneFailure = error; }
        Check(pruneFailure != null && destroyedFirst.DisposeCount == 1 && destroyedFailing.DisposeCount == 1 && manager.Count == 0,
            "destroyed System cleanup continues after a sibling disposal failure");
        scheduler.UpdateSystems(manager);
        Check(destroyedFirst.DisposeCount == 1 && destroyedFailing.DisposeCount == 1, "failed destruction cleanup never repeats disposal");
        Check(typeof(PMR_BaseSystem).GetMethod("InitSystem") == null && typeof(PMR_BaseSystem).GetMethod("DisposeSystem") == null, "consumers cannot invoke public lifecycle bypasses");
        Check(typeof(PMR_BaseSystem).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic) == null &&
            typeof(PMR_BaseSystem).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic) == null, "business base exposes no Unity lifecycle hooks");
        checks += FailureChecks.Run();
        checks += SlotChecks.Run();
        checks += SlotInitializationChecks.Run();
        checks += SlotAsyncChecks.Run().GetAwaiter().GetResult();
        checks += SlotAssetChecks.Run().GetAwaiter().GetResult();
        Console.WriteLine($"PASS: {checks} lifecycle checks");
    }
}
