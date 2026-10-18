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
        private static readonly Dictionary<ulong, PMR_SceneRuntime> runtimesByScene =
            new Dictionary<ulong, PMR_SceneRuntime>();

        [SerializeField] private bool initializeSystemsOnEnter = true;
        [SerializeField] private string frameworkKey;

        private readonly List<PMR_BaseSystem> ownedSystems = new List<PMR_BaseSystem>();
        private PMR_Framework framework;
        private PMR_SystemMgr systemManager;
        private PMR_ServiceContainer services;
        private bool entered;
        private bool creatingRegisteredSystems;
        private SceneGameObjectRouter gameObjectRouter;

        public event Action<PMR_SceneRuntime> Entered;
        public event Action<PMR_SceneRuntime> Exited;

        public Scene Scene => gameObject.scene;
        public string FrameworkKey => string.IsNullOrWhiteSpace(frameworkKey)
            ? gameObject.scene.name
            : frameworkKey.Trim();
        public bool IsEntered => entered;
        public PMR_ServiceContainer Services => services;
        public IReadOnlyList<PMR_BaseSystem> Systems => ownedSystems;

        public static PMR_SceneRuntime Current
        {
            get
            {
                IReadOnlyList<PMR_SceneRuntime> runtimes = GetSceneRuntimes();
                return runtimes.Count > 0 ? runtimes[0] : null;
            }
        }

        public static IReadOnlyList<PMR_SceneRuntime> GetSceneRuntimes()
        {
            var runtimes = new List<PMR_SceneRuntime>();
            for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                PMR_SceneRuntime runtime = FindSceneFramework(SceneManager.GetSceneAt(sceneIndex));
                if (runtime != null)
                    runtimes.Add(runtime);
            }
            return runtimes.AsReadOnly();
        }

        internal static PMR_SceneRuntime FindSceneFramework(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || scene.name == "DontDestroyOnLoad")
                return null;

            PMR_SceneRuntime registered = GetRuntime(scene);
            if (registered != null && registered.Scene == scene)
                return registered;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                PMR_SceneRuntime runtime = root.GetComponentInChildren<PMR_SceneRuntime>(true);
                if (runtime != null)
                    return runtime;
            }
            return null;
        }

        public ISceneGameObjectRouter GameObjectRouter
        {
            get
            {
                if (FindSceneFramework(Scene) != this)
                    return null;
                if (gameObjectRouter != null && gameObjectRouter.gameObject.scene != Scene)
                    gameObjectRouter = null;
                if (gameObjectRouter == null)
                    DiscoverGameObjectRouter();
                return gameObjectRouter != null ? gameObjectRouter : null;
            }
        }

        public bool HasRouter => GameObjectRouter != null;
        public bool HasGameObject(string route) => Router(route) != null;

        public GameObject Router(string route) => GameObjectRouter?.Get(route);
        public GameObject GetGameObject(string route) => Router(route);

        public bool TryGetGameObject(string route, out GameObject target)
        {
            target = Router(route);
            return target != null;
        }

        public bool RegisterGameObject(string route, GameObject target) => GameObjectRouter?.Register(route, target) ?? false;
        public bool UnregisterGameObject(string route) => GameObjectRouter?.Unregister(route) ?? false;
        public bool UpdateGameObject(string route, GameObject target) => GameObjectRouter?.UpdateRoute(route, target) ?? false;
        public void ClearGameObjects() => GameObjectRouter?.Clear();

        internal bool RegisterGameObjectRouter(SceneGameObjectRouter router)
        {
            if (router == null || router.gameObject.scene != Scene || FindSceneFramework(Scene) != this ||
                (gameObjectRouter != null && gameObjectRouter.gameObject.scene == Scene && gameObjectRouter != router))
                return false;
            gameObjectRouter = router;
            return true;
        }

        internal void UnregisterGameObjectRouter(SceneGameObjectRouter router)
        {
            if (gameObjectRouter == router)
                gameObjectRouter = null;
        }

        private void DiscoverGameObjectRouter()
        {
            if (FindSceneFramework(Scene) != this)
                return;
            foreach (GameObject root in Scene.GetRootGameObjects())
            {
                foreach (SceneGameObjectRouter router in root.GetComponentsInChildren<SceneGameObjectRouter>(true))
                {
                    if (router.TryRegisterToScene())
                        return;
                }
            }
        }

        protected virtual void Awake() => DiscoverGameObjectRouter();

        public T CreateSystem<T>() where T : PMR_BaseSystem
        {
            if (TryCreateSystem(out T system))
                return system;

            Debug.LogWarning($"[PMR_SceneRuntime] Cannot create System '{typeof(T).Name}' in '{FrameworkKey}': owner is not ready or the System already exists.", this);
            return null;
        }

        public bool TryCreateSystem<T>(out T system) where T : PMR_BaseSystem
        {
            system = null;
            if (!entered || systemManager == null ||
                systemManager.HasSystem<T>(PMR_RegistrationScope.Scene, FrameworkKey))
                return false;

            var host = new GameObject(typeof(T).Name);
            host.transform.SetParent(transform, false);
            system = PMR_RuntimeRegistry.CreateSystemComponent<T>(host);
            if (system != null && RegisterExplicitSystem(system))
                return true;

            Destroy(host);
            system = null;
            return false;
        }

        public T GetSystem<T>() where T : class, ISystem
        {
            return GetSystem<T>(false);
        }

        public T GetSystem<T>(bool initializeIfNeeded) where T : class, ISystem
        {
            return systemManager != null
                ? systemManager.GetSystem<T>(PMR_RegistrationScope.Scene, FrameworkKey, initializeIfNeeded)
                : null;
        }

        public bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            return TryGetSystem(out system, false);
        }

        public bool TryGetSystem<T>(out T system, bool initializeIfNeeded) where T : class, ISystem
        {
            if (systemManager == null)
            {
                system = null;
                return false;
            }

            return systemManager.TryGetSystem(PMR_RegistrationScope.Scene, FrameworkKey, out system, initializeIfNeeded);
        }

        public bool HasSystem<T>() where T : class, ISystem
        {
            return systemManager != null &&
                   systemManager.HasSystem<T>(PMR_RegistrationScope.Scene, FrameworkKey);
        }

        public T GetModel<T>() where T : class
        {
            return GetModel<T>(false);
        }

        public T GetModel<T>(bool initializeIfNeeded) where T : class
        {
            return CanAccessModels()
                ? framework.ModelMgr.GetModel<T>(PMR_RegistrationScope.Scene, FrameworkKey, initializeIfNeeded)
                : null;
        }

        public bool TryGetModel<T>(out T model) where T : class
        {
            return TryGetModel(out model, false);
        }

        public bool TryGetModel<T>(out T model, bool initializeIfNeeded) where T : class
        {
            if (!CanAccessModels())
            {
                model = null;
                return false;
            }

            return framework.ModelMgr.TryGetModel(
                PMR_RegistrationScope.Scene, FrameworkKey, out model, initializeIfNeeded);
        }

        public bool HasModel<T>() where T : class
        {
            return CanAccessModels() && framework.ModelMgr.HasModel<T>(
                PMR_RegistrationScope.Scene, FrameworkKey);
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
                PMR_RegistrationScope.Scene, FrameworkKey);
        }

        public bool TryCreateModel<T>(out T model) where T : PMR_BaseModel, new()
        {
            if (!CanAccessModels())
            {
                model = null;
                return false;
            }

            return framework.ModelMgr.TryCreateModel(
                PMR_RegistrationScope.Scene, FrameworkKey, out model);
        }

        public bool DestroyModel<T>() where T : class
        {
            return CanAccessModels() && framework.ModelMgr.DestroyModel<T>(
                PMR_RegistrationScope.Scene, FrameworkKey);
        }

        internal bool RegisterExplicitSystem(PMR_BaseSystem system)
        {
            if (!entered || framework == null || systemManager == null || system == null)
                return false;

            bool wasRegistered = systemManager.IsRegistered(system);
            PMR_SystemRegistrationInfo registration =
                new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Scene, FrameworkKey);

            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Scene, FrameworkKey, services))
            {
                systemManager.RegisterSystem(system, registration.Scope, registration.SceneName);
                PMR_RuntimeRegistry.ApplySystemBinding(services, system);
                services?.Inject(system);
            }

            if (!ownedSystems.Contains(system))
                ownedSystems.Add(system);
            if (!wasRegistered)
                system.NotifyRegistered(registration);
            if (initializeSystemsOnEnter && !creatingRegisteredSystems && !system.IsInitialized)
                system.InitSystem(false);
            return true;
        }

        public static PMR_SceneRuntime GetRuntime(Scene scene)
        {
            return scene.IsValid() && runtimesByScene.TryGetValue(GetSceneHandleId(scene), out PMR_SceneRuntime runtime)
                ? runtime
                : null;
        }

        /// <summary>Stable scene identity. Unity 6.5+ deprecates SceneHandle-to-int; use GetRawData().</summary>
        internal static ulong GetSceneHandleId(Scene scene)
        {
#if UNITY_6000_5_OR_NEWER
            return scene.handle.GetRawData();
#else
            return unchecked((ulong)(uint)scene.handle);
#endif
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
            runtimesByScene[GetSceneHandleId(gameObject.scene)] = this;

            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Scene, FrameworkKey, services))
            {
                PMR_RuntimeRegistry.ApplyServices(services, PMR_RegistrationScope.Scene);
            }

            entered = true;
            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Scene, FrameworkKey, services))
            {
                owner.FlushPendingSceneModelRegistrations(this);
                owner.ModelMgr.CreateRegisteredModels(PMR_RegistrationScope.Scene, FrameworkKey);
                creatingRegisteredSystems = true;
                try
                {
                    owner.FlushPendingSceneSystemRegistrations(this);
                    CreateRegisteredSystems();
                }
                finally
                {
                    creatingRegisteredSystems = false;
                }

                if (initializeSystemsOnEnter)
                    foreach (ISystem system in systemManager.GetSystems(PMR_RegistrationScope.Scene, FrameworkKey))
                        system.InitSystem(false);
            }
            Entered?.Invoke(this);
            PMR_FrameworkEventCenter.SceneRuntimeRegistered.Invoke(this);
            PMR_ColorDebug.Success(
                "ScenesFramework 创建成功 场景=" + gameObject.scene.name +
                " Key=" + FrameworkKey +
                " System=" + ownedSystems.Count,
                this);
        }

        private void CreateRegisteredSystems()
        {
            var registrations = new List<PMR_RuntimeRegistry.SystemRegistration>(PMR_RuntimeRegistry.Systems);
            foreach (PMR_RuntimeRegistry.SystemRegistration registration in registrations)
            {
                if (registration.Scope != PMR_RegistrationScope.Scene ||
                    (!string.IsNullOrEmpty(registration.SceneKey) && registration.SceneKey != FrameworkKey) ||
                    systemManager.HasSystem(registration.SystemType, PMR_RegistrationScope.Scene, FrameworkKey))
                    continue;

                var host = new GameObject(registration.SystemType.Name);
                host.transform.SetParent(transform, false);
                PMR_BaseSystem system = registration.Factory(host);
                if (system != null)
                    RegisterExplicitSystem(system);
                else
                    Destroy(host);
            }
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
            systemManager?.UnRegisterSceneSystems(FrameworkKey, true);
            framework?.ModelMgr?.ClearSceneModels(FrameworkKey);

            ownedSystems.Clear();
            services?.Clear();
            services = null;
            systemManager = null;
            entered = false;

            ulong sceneHandle = GetSceneHandleId(gameObject.scene);
            if (runtimesByScene.TryGetValue(sceneHandle, out PMR_SceneRuntime runtime) && runtime == this)
                runtimesByScene.Remove(sceneHandle);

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

    }
}
