// Copy temporarily into the framework Editor folder, create Temp/PMRLifecycleVerification.request,
// and let Unity refresh. Read Temp/PMRLifecycleVerification.result, then remove the temporary copy.
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using PMR;
using PMR_Command;
using PMR_Model;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
internal static class PMR_LifecycleVerification
{
    private const string Request = "Temp/PMRLifecycleVerification.request";
    private const string Result = "Temp/PMRLifecycleVerification.result";
    static PMR_LifecycleVerification() => EditorApplication.delayCall += Run;

    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    private static void Run()
    {
        if (!File.Exists(Request)) return;
        File.Delete(Request);
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { File.WriteAllText(Result, "SKIP: Play Mode is active"); return; }

        GameObject target = null;
        var scheduler = new PMR_RuntimeScheduler();
        var manager = new PMR_SystemMgr(scheduler);
        var models = new PMR_ModelMgr(scheduler);
        try
        {
            target = new GameObject("PMR temporary lifecycle verification") { hideFlags = HideFlags.HideAndDontSave };
            var host = target.AddComponent<PMR_BaseSystem>();
            Check(target.GetComponent<PMR_SystemLifecycleBridge>() != null, "Unity RequireComponent adds the isolated lifecycle bridge");
            manager.RegisterSystem(host, PMR_RegistrationScope.Scene, "Smoke");
            scheduler.NotifySystemRegistered(host, manager.GetRegistration(host));
            scheduler.InitializeSystem(host, PMR_RegistrationScope.Scene);
            int calls = 0;
            Check(scheduler.TryCall<PMR_BaseSystem>(manager, PMR_RegistrationScope.Scene, "Smoke", null, _ => calls++), "real host business dispatch");
            Check(calls == 1 && host.IsInitialized, "real host initialization");
            var command = new Counter(); host.RegisterCommand(command);
            host.ExecuteCommand<Counter, int>(4);
            Check(command.Value == 4 && host.CommandUndoCount == 1, "real host Command history");
            UnityEngine.Object.DestroyImmediate(host);
            scheduler.UpdateSystems(manager);
            Check(manager.Count == 0 && host.CommandCount == 0 && host.CommandUndoCount == 0 && !host.IsInitialized,
                "destroyed component is pruned; managed lifecycle and Commands are released");
            var global = models.CreateModel<State>();
            var scene = models.CreateModel<State>(PMR_RegistrationScope.Scene, "Smoke");
            models.ClearSceneModels("Smoke");
            Check(scene.Disposals == 1 && global.Disposals == 0, "scene Model isolation");
            models.Clear(); models.Clear();
            Check(global.Disposals == 1, "Model disposal runs once");
            VerifyInitializationRollback();
            File.WriteAllText(Result, "PASS: real Unity lifecycle and Global/Scene initialization rollback, failure cleanup, owner isolation and original exception preservation");
        }
        catch (Exception error) { File.WriteAllText(Result, "FAIL: " + error); }
        finally
        {
            manager.Dispose(); models.Dispose();
            if (target != null) UnityEngine.Object.DestroyImmediate(target);
        }
    }

    private sealed class Counter : PMR_BaseCommand<int>
    {
        public int Value;
        public override void Execute(int value)
        { Value += value; RegisterUndo(() => { Value -= value; return true; }); }
    }
    private sealed class State : PMR_BaseModel
    {
        public int Disposals;
        protected override void OnDisposeModel() => Disposals++;
    }

    private sealed class FailureState : PMR_BaseModel
    {
        public readonly Exception Original = new InvalidOperationException("expected initialization failure");
        public int Disposals;
        protected override void OnInitModel() { Set("partial", true); throw Original; }
        protected override void OnDisposeModel() => Disposals++;
    }

    private static void Set(object target, string name, object value) => typeof(PMR_Framework)
        .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);

    private static bool Contains(Exception error, Exception target)
    {
        if (ReferenceEquals(error, target)) return true;
        if (error is AggregateException aggregate)
            foreach (Exception inner in aggregate.InnerExceptions)
                if (Contains(inner, target)) return true;
        return error.InnerException != null && Contains(error.InnerException, target);
    }

    private static Action IsolateCollection(Type owner, string name)
    {
        object collection = owner.GetField(name, BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        if (collection is IDictionary dictionary)
        {
            var saved = new List<DictionaryEntry>();
            foreach (DictionaryEntry item in dictionary) saved.Add(item);
            dictionary.Clear();
            return () => { dictionary.Clear(); foreach (DictionaryEntry item in saved) dictionary.Add(item.Key, item.Value); };
        }
        var list = (IList)collection;
        var items = new ArrayList(list);
        list.Clear();
        return () => { list.Clear(); foreach (object item in items) list.Add(item); };
    }

    private static void VerifyInitializationRollback()
    {
        Scene previousScene = SceneManager.GetActiveScene();
        Scene testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(testScene);
        var restore = new List<Action>();
        GameObject root = null;
        PMR_Framework framework = null;
        try
        {
            // Isolate declarations without Reset(), which would notify unrelated modules.
            restore.Add(IsolateCollection(typeof(PMR_RuntimeRegistry), "models"));
            restore.Add(IsolateCollection(typeof(PMR_RuntimeRegistry), "services"));
            restore.Add(IsolateCollection(typeof(PMR_RuntimeRegistry), "serviceOrder"));
            restore.Add(IsolateCollection(typeof(PMR_Framework), "pendingSystemRegistrations"));
            restore.Add(IsolateCollection(typeof(PMR_Framework), "pendingModelRegistrations"));
            root = new GameObject("PMR failure verification") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            framework = root.AddComponent<PMR_Framework>();
            var failedGlobal = new FailureState();
            PMR_RuntimeRegistry.RegisterModel(typeof(FailureState), PMR_RegistrationScope.Global, null, () => failedGlobal);
            Exception startupError = null;
            try { typeof(PMR_Framework).GetMethod("Initialize", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(framework, null); }
            catch (TargetInvocationException error) { startupError = error.InnerException; }
            Check(startupError != null && Contains(startupError, failedGlobal.Original), "Global rollback retains startup exception");
            Check(!framework.IsInitialized && framework.SystemMgr == null && framework.ModelMgr == null && framework.Services == null,
                "Global startup failure resets status and releases repositories and services");
            Check(failedGlobal.Disposals == 1 && failedGlobal.DataCount == 0 && !failedGlobal.IsInitialized, "partial Global Model is disposed exactly once");
            framework.Shutdown();
            Check(failedGlobal.Disposals == 1, "repeated shutdown after failure is harmless");

            var scheduler = new PMR_RuntimeScheduler();
            var systems = new PMR_SystemMgr(scheduler);
            var models = new PMR_ModelMgr(scheduler);
            Set(framework, "scheduler", scheduler);
            Set(framework, "systemManager", systems);
            Set(framework, "modelManager", models);
            Set(framework, "serviceContainer", new PMR_ServiceContainer());
            Set(framework, "isInitialized", true);
            var global = models.CreateModel<State>();
            var failedScene = new FailureState();
            const string sceneKey = "__PMRFailureVerification";
            PMR_RuntimeRegistry.RegisterModel(typeof(FailureState), PMR_RegistrationScope.Scene, sceneKey, () => failedScene);
            var sceneObject = new GameObject("PMR temporary Scene owner") { hideFlags = HideFlags.HideAndDontSave };
            sceneObject.transform.SetParent(root.transform, false);
            var scene = sceneObject.AddComponent<ScenesFramework>();
            typeof(PMR_SceneRuntime).GetField("frameworkKey", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(scene, sceneKey);
            Exception sceneError = null;
            try { framework.RegisterSceneRuntime(scene); }
            catch (Exception error) { sceneError = error; }
            Check(sceneError != null && Contains(sceneError, failedScene.Original), "Scene rollback retains startup exception: " + sceneError);
            Check(!scene.IsEntered && scene.Services == null && scene.Systems.Count == 0 && framework.SceneRuntimes.Count == 0 && PMR_SceneRuntime.GetRuntime(testScene) == null,
                "Scene startup failure removes both runtime registrations and services");
            Check(failedScene.Disposals == 1 && global.Disposals == 0 && models.UniqueCount == 1 && framework.IsInitialized,
                "Scene rollback preserves Global owner and disposes partial state once");
            framework.Shutdown();
            Check(global.Disposals == 1, "Global shutdown remains usable after a Scene failure");
        }
        finally
        {
            if (framework != null) framework.Shutdown();
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            for (int i = restore.Count - 1; i >= 0; i--) restore[i]();
            SceneManager.SetActiveScene(previousScene);
            EditorSceneManager.CloseScene(testScene, true);
        }
    }
}
#endif
