using System;
using PMR;
using PMR_Command;
using PMR_Model;
using PMR_System;

internal static class FailureChecks
{
    private sealed class Host : PMR_BaseSystem
    {
        public Action Init, Release, Unregister, SceneExit;
        public int Releases;
        protected override void OnInitSystem() => Init?.Invoke();
        protected override void OnDisposeSystem() { Releases++; Release?.Invoke(); }
        protected override void OnUnregisterSystem(PMR_SystemRegistrationInfo _) => Unregister?.Invoke();
        protected override void OnSceneRuntimeDestroying() => SceneExit?.Invoke();
    }
    private sealed class Receipt : PMR_BaseCommand
    {
        public bool Fail;
        public int Releases;
        public override void Execute() => RegisterUndo(() => true);
        protected override void OnUnRegisterCommand(PMR_BaseSystem _) { Releases++; if (Fail) throw new Exception("command release"); }
    }
    private sealed class OtherReceipt : PMR_BaseCommand
    {
        public int Releases;
        public override void Execute() { }
        protected override void OnUnRegisterCommand(PMR_BaseSystem _) => Releases++;
    }
    private sealed class Data : PMR_BaseModel
    {
        public Action Init, Release;
        public int Releases;
        protected override void OnInitModel() => Init?.Invoke();
        protected override void OnDisposeModel() { Releases++; Release?.Invoke(); }
    }
    private static bool Contains(Exception error, Exception target)
    {
        if (ReferenceEquals(error, target)) return true;
        if (error is AggregateException aggregate)
            foreach (Exception inner in aggregate.InnerExceptions)
                if (Contains(inner, target)) return true;
        return error.InnerException != null && Contains(error.InnerException, target);
    }
    private static Exception Failure(Action action)
    {
        try { action(); }
        catch (Exception error) { return error; }
        throw new Exception("Expected lifecycle failure");
    }

    internal static int Run()
    {
        int checks = 0;
        void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        var scheduler = new PMR_RuntimeScheduler();
        var systems = new PMR_SystemMgr(scheduler);
        var models = new PMR_ModelMgr(scheduler);
        PMR_Framework previous = PMR_Framework.Instance;
        PMR_Framework.Instance = new PMR_Framework { SystemMgr = systems, ModelMgr = models };
        try
        {
            var original = new InvalidOperationException("init");
            var rollback = new InvalidOperationException("rollback");
            var host = new Host();
            var command = new Receipt();
            int resources = 0;
            host.Init = () => { resources++; host.RegisterCommand(command); throw original; };
            host.Release = () => resources--;
            Check(ReferenceEquals(Failure(() => scheduler.InitializeSystem(host, PMR_RegistrationScope.Scene)), original), "successful rollback preserves original initialization exception identity");
            Check(resources == 0 && !host.IsInitialized && host.Releases == 1, "partial System initialization releases resources");
            Check(host.CommandCount == 0 && command.Owner == null && command.Releases == 1, "failed initialization releases Commands");
            scheduler.DisposeSystem(host);
            Check(host.Releases == 1, "rolled-back System is not disposed twice");
            host.Init = () => resources++;
            scheduler.InitializeSystem(host, PMR_RegistrationScope.Scene);
            Check(host.IsInitialized && resources == 1, "System retry has no residual resources");
            scheduler.DisposeSystem(host);
            Check(resources == 0 && host.Releases == 2, "successful retry owns a new disposal");

            host.Init = () => throw original;
            host.Release = () => throw rollback;
            Exception combined = Failure(() => scheduler.InitializeSystem(host, PMR_RegistrationScope.Scene));
            Check(Contains(combined, original) && Contains(combined, rollback), "rollback failure retains initialization and cleanup exceptions");
            Check(!host.IsInitialized && !host.IsInitializing, "failed rollback resets System flags");

            var good = new Host();
            var bad = new Host { Unregister = () => throw original, Release = () => throw rollback };
            var badCommand = new Receipt { Fail = true };
            var otherCommand = new OtherReceipt();
            systems.RegisterSystem(good);
            systems.RegisterSystem(bad);
            scheduler.InitializeSystem(good, PMR_RegistrationScope.Scene);
            scheduler.InitializeSystem(bad, PMR_RegistrationScope.Scene);
            bad.RegisterCommand(otherCommand);
            bad.RegisterCommand(badCommand);
            bad.ExecuteCommand<Receipt>();
            int notifications = 0;
            Action<ISystem> listener = _ => notifications++;
            PMR_FrameworkEventCenter.UnregisterSystem.Register(listener);
            Exception cleanup;
            try { cleanup = Failure(systems.Dispose); }
            finally { PMR_FrameworkEventCenter.UnregisterSystem.UnRegister(listener); }
            Check(Contains(cleanup, original) && Contains(cleanup, rollback), "System cleanup reports all lifecycle failures");
            Check(systems.Count == 0 && good.Releases == 1 && bad.Releases == 1, "one System failure does not stop remaining disposal");
            Check(bad.CommandCount == 0 && bad.CommandUndoCount == 0 && badCommand.Owner == null && otherCommand.Owner == null && otherCommand.Releases == 1, "Command failure does not leave later Commands or Undo receipts");
            Check(notifications == 2, "unregister notifications survive failing hooks");
            systems.Dispose();
            Check(good.Releases == 1 && bad.Releases == 1, "shutdown is repeatable after aggregate failure");

            var global = new Host();
            var scene = new Host { SceneExit = () => throw original };
            var scene2 = new Host();
            systems.RegisterSystem(global);
            systems.RegisterSystem(scene, PMR_RegistrationScope.Scene, "A");
            systems.RegisterSystem(scene2, PMR_RegistrationScope.Scene, "A");
            scheduler.InitializeSystem(scene, PMR_RegistrationScope.Scene);
            scheduler.InitializeSystem(scene2, PMR_RegistrationScope.Scene);
            Check(Contains(Failure(() => systems.UnRegisterSceneSystems("A")), original), "Scene destruction notification failure is reported");
            Check(scene.Releases == 1 && scene2.Releases == 1 && systems.Count == 1 && systems.IsRegistered(global), "Scene destruction hook cannot prevent scoped cleanup");
            systems.Dispose();

            var data = new Data { Init = () => throw original };
            data.Release = () => data.Set("released", true);
            Check(ReferenceEquals(Failure(() => models.RegisterModel(typeof(Data), data, PMR_RegistrationScope.Global, "")), original), "Model initialization preserves original exception");
            Check(!models.HasModel<Data>() && data.Releases == 1 && data.DataCount == 0 && !data.IsInitialized, "failed Model registration removes mappings and partial data");
            data.Init = null;
            models.RegisterModel(typeof(Data), data, PMR_RegistrationScope.Global, "");
            Check(data.IsInitialized, "failed Model can be explicitly registered again");
            data.Release = () => throw rollback;
            var sceneData = models.CreateModel<Data>(PMR_RegistrationScope.Scene, "A");
            var otherData = models.CreateModel<Data>(PMR_RegistrationScope.Scene, "B");
            sceneData.Release = () => throw original;
            Check(Contains(Failure(() => models.ClearSceneModels("A")), original), "Scene Model release failure is reported");
            Check(sceneData.Releases == 1 && !models.HasModel<Data>(PMR_RegistrationScope.Scene, "A") && otherData.Releases == 0 && data.IsInitialized, "failed Scene Model release stays owner-isolated");
            Check(Contains(Failure(models.Clear), rollback), "global Model release failure is reported");
            Check(models.UniqueCount == 0 && models.Count == 0 && otherData.Releases == 1 && !data.IsInitialized, "failed Model release still clears all other Models and flags");
            models.Clear();
            Check(data.Releases == 2 && otherData.Releases == 1, "Model release is not repeated after a failure");
        }
        finally
        {
            PMR_Framework.Instance = previous;
        }
        return checks;
    }
}
