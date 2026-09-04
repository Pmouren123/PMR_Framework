using System;
using System.Collections;
using System.Collections.Generic;
using PMR_Base;
using PMR_Model;
using PMR_System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PMR
{
    [AddComponentMenu("")]
    public class PMR_Framework : PMR_MonoSingleton<PMR_Framework>
    {
        private PMR_ModelMgr modelMgr;
        private PMR_SystemMgr systemMgr;
        private PMR_ServiceContainer services;
        private readonly Dictionary<int, PMR_SceneRuntime> sceneRuntimes =
            new Dictionary<int, PMR_SceneRuntime>();
        private PMR_SceneRuntime activeSceneRuntime;
        private bool initialized;

        internal PMR_ModelMgr ModelMgr => modelMgr;
        public PMR_SystemMgr SystemMgr => systemMgr;
        public PMR_ServiceContainer Services => services;
        public PMR_SceneRuntime ActiveSceneRuntime => activeSceneRuntime;
        public IReadOnlyCollection<PMR_SceneRuntime> SceneRuntimes => sceneRuntimes.Values;
        public bool IsInitialized => initialized;

        /// <summary>Returns the placed MainFrameWork without creating an implicit GameObject.</summary>
        public new static PMR_Framework Instance
        {
            get
            {
                return PMR_MonoSingleton<PMR_Framework>.TryGetExistingInstance(
                    out PMR_Framework framework)
                    ? framework
                    : null;
            }
        }

        public static event System.Action<Scene, LoadSceneMode> OnBeforeSceneLoad;
        public static event System.Action<Scene, LoadSceneMode> OnAfterSceneLoad;
        public static event System.Action<Scene> OnBeforeSceneUnload;
        public static event System.Action<Scene> OnAfterSceneUnload;

        protected override void Awake()
        {
            base.Awake();
            if (Instance != this) return;

            DontDestroyOnLoad(gameObject);

            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;

            Initialize();
        }

        private void Initialize()
        {
            if (initialized) return;

            services = new PMR_ServiceContainer();
            services.RegisterInstance(this);
            modelMgr = new PMR_ModelMgr();
            services.RegisterInstance(modelMgr);

            systemMgr = new PMR_SystemMgr();
            services.RegisterInstance(systemMgr);
            systemMgr.Initialize(true);

            initialized = true;
            PMR_ColorDebug.Success("PMR_Framework initialized.");

            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Global, string.Empty, services))
            {
                PMR_RuntimeRegistry.ApplyServices(services, PMR_RegistrationScope.Global);
                CreateGlobalSystems();
                InitializeGlobalSystems();
            }

            if (systemMgr != null)
                StartCoroutine(systemMgr.AsyncInitSystems(this));
        }

        internal void RegisterSceneRuntime(PMR_SceneRuntime sceneRuntime)
        {
            if (sceneRuntime == null || !sceneRuntime.Scene.IsValid()) return;

            int sceneHandle = sceneRuntime.Scene.handle;
            if (sceneRuntimes.TryGetValue(sceneHandle, out PMR_SceneRuntime existing) &&
                existing != null && existing != sceneRuntime)
                existing.ExitFromGlobalRuntime(true);

            sceneRuntimes[sceneHandle] = sceneRuntime;
            activeSceneRuntime = sceneRuntime;
            sceneRuntime.EnterFromGlobalRuntime(this);
        }

        internal void UnregisterSceneRuntime(PMR_SceneRuntime sceneRuntime)
        {
            if (sceneRuntime == null) return;

            int sceneHandle = sceneRuntime.Scene.handle;
            if (sceneRuntimes.TryGetValue(sceneHandle, out PMR_SceneRuntime registered) &&
                registered == sceneRuntime)
                sceneRuntimes.Remove(sceneHandle);

            if (activeSceneRuntime == sceneRuntime)
                activeSceneRuntime = FindAnySceneRuntime();
        }

        private void Update()
        {
            if (initialized && systemMgr != null)
                systemMgr.UpdateSystems();
        }

        private void LateUpdate()
        {
            if (initialized && systemMgr != null)
                systemMgr.LateUpdateSystems();
        }

        private void FixedUpdate()
        {
            if (initialized && systemMgr != null)
                systemMgr.FixedUpdateSystems();
        }

        public void Shutdown()
        {
            if (!initialized) return;

            if (sceneRuntimes.Count > 0)
            {
                var runtimes = new List<PMR_SceneRuntime>(sceneRuntimes.Values);
                for (int i = 0; i < runtimes.Count; i++)
                    runtimes[i]?.ExitFromGlobalRuntime(false);
                sceneRuntimes.Clear();
                activeSceneRuntime = null;
            }

            systemMgr?.Dispose();
            modelMgr?.Clear();
            services?.Clear();
            initialized = false;
        }

        public static T GetSystem<T>() where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
                return null;
            return framework.systemMgr.GetSystem<T>();
        }

        public static T GetSystem<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
                return null;
            return framework.systemMgr.GetSystem<T>(scope, sceneName);
        }

        public static bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
            {
                system = null;
                return false;
            }

            return framework.systemMgr.TryGetSystem(out system);
        }

        public static bool TryGetSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system)
            where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
            {
                system = null;
                return false;
            }

            return framework.systemMgr.TryGetSystem(scope, sceneName, out system);
        }

        public static bool HasSystem<T>() where T : class, ISystem
        {
            return HasSystem<T>(PMR_RegistrationScope.Global, string.Empty);
        }

        public static bool HasSystem<T>(PMR_RegistrationScope scope, string sceneName = null)
            where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            return framework != null && framework.systemMgr != null &&
                   framework.systemMgr.HasSystem<T>(scope, sceneName);
        }

        public static T GetModel<T>() where T : class
        {
            return GetModel<T>(PMR_RegistrationScope.Global);
        }

        public static T GetModel<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class
        {
            PMR_Framework framework = Instance;
            if (!CanAccessModelOwner(framework, scope, sceneName, true))
                return null;
            return framework.modelMgr.GetModel<T>(scope, sceneName);
        }

        public static bool TryGetModel<T>(out T model) where T : class
        {
            return TryGetModel(PMR_RegistrationScope.Global, string.Empty, out model);
        }

        public static bool TryGetModel<T>(PMR_RegistrationScope scope, string sceneName, out T model)
            where T : class
        {
            PMR_Framework framework = Instance;
            if (!CanAccessModelOwner(framework, scope, sceneName, false))
            {
                model = null;
                return false;
            }

            return framework.modelMgr.TryGetModel(scope, sceneName, out model);
        }

        public static bool HasModel<T>() where T : class
        {
            return HasModel<T>(PMR_RegistrationScope.Global, string.Empty);
        }

        public static bool HasModel<T>(PMR_RegistrationScope scope, string sceneName = null)
            where T : class
        {
            PMR_Framework framework = Instance;
            return framework != null && framework.modelMgr != null &&
                   framework.modelMgr.HasModel<T>(scope, sceneName);
        }

        public static T CreateModel<T>() where T : PMR_BaseModel, new()
        {
            return CreateModel<T>(PMR_RegistrationScope.Global);
        }

        public static T CreateModel<T>(PMR_RegistrationScope scope, string sceneName = null)
            where T : PMR_BaseModel, new()
        {
            PMR_Framework framework = Instance;
            if (!CanAccessModelOwner(framework, scope, sceneName, true))
                return null;
            return framework.modelMgr.CreateModel<T>(scope, sceneName);
        }

        public static bool TryCreateModel<T>(out T model) where T : PMR_BaseModel, new()
        {
            return TryCreateModel(PMR_RegistrationScope.Global, string.Empty, out model);
        }

        public static bool TryCreateModel<T>(PMR_RegistrationScope scope, string sceneName, out T model)
            where T : PMR_BaseModel, new()
        {
            PMR_Framework framework = Instance;
            if (!CanAccessModelOwner(framework, scope, sceneName, false))
            {
                model = null;
                return false;
            }

            return framework.modelMgr.TryCreateModel(scope, sceneName, out model);
        }

        public static bool DestroyModel<T>() where T : class
        {
            return DestroyModel<T>(PMR_RegistrationScope.Global);
        }

        public static bool DestroyModel<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class
        {
            PMR_Framework framework = Instance;
            return CanAccessModelOwner(framework, scope, sceneName, false) &&
                   framework.modelMgr.DestroyModel<T>(scope, sceneName);
        }

        private void CreateGlobalSystems()
        {
            if (systemMgr == null)
                return;

            IReadOnlyList<PMR_RuntimeRegistry.SystemRegistration> registrations = PMR_RuntimeRegistry.Systems;
            for (int i = 0; i < registrations.Count; i++)
            {
                PMR_RuntimeRegistry.SystemRegistration registration = registrations[i];
                if (registration == null || registration.Scope != PMR_RegistrationScope.Global)
                    continue;
                if (HasAnySystem(registration))
                    continue;

                GameObject go = new GameObject(registration.SystemType.Name);
                go.transform.SetParent(transform, false);
                registration.Factory(go);
            }
        }

        private bool HasAnySystem(PMR_RuntimeRegistry.SystemRegistration registration)
        {
            if (systemMgr == null || registration == null)
                return false;

            IReadOnlyList<ISystem> systems = systemMgr.Systems;
            for (int i = 0; i < systems.Count; i++)
            {
                ISystem system = systems[i];
                if (system != null && registration.Matches(system))
                    return true;
            }

            return false;
        }

        private void InitializeGlobalSystems()
        {
            if (systemMgr == null)
                return;

            IReadOnlyList<ISystem> systems = systemMgr.Systems;
            for (int i = 0; i < systems.Count; i++)
            {
                ISystem system = systems[i];
                if (system == null)
                    continue;

                PMR_SystemRegistrationInfo registration = systemMgr.GetRegistration(system);
                if (registration.Scope != PMR_RegistrationScope.Global)
                    continue;

                PMR_RuntimeRegistry.ApplySystemBinding(services, system);
                services.Inject(system);
                system.InitSystem(true);
            }
        }

        private static bool CanAccessModelOwner(
            PMR_Framework framework,
            PMR_RegistrationScope scope,
            string sceneName,
            bool logWarning)
        {
            if (framework == null || framework.modelMgr == null)
                return false;
            if (scope != PMR_RegistrationScope.Scene)
                return true;

            bool isEnteredOwner = false;
            if (!string.IsNullOrEmpty(sceneName))
            {
                foreach (PMR_SceneRuntime runtime in framework.sceneRuntimes.Values)
                {
                    if (runtime != null && runtime.IsEntered && runtime.Scene.name == sceneName)
                    {
                        isEnteredOwner = true;
                        break;
                    }
                }
            }

            if (!isEnteredOwner && logWarning)
            {
                Debug.LogWarning(
                    $"[PMR_Framework] Scene Model owner '{sceneName ?? string.Empty}' is not an entered Scene Runtime.");
            }

            return isEnteredOwner;
        }

        private PMR_SceneRuntime FindAnySceneRuntime()
        {
            foreach (PMR_SceneRuntime runtime in sceneRuntimes.Values)
                if (runtime != null && runtime.IsEntered) return runtime;
            return null;
        }

        public static bool TryResolve<T>(out T service)
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.services == null)
            {
                service = default;
                return false;
            }

            return framework.services.TryResolve(out service);
        }

        public static T Resolve<T>() where T : class
        {
            return TryResolve(out T service) ? service : null;
        }

        protected override void OnDestroy()
        {
            bool isOwner = Instance == this;
            Shutdown();

            if (isOwner)
            {
                PMR_RuntimeRegistry.Reset();
                PMR_NetSerializer.Reset();
                PMR_MonoSingletonRuntime.ResetAll();
            }

            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;

            base.OnDestroy();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            OnAfterSceneLoad?.Invoke(scene, mode);
        }

        private void OnSceneUnloaded(Scene scene)
        {
            OnAfterSceneUnload?.Invoke(scene);
        }

        public static void LoadSceneAsync(string sceneName, System.Action<float> onProgress = null,
            System.Action onComplete = null, LoadSceneMode mode = LoadSceneMode.Single)
        {
            OnBeforeSceneLoad?.Invoke(default, mode);
            Instance.StartCoroutine(LoadSceneRoutine(sceneName, mode, onProgress, onComplete));
        }

        private static IEnumerator LoadSceneRoutine(string sceneName, LoadSceneMode mode,
            System.Action<float> onProgress, System.Action onComplete)
        {
            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, mode);
            if (op == null) yield break;

            op.allowSceneActivation = true;
            while (!op.isDone)
            {
                onProgress?.Invoke(op.progress);
                yield return null;
            }

            onProgress?.Invoke(1f);
            onComplete?.Invoke();
        }

        public static void LoadScene(string sceneName, LoadSceneMode mode = LoadSceneMode.Single)
        {
            OnBeforeSceneLoad?.Invoke(default, mode);
            SceneManager.LoadScene(sceneName, mode);
        }

        public static void UnloadScene(string sceneName)
        {
            Scene scene = SceneManager.GetSceneByName(sceneName);
            if (scene.isLoaded)
            {
                OnBeforeSceneUnload?.Invoke(scene);
                SceneManager.UnloadSceneAsync(sceneName);
            }
        }

        public static void AddScene(string sceneName, System.Action<float> onProgress = null,
            System.Action onComplete = null)
        {
            LoadSceneAsync(sceneName, onProgress, onComplete, LoadSceneMode.Additive);
        }

        public static void RemoveScene(string sceneName)
        {
            UnloadScene(sceneName);
        }
    }
}
