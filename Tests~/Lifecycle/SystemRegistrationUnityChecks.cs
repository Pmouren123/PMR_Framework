using System;
using System.Collections;
using System.Reflection;
using PMR;
using UnityEngine;
using PMR.UnityMCP.Editor.Tools.Scripting;

public sealed class PMR_SystemRegistrationUnityChecks : IPMRCommand
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    public void Execute(ExecutionContext ctx)
    {
        Check(Application.isPlaying, "Run these checks in Play Mode.");
        var framework = PMR_Framework.Instance;
        Check(framework != null && framework.IsInitialized, "A ready framework is required.");
        var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (GameObject root in activeScene.GetRootGameObjects())
            Check(root.GetComponentInChildren<ScenesFramework>(true) == null,
                "Use a scene without an existing ScenesFramework.");
        var systemsField = typeof(PMR_RuntimeRegistry).GetField("systems", BindingFlags.NonPublic | BindingFlags.Static);
        var orderField = typeof(PMR_RuntimeRegistry).GetField("systemOrder", BindingFlags.NonPublic | BindingFlags.Static);
        var declarations = (IDictionary)systemsField.GetValue(null);
        var order = (IList)orderField.GetValue(null);
        Check(!declarations.Contains(typeof(PMR_BaseSystem)), "The base System must not already be declared.");
        Check(!PMR_Framework.HasSystem<RegistrationGlobalProbe>(), "Global probe must initially be absent.");
        GameObject ownerObject = null;
        GameObject placedObject = null;
        RegistrationGlobalProbe global = null;
        ScenesFramework sceneOwner = null;
        try
        {
            // Declarations alone must not materialize components.
            PMR_RuntimeRegistry.RegisterSystem<RegistrationGlobalProbe>();
            Check(!PMR_Framework.HasSystem<RegistrationGlobalProbe>(), "Declaration must not instantiate a Global System.");
            global = PMR_Framework.CreateSystem<RegistrationGlobalProbe>();
            Check(global != null && global.IsInitialized, "Explicit Global creation must initialize a declared System.");
            ctx.RegisterObjectCreation(global.gameObject);
            Check(global.GetComponents<MonoBehaviour>().Length == 1, "Global creation must attach only the requested System.");
            Check(!PMR_Framework.TryCreateSystem<RegistrationGlobalProbe>(out var duplicateGlobal),
                "Explicit Global creation must still reject duplicates.");

            const string key = "__PMRPlacedSystemRegression";
            PMR_RuntimeRegistry.RegisterSystem<PMR_BaseSystem>(PMR_RegistrationScope.Scene, sceneKey: key);
            ownerObject = new GameObject("PMR System registration regression");
            ctx.RegisterObjectCreation(ownerObject);
            sceneOwner = ownerObject.AddComponent<ScenesFramework>();
            ctx.RegisterObjectModification(sceneOwner);
            typeof(PMR_SceneRuntime).GetField("frameworkKey", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(sceneOwner, key);
            sceneOwner.Enter();
            Check(sceneOwner.IsEntered && sceneOwner.Systems.Count == 0 && ownerObject.transform.childCount == 0,
                "Scene entry must not create a missing declared System.");
            sceneOwner.Exit();
            sceneOwner.Enter();
            Check(sceneOwner.Systems.Count == 0, "Repeated Scene entry must not create a missing System.");
            sceneOwner.Exit();

            placedObject = new GameObject("Inactive placed System");
            ctx.RegisterObjectCreation(placedObject);
            placedObject.transform.SetParent(ownerObject.transform, false);
            placedObject.SetActive(false);
            var placed = placedObject.AddComponent<PMR_BaseSystem>();
            Check(placed.GetComponents<MonoBehaviour>().Length == 1, "Inactive placed System must have no lifecycle companion.");
            sceneOwner.Enter();
            Check(sceneOwner.TryGetSystem<PMR_BaseSystem>(out var found) && found == placed &&
                placed.IsInitialized && sceneOwner.Systems.Count == 1 && ownerObject.transform.childCount == 1,
                "Inactive placed System must be discovered and initialized without duplication.");
            sceneOwner.Exit();
            Check(!placed.IsInitialized, "Scene exit must dispose the placed System.");
            ctx.DestroyObject(placedObject);
            placedObject = null;
            sceneOwner.Enter();
            Check(sceneOwner.Systems.Count == 0, "Removed placed System must not be recreated on re-entry.");
            var explicitScene = sceneOwner.CreateSystem<PMR_BaseSystem>();
            Check(explicitScene != null && explicitScene.IsInitialized &&
                sceneOwner.TryGetSystem<PMR_BaseSystem>(out found) && found == explicitScene,
                "Explicit Scene creation must remain supported.");
            ctx.RegisterObjectCreation(explicitScene.gameObject);
            Check(explicitScene.GetComponents<MonoBehaviour>().Length == 1, "Scene creation must attach only the requested System.");
            Check(!sceneOwner.TryCreateSystem<PMR_BaseSystem>(out var duplicateScene),
                "Explicit Scene creation must still reject duplicates.");
            sceneOwner.Exit();
            Check(!explicitScene.IsInitialized, "Explicit Scene System must be disposed on exit.");
            ctx.Log("PASS: declaration only; explicit Global creation; missing Scene System; repeated entry; inactive placed discovery; removal without respawn; explicit Scene creation; duplicate rejection; disposal.");
        }
        finally
        {
            if (sceneOwner != null) sceneOwner.Exit();
            if (placedObject != null) ctx.DestroyObject(placedObject);
            if (ownerObject != null) ctx.DestroyObject(ownerObject);
            if (global != null)
            {
                global.UnRegisterSystem();
                ctx.DestroyObject(global.gameObject);
            }
            declarations.Remove(typeof(PMR_BaseSystem));
            declarations.Remove(typeof(RegistrationGlobalProbe));
            for (int i = order.Count - 1; i >= 0; i--)
            {
                var type = (Type)order[i].GetType().GetProperty("SystemType").GetValue(order[i]);
                if (type == typeof(PMR_BaseSystem) || type == typeof(RegistrationGlobalProbe)) order.RemoveAt(i);
            }
        }
    }
}
public sealed class RegistrationGlobalProbe : PMR_BaseSystem { }

