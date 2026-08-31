using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using PMR_Base;
using PMR_System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PMR
{
    public class PMR_Framework : PMR_MonoSingleton<PMR_Framework>
    {
        private PMR_ModelMgr modelMgr;
        private PMR_SystemMgr systemMgr;
        private PMR_ServiceContainer services;
        private PMR_SceneRuntime activeSceneRuntime;
        private bool initialized;

        public PMR_ModelMgr ModelMgr => modelMgr;
        public PMR_SystemMgr SystemMgr => systemMgr;
        public PMR_ServiceContainer Services => services;
        public PMR_SceneRuntime ActiveSceneRuntime => activeSceneRuntime;
        public bool IsInitialized => initialized;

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
            modelMgr = PMR_ModelMgr.Instance;
            if (modelMgr != null)
                services.RegisterInstance(modelMgr);

            systemMgr = new PMR_SystemMgr();
            services.RegisterInstance(systemMgr);
            systemMgr.Initialize(true);

            initialized = true;
            PMR_ColorDebug.Success("PMR_Framework initialized.");

            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Global, string.Empty, services))
            {
                services.RegisterAttributedServices(PMR_RegistrationScope.Global);
                CreateGlobalSystems();
                InitializeGlobalSystems();
            }

            if (systemMgr != null)
                StartCoroutine(systemMgr.AsyncInitSystems(this));
        }

        public void RegisterSceneRuntime(PMR_SceneRuntime sceneRuntime)
        {
            if (sceneRuntime == null) return;

            if (activeSceneRuntime != null && activeSceneRuntime != sceneRuntime)
                activeSceneRuntime.ExitFromGlobalRuntime(true);

            activeSceneRuntime = sceneRuntime;
            sceneRuntime.EnterFromGlobalRuntime(this);
        }

        public void UnregisterSceneRuntime(PMR_SceneRuntime sceneRuntime)
        {
            if (activeSceneRuntime == sceneRuntime)
                activeSceneRuntime = null;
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

            if (activeSceneRuntime != null)
            {
                activeSceneRuntime.ExitFromGlobalRuntime(false);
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

        public static T GetModel<T>() where T : class
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.modelMgr == null)
                return null;
            return framework.modelMgr.GetModel<T>();
        }

        public static bool TryGetModel<T>(out T model) where T : class
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.modelMgr == null)
            {
                model = null;
                return false;
            }

            return framework.modelMgr.TryGetModel(out model);
        }

        public static T GetOrCreateModel<T>() where T : class
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.modelMgr == null)
                return null;
            return framework.modelMgr.GetOrCreateModel<T>();
        }

        private void CreateGlobalSystems()
        {
            if (systemMgr == null)
                return;

            Type[] types = GetConcreteSystemTypes();
            for (int i = 0; i < types.Length; i++)
            {
                Type systemType = types[i];
                if (systemType == null || !typeof(Component).IsAssignableFrom(systemType))
                    continue;

                if (HasAnySystem(systemType))
                    continue;

                if (PMR_FrameworkTagUtility.TryGetSystemScope(systemType, out PMR_RegistrationScope taggedScope) &&
                    taggedScope == PMR_RegistrationScope.Scene)
                {
                    continue;
                }

                GameObject go = new GameObject(systemType.Name);
                go.transform.SetParent(transform, false);
                go.AddComponent(systemType);
            }
        }

        private bool HasAnySystem(Type systemType)
        {
            if (systemMgr == null || systemType == null)
                return false;

            IReadOnlyList<ISystem> systems = systemMgr.Systems;
            for (int i = 0; i < systems.Count; i++)
            {
                ISystem system = systems[i];
                if (system != null && systemType.IsInstanceOfType(system))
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

                services.RegisterAttributedInstance(system, PMR_RegistrationScope.Global);
                services.Inject(system);
                system.InitSystem(true);
            }
        }

        private static Type[] GetConcreteSystemTypes()
        {
            var result = new List<Type>();
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    types = exception.Types;
                }

                if (types == null) continue;
                for (int j = 0; j < types.Length; j++)
                {
                    Type type = types[j];
                    if (type == null || type.IsAbstract || type.IsInterface || type.IsGenericTypeDefinition)
                        continue;
                    if (!typeof(PMR_BaseSystem).IsAssignableFrom(type))
                        continue;
                    result.Add(type);
                }
            }

            return result.ToArray();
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
            Shutdown();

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
