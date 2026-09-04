using System;
using System.Collections;
using System.Collections.Generic;
using PMR_Model;
using PMR_System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PMR
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-9000)]
    public abstract class PMR_SceneRuntime : MonoBehaviour
    {
        private static readonly Dictionary<int, PMR_SceneRuntime> runtimesByScene =
            new Dictionary<int, PMR_SceneRuntime>();

        [SerializeField] private bool initializeSystemsOnEnter = true;
        [SerializeField] private bool includeInactive = true;

        private readonly List<PMR_BaseSystem> ownedSystems = new List<PMR_BaseSystem>();
        private PMR_Framework framework;
        private PMR_SystemMgr systemManager;
        private PMR_ServiceContainer services;
        private bool entered;

        public static PMR_SceneRuntime Current { get; private set; }

        public event Action<PMR_SceneRuntime> Entered;
        public event Action<PMR_SceneRuntime> Exited;

        public Scene Scene => gameObject.scene;
        public bool IsEntered => entered;
        public PMR_ServiceContainer Services => services;
        public IReadOnlyList<PMR_BaseSystem> Systems => ownedSystems;

        public T GetSystem<T>() where T : class, ISystem
        {
            return systemManager != null
                ? systemManager.GetSystem<T>(PMR_RegistrationScope.Scene, gameObject.scene.name)
                : null;
        }

        public bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            if (systemManager == null)
            {
                system = null;
                return false;
            }

            return systemManager.TryGetSystem(PMR_RegistrationScope.Scene, gameObject.scene.name, out system);
        }

        public bool HasSystem<T>() where T : class, ISystem
        {
            return systemManager != null &&
                   systemManager.HasSystem<T>(PMR_RegistrationScope.Scene, gameObject.scene.name);
        }

        public T GetModel<T>() where T : class
        {
            return CanAccessModels()
                ? framework.ModelMgr.GetModel<T>(PMR_RegistrationScope.Scene, gameObject.scene.name)
                : null;
        }

        public bool TryGetModel<T>(out T model) where T : class
        {
            if (!CanAccessModels())
            {
                model = null;
                return false;
            }

            return framework.ModelMgr.TryGetModel(
                PMR_RegistrationScope.Scene, gameObject.scene.name, out model);
        }

        public bool HasModel<T>() where T : class
        {
            return CanAccessModels() && framework.ModelMgr.HasModel<T>(
                PMR_RegistrationScope.Scene, gameObject.scene.name);
        }

        public T CreateModel<T>() where T : PMR_BaseModel, new()
        {
            if (!CanAccessModels())
            {
                Debug.LogWarning(
                    $"[PMR_SceneRuntime] Scene '{gameObject.scene.name}' is not ready to create Models.", this);
                return null;
            }

            return framework.ModelMgr.CreateModel<T>(
                PMR_RegistrationScope.Scene, gameObject.scene.name);
        }

        public bool TryCreateModel<T>(out T model) where T : PMR_BaseModel, new()
        {
            if (!CanAccessModels())
            {
                model = null;
                return false;
            }

            return framework.ModelMgr.TryCreateModel(
                PMR_RegistrationScope.Scene, gameObject.scene.name, out model);
        }

        public bool DestroyModel<T>() where T : class
        {
            return CanAccessModels() && framework.ModelMgr.DestroyModel<T>(
                PMR_RegistrationScope.Scene, gameObject.scene.name);
        }

        public static PMR_SceneRuntime GetRuntime(Scene scene)
        {
            return scene.IsValid() && runtimesByScene.TryGetValue(scene.handle, out PMR_SceneRuntime runtime)
                ? runtime
                : null;
        }

        public static bool IsSceneManaged(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || scene.name == "DontDestroyOnLoad") return false;
            if (GetRuntime(scene) != null) return true;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].GetComponentInChildren<PMR_SceneRuntime>(true) != null)
                    return true;
            }

            return false;
        }

        private IEnumerator Start()
        {
#if UNITY_2023_1_OR_NEWER
            framework = FindAnyObjectByType<PMR_Framework>();
#else
            framework = FindObjectOfType<PMR_Framework>();
#endif
            if (framework == null)
            {
                Debug.LogWarning($"[PMR_SceneRuntime] Scene '{gameObject.scene.name}' has no active PMR framework.", this);
                yield break;
            }

            while (framework != null && !framework.IsInitialized)
                yield return null;

            framework?.RegisterSceneRuntime(this);
        }

        internal void EnterFromGlobalRuntime(PMR_Framework owner)
        {
            if (entered || owner == null || !gameObject.scene.IsValid() || !gameObject.scene.isLoaded) return;

            framework = owner;
            systemManager = owner.SystemMgr;
            if (systemManager == null)
            {
                Debug.LogWarning($"[PMR_SceneRuntime] System manager is disabled; scene '{gameObject.scene.name}' was not registered.", this);
                return;
            }

            services = new PMR_ServiceContainer(owner.Services);
            services.RegisterInstance(this);
            services.RegisterInstance(systemManager);
            services.RegisterInstance(gameObject.scene);
            runtimesByScene[gameObject.scene.handle] = this;
            Current = this;

            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Scene, gameObject.scene.name, services))
            {
                PMR_RuntimeRegistry.ApplyServices(services, PMR_RegistrationScope.Scene);

                ownedSystems.Clear();
                CollectSceneSystems(gameObject.scene, ownedSystems);
                for (int i = 0; i < ownedSystems.Count; i++)
                {
                    PMR_BaseSystem system = ownedSystems[i];
                    if (system == null) continue;
                    if (PMR_RuntimeRegistry.TryGetSystemDefaults(
                            system, out PMR_RegistrationScope registeredScope, out _) &&
                        registeredScope == PMR_RegistrationScope.Global)
                    {
                        continue;
                    }

                    systemManager.RegisterSystem(system, PMR_RegistrationScope.Scene, gameObject.scene.name);
                    PMR_RuntimeRegistry.ApplySystemBinding(services, system);
                    services.Inject(system);
                    if (initializeSystemsOnEnter && !system.IsInitialized)
                        system.InitSystem(false);
                }
            }

            entered = true;
            Entered?.Invoke(this);
            PMR_FrameworkEventCenter.SceneRuntimeRegistered.Invoke(this);
        }

        public void Exit()
        {
            ExitFromGlobalRuntime(false);
        }

        public void Enter()
        {
            if (framework == null)
            {
#if UNITY_2023_1_OR_NEWER
                framework = FindAnyObjectByType<PMR_Framework>();
#else
                framework = FindObjectOfType<PMR_Framework>();
#endif
            }

            if (framework != null && framework.IsInitialized)
                framework.RegisterSceneRuntime(this);
        }

        internal void ExitFromGlobalRuntime(bool destroyGameObject)
        {
            if (!entered && ownedSystems.Count == 0) return;

            PMR_FrameworkEventCenter.SceneRuntimeDestroying.Invoke(this);
            systemManager?.UnRegisterSceneSystems(gameObject.scene.name, true);
            framework?.ModelMgr?.ClearSceneModels(gameObject.scene.name);

            ownedSystems.Clear();
            services?.Clear();
            services = null;
            systemManager = null;
            entered = false;

            if (runtimesByScene.TryGetValue(gameObject.scene.handle, out PMR_SceneRuntime runtime) && runtime == this)
                runtimesByScene.Remove(gameObject.scene.handle);
            if (Current == this)
                Current = FindAnyEnteredRuntime();

            Exited?.Invoke(this);
            framework?.UnregisterSceneRuntime(this);

            if (destroyGameObject && this != null)
                Destroy(gameObject);
        }

        protected virtual void OnDestroy()
        {
            ExitFromGlobalRuntime(false);
        }

        private bool CanAccessModels()
        {
            return framework != null && framework.ModelMgr != null && services != null;
        }

        private static PMR_SceneRuntime FindAnyEnteredRuntime()
        {
            foreach (PMR_SceneRuntime runtime in runtimesByScene.Values)
                if (runtime != null && runtime.IsEntered) return runtime;
            return null;
        }

        private void CollectSceneSystems(Scene scene, ICollection<PMR_BaseSystem> result)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                PMR_BaseSystem[] systems = root.GetComponentsInChildren<PMR_BaseSystem>(includeInactive);
                foreach (PMR_BaseSystem system in systems)
                    if (system != null && system.gameObject.scene == scene) result.Add(system);
            }
        }
    }
}
