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
    public class PMR_Framework : PMR_FrameworkSingleton<PMR_Framework>
    {
        private PMR_ModelMgr modelManager;
        private PMR_SystemMgr systemManager;
        private PMR_ServiceContainer serviceContainer;
        private CLIRunTimeCore cli;
        private readonly Dictionary<ulong, PMR_SceneRuntime> runtimesByScene =
            new Dictionary<ulong, PMR_SceneRuntime>();
        private readonly Dictionary<string, PMR_SceneRuntime> runtimesByKey =
            new Dictionary<string, PMR_SceneRuntime>(StringComparer.Ordinal);
        private static readonly List<PendingSystemRegistration> pendingSystemRegistrations =
            new List<PendingSystemRegistration>();
        private static readonly List<PendingModelRegistration> pendingModelRegistrations =
            new List<PendingModelRegistration>();
        private bool isInitialized;

        internal PMR_ModelMgr ModelMgr => modelManager;
        public PMR_SystemMgr SystemMgr => systemManager;
        public PMR_ServiceContainer Services => serviceContainer;
        public CLIRunTimeCore CLI => cli;
        public IReadOnlyCollection<PMR_SceneRuntime> SceneRuntimes => runtimesByScene.Values;
        public PMR_SceneRuntime ActiveSceneRuntime => PMR_SceneRuntime.Current;
        public ScenesFramework ActiveSceneFramework => ActiveSceneRuntime as ScenesFramework;
        public IReadOnlyList<ScenesFramework> SceneFrameworks => ScenesFramework.GetSceneFrameworks();
        public bool IsInitialized => isInitialized;
        public const string Version = "2.0.0";
        public const string GitUrl = "https://gitee.com/PXY2333/pmr_-framework.git";

        /// <summary>Returns the placed MainFrameWork without creating an implicit GameObject.</summary>
        public static PMR_Framework Instance
        {
            get
            {
                return PMR_FrameworkSingleton<PMR_Framework>.TryGetExistingInstance(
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
            if (framework == null || !framework.isInitialized || framework.systemManager == null)
            {
                QueueSystemRegistration(frameworkType, normalizedKey, system);
                return true;
            }

            if (frameworkType == FrameworkType.Main)
            {
                framework.CancelPendingSystemRegistration(system);
                return framework.RegisterGlobalSystem(system);
            }

            if (!framework.runtimesByKey.TryGetValue(normalizedKey, out PMR_SceneRuntime runtime) ||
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
            if (framework == null || !framework.isInitialized || framework.modelManager == null)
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

            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;

            Initialize();
        }

        private void Initialize()
        {
            if (isInitialized) return;

            serviceContainer = new PMR_ServiceContainer();
            serviceContainer.RegisterInstance(this);
            modelManager = new PMR_ModelMgr();
            serviceContainer.RegisterInstance(modelManager);

            systemManager = new PMR_SystemMgr();
            serviceContainer.RegisterInstance(systemManager);
            cli = new CLIRunTimeCore(this);
            serviceContainer.RegisterInstance(cli);
            systemManager.Initialize(true);

            isInitialized = true;

            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Global, string.Empty, serviceContainer))
            {
                PMR_RuntimeRegistry.ApplyServices(serviceContainer, PMR_RegistrationScope.Global);
                FlushPendingMainModelRegistrations();
                modelManager.CreateRegisteredModels(PMR_RegistrationScope.Global);
                FlushPendingMainSystemRegistrations(false);
                CreateGlobalSystems();
                InitializeGlobalSystems();
            }

            int globalSystemCount = systemManager != null ? systemManager.Count : 0;
            PMR_ColorDebug.Success(
                "MainFrameWork 创建成功 版本=" + Version + " 全局System=" + globalSystemCount,
                this);

            if (systemManager != null)
                StartCoroutine(systemManager.AsyncInitSystems(this));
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

            if (runtimesByKey.TryGetValue(sceneKey, out PMR_SceneRuntime keyedExisting) &&
                keyedExisting != null && keyedExisting != sceneRuntime)
            {
                Debug.LogWarning(
                    $"[PMR_Framework] Scene framework key '{sceneKey}' is already in use.", sceneRuntime);
                return;
            }

            ulong sceneHandle = PMR_SceneRuntime.GetSceneHandleId(sceneRuntime.Scene);
            if (runtimesByScene.TryGetValue(sceneHandle, out PMR_SceneRuntime existing) &&
                existing != null && existing != sceneRuntime)
            {
                Debug.LogWarning(
                    $"[PMR_Framework] Scene '{sceneRuntime.Scene.name}' already has a ScenesFramework. The first framework is kept and this one is ignored.",
                    sceneRuntime);
                return;
            }

            runtimesByScene[sceneHandle] = sceneRuntime;
            runtimesByKey[sceneKey] = sceneRuntime;
            sceneRuntime.EnterFromGlobalRuntime(this);
        }

        internal void UnregisterSceneRuntime(PMR_SceneRuntime sceneRuntime)
        {
            if (sceneRuntime == null) return;

            ulong sceneHandle = PMR_SceneRuntime.GetSceneHandleId(sceneRuntime.Scene);
            if (runtimesByScene.TryGetValue(sceneHandle, out PMR_SceneRuntime registered) &&
                registered == sceneRuntime)
                runtimesByScene.Remove(sceneHandle);

            string sceneKey = NormalizeSceneKey(sceneRuntime.FrameworkKey);
            if (runtimesByKey.TryGetValue(sceneKey, out PMR_SceneRuntime keyedRegistered) &&
                keyedRegistered == sceneRuntime)
                runtimesByKey.Remove(sceneKey);

        }

        private void Update()
        {
            if (isInitialized && systemManager != null)
                systemManager.UpdateSystems();
        }

        private void LateUpdate()
        {
            if (isInitialized && systemManager != null)
                systemManager.LateUpdateSystems();
        }

        private void FixedUpdate()
        {
            if (isInitialized && systemManager != null)
                systemManager.FixedUpdateSystems();
        }

        public void Shutdown()
        {
            if (!isInitialized) return;

            if (runtimesByScene.Count > 0)
            {
                var runtimes = new List<PMR_SceneRuntime>(runtimesByScene.Values);
                for (int i = 0; i < runtimes.Count; i++)
                    runtimes[i]?.ExitFromGlobalRuntime(false);
                runtimesByScene.Clear();
                runtimesByKey.Clear();
            }

            cli?.Dispose();
            cli = null;
            systemManager?.Dispose();
            modelManager?.Clear();
            serviceContainer?.Clear();
            pendingSystemRegistrations.Clear();
            pendingModelRegistrations.Clear();
            isInitialized = false;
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
            if (framework == null || !framework.isInitialized || framework.systemManager == null)
                return false;

            if (scope == PMR_RegistrationScope.Scene)
                return framework.runtimesByKey.TryGetValue(NormalizeSceneKey(sceneName), out var runtime) &&
                       runtime != null && runtime.TryCreateSystem(out system);

            if (framework.systemManager.HasSystem<T>(PMR_RegistrationScope.Global))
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
            if (framework == null || framework.systemManager == null)
                return null;
            return framework.systemManager.GetSystem<T>(initializeIfNeeded);
        }

        public static T GetSystem<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class, ISystem
        {
            return GetSystem<T>(scope, sceneName, false);
        }

        public static T GetSystem<T>(PMR_RegistrationScope scope, string sceneName, bool initializeIfNeeded) where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemManager == null)
                return null;
            return framework.systemManager.GetSystem<T>(scope, sceneName, initializeIfNeeded);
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
            if (framework == null || framework.systemManager == null)
            {
                system = null;
                return false;
            }

            return framework.systemManager.TryGetSystem(out system, initializeIfNeeded);
        }

        public static bool TryGetSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system)
            where T : class, ISystem
        {
            return TryGetSystem(scope, sceneName, out system, false);
        }

        public static bool TryGetSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system, bool initializeIfNeeded) where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemManager == null)
            {
                system = null;
                return false;
            }

            return framework.systemManager.TryGetSystem(scope, sceneName, out system, initializeIfNeeded);
        }

        public static bool HasSystem<T>() where T : class, ISystem
        {
            return HasSystem<T>(PMR_RegistrationScope.Global, string.Empty);
        }

        public static bool HasSystem<T>(PMR_RegistrationScope scope, string sceneName = null)
            where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            return framework != null && framework.systemManager != null &&
                   framework.systemManager.HasSystem<T>(scope, sceneName);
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
            return framework.modelManager.GetModel<T>(scope, sceneName, initializeIfNeeded);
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

            return framework.modelManager.TryGetModel(scope, sceneName, out model, initializeIfNeeded);
        }

        public static bool HasModel<T>() where T : class
        {
            return HasModel<T>(PMR_RegistrationScope.Global, string.Empty);
        }

        public static bool HasModel<T>(PMR_RegistrationScope scope, string sceneName = null)
            where T : class
        {
            PMR_Framework framework = Instance;
            return framework != null && framework.modelManager != null &&
                   framework.modelManager.HasModel<T>(scope, sceneName);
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
            return framework.modelManager.CreateModel<T>(scope, sceneName);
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

            return framework.modelManager.TryCreateModel(scope, sceneName, out model);
        }

        public static bool DestroyModel<T>() where T : class
        {
            return DestroyModel<T>(PMR_RegistrationScope.Global);
        }

        public static bool DestroyModel<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class
        {
            PMR_Framework framework = Instance;
            return CanAccessModelOwner(framework, scope, sceneName, false) &&
                   framework.modelManager.DestroyModel<T>(scope, sceneName);
        }

        private bool RegisterGlobalSystem(PMR_BaseSystem system, bool initialize = true)
        {
            if (system == null || systemManager == null)
                return false;

            bool wasRegistered = systemManager.IsRegistered(system);
            PMR_SystemRegistrationInfo registration =
                new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
            systemManager.RegisterSystem(system, registration.Scope, registration.SceneName);
            PMR_RuntimeRegistry.ApplySystemBinding(serviceContainer, system);
            serviceContainer?.Inject(system);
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
            if (modelManager == null || model == null)
                return false;

            PMR_RegistrationScope scope = frameworkType == FrameworkType.Scene
                ? PMR_RegistrationScope.Scene
                : PMR_RegistrationScope.Global;
            if (scope == PMR_RegistrationScope.Scene &&
                !CanAccessModelOwner(this, scope, sceneKey, false))
                return false;

            return modelManager.RegisterModel(model.GetType(), model, scope, sceneKey);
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
            if (systemManager == null)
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
            if (systemManager == null || registration == null)
                return false;

            IReadOnlyList<ISystem> systems = systemManager.Systems;
            for (int i = 0; i < systems.Count; i++)
            {
                ISystem system = systems[i];
                if (system != null && registration.Matches(system) &&
                    systemManager.GetRegistration(system).Scope == PMR_RegistrationScope.Global)
                    return true;
            }

            return false;
        }

        private void InitializeGlobalSystems()
        {
            if (systemManager == null)
                return;

            IReadOnlyList<ISystem> systems = systemManager.Systems;
            for (int i = 0; i < systems.Count; i++)
            {
                ISystem system = systems[i];
                if (system == null)
                    continue;

                PMR_SystemRegistrationInfo registration = systemManager.GetRegistration(system);
                if (registration.Scope != PMR_RegistrationScope.Global)
                    continue;

                PMR_RuntimeRegistry.ApplySystemBinding(serviceContainer, system);
                serviceContainer.Inject(system);
                system.InitSystem(true);
            }
        }

        private static bool CanAccessModelOwner(
            PMR_Framework framework,
            PMR_RegistrationScope scope,
            string sceneName,
            bool logWarning)
        {
            if (framework == null || framework.modelManager == null)
                return false;
            if (scope != PMR_RegistrationScope.Scene)
                return true;

            bool isEnteredOwner = false;
            if (!string.IsNullOrEmpty(sceneName))
            {
                foreach (PMR_SceneRuntime runtime in framework.runtimesByScene.Values)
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
            if (framework == null || framework.serviceContainer == null)
            {
                service = default;
                return false;
            }

            return framework.serviceContainer.TryResolve(out service);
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
