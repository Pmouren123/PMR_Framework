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
        private readonly Dictionary<ulong, PMR_SceneRuntime> sceneRuntimes =
            new Dictionary<ulong, PMR_SceneRuntime>();
        private readonly Dictionary<string, PMR_SceneRuntime> sceneRuntimesByKey =
            new Dictionary<string, PMR_SceneRuntime>(StringComparer.Ordinal);
        private static readonly List<PendingSystemRegistration> pendingSystemRegistrations =
            new List<PendingSystemRegistration>();
        private static readonly List<PendingModelRegistration> pendingModelRegistrations =
            new List<PendingModelRegistration>();
        private bool initialized;

        internal PMR_ModelMgr ModelMgr => modelMgr;
        public PMR_SystemMgr SystemMgr => systemMgr;
        public PMR_ServiceContainer Services => services;
        public IReadOnlyCollection<PMR_SceneRuntime> SceneRuntimes => sceneRuntimes.Values;
        public PMR_SceneRuntime ActiveSceneRuntime => PMR_SceneRuntime.Current;
        public ScenesFramework ActiveSceneFramework => ActiveSceneRuntime as ScenesFramework;
        public IReadOnlyList<ScenesFramework> SceneFrameworks => ScenesFramework.GetSceneFrameworks();
        public bool IsInitialized => initialized;
        public const string Version = "2.0.0";
        public const string GitUrl = "https://gitee.com/PXY2333/pmr_-framework.git";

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

        public static bool RegisterSystem(FrameworkType frameworkType, PMR_BaseSystem system)
        {
            return RegisterSystem(frameworkType, string.Empty, system);
        }

        public static bool RegisterSystem(
            FrameworkType frameworkType,
            string sceneKey,
            PMR_BaseSystem system)
        {
            if (system == null)
                return false;

            string normalizedKey = frameworkType == FrameworkType.Scene
                ? NormalizeSceneKey(sceneKey)
                : string.Empty;
            if (frameworkType == FrameworkType.Scene && string.IsNullOrEmpty(normalizedKey))
            {
                Debug.LogWarning("[PMR_Framework] A Scene System registration requires a non-empty scene key.");
                return false;
            }

            PMR_Framework framework = Instance;
            if (framework == null || !framework.initialized || framework.systemMgr == null)
            {
                QueueSystemRegistration(frameworkType, normalizedKey, system);
                return true;
            }

            if (frameworkType == FrameworkType.Main)
            {
                framework.CancelPendingSystemRegistration(system);
                return framework.RegisterGlobalSystem(system);
            }

            if (!framework.sceneRuntimesByKey.TryGetValue(normalizedKey, out PMR_SceneRuntime runtime) ||
                runtime == null || !runtime.IsEntered)
            {
                QueueSystemRegistration(frameworkType, normalizedKey, system);
                return true;
            }

            framework.CancelPendingSystemRegistration(system);
            return runtime.RegisterExplicitSystem(system);
        }

        public static bool RegisterModel(FrameworkType frameworkType, PMR_BaseModel model)
        {
            return RegisterModel(frameworkType, string.Empty, model);
        }

        public static bool RegisterModel(
            FrameworkType frameworkType,
            string sceneKey,
            PMR_BaseModel model)
        {
            if (model == null)
                return false;

            string normalizedKey = frameworkType == FrameworkType.Scene
                ? NormalizeSceneKey(sceneKey)
                : string.Empty;
            if (frameworkType == FrameworkType.Scene && string.IsNullOrEmpty(normalizedKey))
            {
                Debug.LogWarning("[PMR_Framework] A Scene Model registration requires a non-empty scene key.");
                return false;
            }

            PMR_Framework framework = Instance;
            if (framework == null || !framework.initialized || framework.modelMgr == null)
            {
                QueueModelRegistration(frameworkType, normalizedKey, model);
                return true;
            }

            RemovePendingModelRegistration(model);
            return framework.RegisterModelNow(frameworkType, normalizedKey, model);
        }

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

            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Global, string.Empty, services))
            {
                PMR_RuntimeRegistry.ApplyServices(services, PMR_RegistrationScope.Global);
                FlushPendingMainModelRegistrations();
                modelMgr.CreateRegisteredModels(PMR_RegistrationScope.Global);
                FlushPendingMainSystemRegistrations(false);
                CreateGlobalSystems();
                InitializeGlobalSystems();
            }

            int globalSystemCount = systemMgr != null ? systemMgr.Count : 0;
            PMR_ColorDebug.Success(
                "MainFrameWork 创建成功 版本=" + Version + " 全局System=" + globalSystemCount,
                this);

            if (systemMgr != null)
                StartCoroutine(systemMgr.AsyncInitSystems(this));
        }

        internal void RegisterSceneRuntime(PMR_SceneRuntime sceneRuntime)
        {
            if (sceneRuntime == null || !sceneRuntime.Scene.IsValid()) return;

            if (PMR_SceneRuntime.FindSceneFramework(sceneRuntime.Scene) != sceneRuntime)
            {
                Debug.LogWarning(
                    $"[PMR_Framework] Scene '{sceneRuntime.Scene.name}' already has a ScenesFramework. Only the first framework in this Scene is accepted; this one is ignored.",
                    sceneRuntime);
                return;
            }

            string sceneKey = NormalizeSceneKey(sceneRuntime.FrameworkKey);
            if (string.IsNullOrEmpty(sceneKey))
            {
                Debug.LogWarning("[PMR_Framework] A ScenesFramework requires a non-empty framework key.", sceneRuntime);
                return;
            }

            if (sceneRuntimesByKey.TryGetValue(sceneKey, out PMR_SceneRuntime keyedExisting) &&
                keyedExisting != null && keyedExisting != sceneRuntime)
            {
                Debug.LogWarning(
                    $"[PMR_Framework] Scene framework key '{sceneKey}' is already in use.", sceneRuntime);
                return;
            }

            ulong sceneHandle = PMR_SceneRuntime.GetSceneHandleId(sceneRuntime.Scene);
            if (sceneRuntimes.TryGetValue(sceneHandle, out PMR_SceneRuntime existing) &&
                existing != null && existing != sceneRuntime)
            {
                Debug.LogWarning(
                    $"[PMR_Framework] Scene '{sceneRuntime.Scene.name}' already has a ScenesFramework. The first framework is kept and this one is ignored.",
                    sceneRuntime);
                return;
            }

            sceneRuntimes[sceneHandle] = sceneRuntime;
            sceneRuntimesByKey[sceneKey] = sceneRuntime;
            sceneRuntime.EnterFromGlobalRuntime(this);
        }

        internal void UnregisterSceneRuntime(PMR_SceneRuntime sceneRuntime)
        {
            if (sceneRuntime == null) return;

            ulong sceneHandle = PMR_SceneRuntime.GetSceneHandleId(sceneRuntime.Scene);
            if (sceneRuntimes.TryGetValue(sceneHandle, out PMR_SceneRuntime registered) &&
                registered == sceneRuntime)
                sceneRuntimes.Remove(sceneHandle);

            string sceneKey = NormalizeSceneKey(sceneRuntime.FrameworkKey);
            if (sceneRuntimesByKey.TryGetValue(sceneKey, out PMR_SceneRuntime keyedRegistered) &&
                keyedRegistered == sceneRuntime)
                sceneRuntimesByKey.Remove(sceneKey);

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
                sceneRuntimesByKey.Clear();
            }

            systemMgr?.Dispose();
            modelMgr?.Clear();
            services?.Clear();
            pendingSystemRegistrations.Clear();
            pendingModelRegistrations.Clear();
            initialized = false;
        }

        public static T CreateSystem<T>() where T : PMR_BaseSystem
        {
            return CreateSystem<T>(PMR_RegistrationScope.Global);
        }

        public static T CreateSystem<T>(PMR_RegistrationScope scope, string sceneName = null)
            where T : PMR_BaseSystem
        {
            if (TryCreateSystem(scope, sceneName, out T system))
                return system;

            Debug.LogWarning($"[PMR_Framework] Cannot create System '{typeof(T).Name}': owner is not ready or the System already exists.");
            return null;
        }

        public static bool TryCreateSystem<T>(out T system) where T : PMR_BaseSystem
        {
            return TryCreateSystem(PMR_RegistrationScope.Global, string.Empty, out system);
        }

        public static bool TryCreateSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system)
            where T : PMR_BaseSystem
        {
            system = null;
            PMR_Framework framework = Instance;
            if (framework == null || !framework.initialized || framework.systemMgr == null)
                return false;

            if (scope == PMR_RegistrationScope.Scene)
                return framework.sceneRuntimesByKey.TryGetValue(NormalizeSceneKey(sceneName), out var runtime) &&
                       runtime != null && runtime.TryCreateSystem(out system);

            if (framework.systemMgr.HasSystem<T>(PMR_RegistrationScope.Global))
                return false;

            var host = new GameObject(typeof(T).Name);
            host.transform.SetParent(framework.transform, false);
            system = PMR_RuntimeRegistry.CreateSystemComponent<T>(host);
            if (system != null && framework.RegisterGlobalSystem(system))
                return true;

            Destroy(host);
            system = null;
            return false;
        }

        public static T GetSystem<T>() where T : class, ISystem
        {
            return GetSystem<T>(false);
        }

        public static T GetSystem<T>(bool initializeIfNeeded) where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
                return null;
            return framework.systemMgr.GetSystem<T>(initializeIfNeeded);
        }

        public static T GetSystem<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class, ISystem
        {
            return GetSystem<T>(scope, sceneName, false);
        }

        public static T GetSystem<T>(PMR_RegistrationScope scope, string sceneName, bool initializeIfNeeded) where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
                return null;
            return framework.systemMgr.GetSystem<T>(scope, sceneName, initializeIfNeeded);
        }

        public static T GetSystem<T>(PMR_RegistrationScope scope, bool initializeIfNeeded) where T : class, ISystem
        {
            return GetSystem<T>(scope, null, initializeIfNeeded);
        }

        public static bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            return TryGetSystem(out system, false);
        }

        public static bool TryGetSystem<T>(out T system, bool initializeIfNeeded) where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
            {
                system = null;
                return false;
            }

            return framework.systemMgr.TryGetSystem(out system, initializeIfNeeded);
        }

        public static bool TryGetSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system)
            where T : class, ISystem
        {
            return TryGetSystem(scope, sceneName, out system, false);
        }

        public static bool TryGetSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system, bool initializeIfNeeded) where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
            {
                system = null;
                return false;
            }

            return framework.systemMgr.TryGetSystem(scope, sceneName, out system, initializeIfNeeded);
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
            return GetModel<T>(false);
        }

        public static T GetModel<T>(bool initializeIfNeeded) where T : class
        {
            return GetModel<T>(PMR_RegistrationScope.Global, initializeIfNeeded);
        }

        public static T GetModel<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class
        {
            return GetModel<T>(scope, sceneName, false);
        }

        public static T GetModel<T>(PMR_RegistrationScope scope, string sceneName, bool initializeIfNeeded) where T : class
        {
            PMR_Framework framework = Instance;
            if (!CanAccessModelOwner(framework, scope, sceneName, true))
                return null;
            return framework.modelMgr.GetModel<T>(scope, sceneName, initializeIfNeeded);
        }

        public static T GetModel<T>(PMR_RegistrationScope scope, bool initializeIfNeeded) where T : class
        {
            return GetModel<T>(scope, null, initializeIfNeeded);
        }

        public static bool TryGetModel<T>(out T model) where T : class
        {
            return TryGetModel(out model, false);
        }

        public static bool TryGetModel<T>(out T model, bool initializeIfNeeded) where T : class
        {
            return TryGetModel(PMR_RegistrationScope.Global, string.Empty, out model, initializeIfNeeded);
        }

        public static bool TryGetModel<T>(PMR_RegistrationScope scope, string sceneName, out T model)
            where T : class
        {
            return TryGetModel(scope, sceneName, out model, false);
        }

        public static bool TryGetModel<T>(PMR_RegistrationScope scope, string sceneName, out T model, bool initializeIfNeeded) where T : class
        {
            PMR_Framework framework = Instance;
            if (!CanAccessModelOwner(framework, scope, sceneName, false))
            {
                model = null;
                return false;
            }

            return framework.modelMgr.TryGetModel(scope, sceneName, out model, initializeIfNeeded);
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

        private bool RegisterGlobalSystem(PMR_BaseSystem system, bool initialize = true)
        {
            if (system == null || systemMgr == null)
                return false;

            bool wasRegistered = systemMgr.IsRegistered(system);
            PMR_SystemRegistrationInfo registration =
                new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
            systemMgr.RegisterSystem(system, registration.Scope, registration.SceneName);
            PMR_RuntimeRegistry.ApplySystemBinding(services, system);
            services?.Inject(system);
            if (!wasRegistered)
                system.NotifyRegistered(registration);
            if (initialize && !system.IsInitialized)
                system.InitSystem(true);
            return true;
        }

        private bool RegisterModelNow(
            FrameworkType frameworkType,
            string sceneKey,
            PMR_BaseModel model)
        {
            if (modelMgr == null || model == null)
                return false;

            PMR_RegistrationScope scope = frameworkType == FrameworkType.Scene
                ? PMR_RegistrationScope.Scene
                : PMR_RegistrationScope.Global;
            if (scope == PMR_RegistrationScope.Scene &&
                !CanAccessModelOwner(this, scope, sceneKey, false))
                return false;

            return modelMgr.RegisterModel(model.GetType(), model, scope, sceneKey);
        }

        internal void FlushPendingSceneSystemRegistrations(PMR_SceneRuntime runtime)
        {
            if (runtime == null)
                return;

            string sceneKey = NormalizeSceneKey(runtime.FrameworkKey);
            for (int i = pendingSystemRegistrations.Count - 1; i >= 0; i--)
            {
                PendingSystemRegistration pending = pendingSystemRegistrations[i];
                if (pending.FrameworkType != FrameworkType.Scene || pending.SceneKey != sceneKey)
                    continue;

                pendingSystemRegistrations.RemoveAt(i);
                if (pending.System != null && !runtime.RegisterExplicitSystem(pending.System))
                    QueueSystemRegistration(pending.FrameworkType, pending.SceneKey, pending.System);
            }
        }

        private void FlushPendingMainSystemRegistrations(bool initialize = true)
        {
            for (int i = pendingSystemRegistrations.Count - 1; i >= 0; i--)
            {
                PendingSystemRegistration pending = pendingSystemRegistrations[i];
                if (pending.FrameworkType != FrameworkType.Main)
                    continue;

                pendingSystemRegistrations.RemoveAt(i);
                if (pending.System != null && !RegisterGlobalSystem(pending.System, initialize))
                    QueueSystemRegistration(pending.FrameworkType, pending.SceneKey, pending.System);
            }
        }

        internal void FlushPendingSceneModelRegistrations(PMR_SceneRuntime runtime)
        {
            if (runtime == null)
                return;

            string sceneKey = NormalizeSceneKey(runtime.FrameworkKey);
            for (int i = pendingModelRegistrations.Count - 1; i >= 0; i--)
            {
                PendingModelRegistration pending = pendingModelRegistrations[i];
                if (pending.FrameworkType != FrameworkType.Scene || pending.SceneKey != sceneKey)
                    continue;

                pendingModelRegistrations.RemoveAt(i);
                if (pending.Model != null &&
                    !RegisterModelNow(pending.FrameworkType, pending.SceneKey, pending.Model))
                    QueueModelRegistration(pending.FrameworkType, pending.SceneKey, pending.Model);
            }
        }

        private void FlushPendingMainModelRegistrations()
        {
            for (int i = pendingModelRegistrations.Count - 1; i >= 0; i--)
            {
                PendingModelRegistration pending = pendingModelRegistrations[i];
                if (pending.FrameworkType != FrameworkType.Main)
                    continue;

                pendingModelRegistrations.RemoveAt(i);
                if (pending.Model != null &&
                    !RegisterModelNow(pending.FrameworkType, pending.SceneKey, pending.Model))
                    QueueModelRegistration(pending.FrameworkType, pending.SceneKey, pending.Model);
            }
        }

        internal void CancelPendingSystemRegistration(PMR_BaseSystem system)
        {
            if (system == null)
                return;

            for (int i = pendingSystemRegistrations.Count - 1; i >= 0; i--)
            {
                if (pendingSystemRegistrations[i].System == system)
                    pendingSystemRegistrations.RemoveAt(i);
            }
        }

        private static void QueueSystemRegistration(
            FrameworkType frameworkType,
            string sceneKey,
            PMR_BaseSystem system)
        {
            for (int i = pendingSystemRegistrations.Count - 1; i >= 0; i--)
            {
                if (pendingSystemRegistrations[i].System == system)
                    pendingSystemRegistrations.RemoveAt(i);
            }

            pendingSystemRegistrations.Add(new PendingSystemRegistration(frameworkType, sceneKey, system));
        }

        private static void QueueModelRegistration(
            FrameworkType frameworkType,
            string sceneKey,
            PMR_BaseModel model)
        {
            for (int i = pendingModelRegistrations.Count - 1; i >= 0; i--)
            {
                if (pendingModelRegistrations[i].Model == model)
                    pendingModelRegistrations.RemoveAt(i);
            }

            pendingModelRegistrations.Add(new PendingModelRegistration(frameworkType, sceneKey, model));
        }

        private static void RemovePendingModelRegistration(PMR_BaseModel model)
        {
            for (int i = pendingModelRegistrations.Count - 1; i >= 0; i--)
            {
                if (pendingModelRegistrations[i].Model == model)
                    pendingModelRegistrations.RemoveAt(i);
            }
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
                PMR_BaseSystem system = registration.Factory(go);
                if (system != null)
                    RegisterGlobalSystem(system, false);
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
                if (system != null && registration.Matches(system) &&
                    systemMgr.GetRegistration(system).Scope == PMR_RegistrationScope.Global)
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
                    if (runtime != null && runtime.IsEntered &&
                        NormalizeSceneKey(runtime.FrameworkKey) == NormalizeSceneKey(sceneName))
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

        private static string NormalizeSceneKey(string sceneKey)
        {
            return string.IsNullOrWhiteSpace(sceneKey) ? string.Empty : sceneKey.Trim();
        }

        private sealed class PendingSystemRegistration
        {
            public PendingSystemRegistration(
                FrameworkType frameworkType,
                string sceneKey,
                PMR_BaseSystem system)
            {
                FrameworkType = frameworkType;
                SceneKey = sceneKey ?? string.Empty;
                System = system;
            }

            public FrameworkType FrameworkType { get; }
            public string SceneKey { get; }
            public PMR_BaseSystem System { get; }
        }

        private sealed class PendingModelRegistration
        {
            public PendingModelRegistration(
                FrameworkType frameworkType,
                string sceneKey,
                PMR_BaseModel model)
            {
                FrameworkType = frameworkType;
                SceneKey = sceneKey ?? string.Empty;
                Model = model;
            }

            public FrameworkType FrameworkType { get; }
            public string SceneKey { get; }
            public PMR_BaseModel Model { get; }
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
