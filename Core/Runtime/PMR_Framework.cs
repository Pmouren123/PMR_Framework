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
        private PMR_EventCenterMgr eventCenterManager;
        /// <summary>Snapshot of this Global owner's live event centers.</summary>
        public IReadOnlyList<PMR_EventCenter> EventCenters => eventCenterManager?.Snapshot() ?? Array.Empty<PMR_EventCenter>();
        private PMR_SystemMgr systemManager;
        private PMR_ServiceContainer serviceContainer;
        private CLIRunTimeCore cli;
        private PMR_RuntimeScheduler scheduler;
        private Coroutine asyncInitialization;
        private readonly Dictionary<ulong, PMR_SceneRuntime> runtimesByScene =
            new Dictionary<ulong, PMR_SceneRuntime>();
        private readonly Dictionary<string, PMR_SceneRuntime> runtimesByKey =
            new Dictionary<string, PMR_SceneRuntime>(StringComparer.Ordinal);
        private static readonly List<PendingSystemRegistration> pendingSystemRegistrations =
            new List<PendingSystemRegistration>();
        private static readonly List<PendingModelRegistration> pendingModelRegistrations =
            new List<PendingModelRegistration>();
        private bool isInitialized;
        private bool isInitializing;
        private bool isShuttingDown;
        private readonly List<GameObject> createdSystemObjects = new List<GameObject>();
        private bool CanRegisterObjects => (isInitialized || isInitializing) && !isShuttingDown;

        internal PMR_ModelMgr ModelMgr => modelManager;
        internal PMR_SystemMgr SystemMgr => systemManager;
        /// <summary>框架持有的调度器；初始化前为 null，用于读取异步初始化状态。</summary>
        public PMR_RuntimeScheduler Scheduler => scheduler;
        public PMR_ServiceContainer Services => serviceContainer;
        public CLIRunTimeCore CLI => cli;
        public IReadOnlyCollection<PMR_SceneRuntime> SceneRuntimes => runtimesByScene.Values;
        public PMR_SceneRuntime ActiveSceneRuntime => PMR_SceneRuntime.Current;
        public ScenesFramework ActiveSceneFramework => ActiveSceneRuntime as ScenesFramework;
        public IReadOnlyList<ScenesFramework> SceneFrameworks => ScenesFramework.GetSceneFrameworks();
        /// <summary>全局同步初始化全部成功后为 true；初始化失败或开始关闭后为 false，不代表异步初始化已完成。</summary>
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

        // Discovery is owned by framework startup, scene entry and scene load, never a companion component.
        internal static void RegisterDeclaredSystem(PMR_BaseSystem system)
        {
            if (system == null || PMR_RuntimeRegistry.IsCreatingSystem ||
                !PMR_RuntimeRegistry.TryGetSystemRegistration(system.GetType(), out var registration)) return;
            if (Instance?.SystemMgr?.IsRegistered(system) == true) return;

            if (registration.Scope == PMR_RegistrationScope.Global)
                RegisterSystem(FrameworkType.Main, system);
            else
            {
                string key = registration.SceneKey;
                if (string.IsNullOrEmpty(key))
                    key = PMR_SceneRuntime.FindSceneFramework(system.gameObject.scene)?.FrameworkKey;
                if (!string.IsNullOrEmpty(key)) RegisterSystem(FrameworkType.Scene, key, system);
            }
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
            if (framework != null && framework.isShuttingDown) return false;
            if (framework == null || !framework.CanRegisterObjects || framework.systemManager == null)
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
            if (framework != null && framework.isShuttingDown) return false;
            if (framework == null || !framework.CanRegisterObjects || framework.modelManager == null)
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
            if (isInitialized || isInitializing || isShuttingDown) return;
            isInitializing = true;
            try
            {
                // Register only existing declared components, including inactive ones.
                // A type declaration never creates a missing System in the scene.
                // Unity 6.4+ deprecates the sort-mode parameter; earlier Unity 6 versions still require it.
#if UNITY_6000_4_OR_NEWER
                var placedSystems = FindObjectsByType<PMR_BaseSystem>(FindObjectsInactive.Include);
#elif UNITY_2023_1_OR_NEWER
                var placedSystems = FindObjectsByType<PMR_BaseSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#else
                var placedSystems = FindObjectsOfType<PMR_BaseSystem>(true);
#endif
                foreach (PMR_BaseSystem system in placedSystems)
                    RegisterDeclaredSystem(system);

                scheduler = new PMR_RuntimeScheduler();
                serviceContainer = new PMR_ServiceContainer();
                serviceContainer.RegisterInstance(this);
                serviceContainer.RegisterInstance(scheduler);
                modelManager = new PMR_ModelMgr(scheduler);
                eventCenterManager = new PMR_EventCenterMgr(PMR_RegistrationScope.Global);
                serviceContainer.RegisterInstance(modelManager);

                systemManager = new PMR_SystemMgr(scheduler);
                serviceContainer.RegisterInstance(systemManager);
                cli = new CLIRunTimeCore(this);
                serviceContainer.RegisterInstance(cli);


                using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Global, string.Empty, serviceContainer))
                {
                    PMR_RuntimeRegistry.ApplyServices(serviceContainer, PMR_RegistrationScope.Global);
                    eventCenterManager.CreateRegistered();
                    FlushPendingMainModelRegistrations();
                    modelManager.CreateRegisteredModels(PMR_RegistrationScope.Global);
                    FlushPendingMainSystemRegistrations(false);
                    InitializeGlobalSystems();
                }

                if (!isInitializing) return; // A lifecycle hook may have shut down this attempt.
                isInitialized = true;
                int globalSystemCount = systemManager != null ? systemManager.Count : 0;
                PMR_ColorDebug.Success(
                    "MainFrameWork 创建成功 版本=" + Version + " 全局System=" + globalSystemCount,
                    this);

                if (systemManager != null)
                    asyncInitialization = StartCoroutine(scheduler.AsyncInitSystems(systemManager));
            }
            catch (Exception error)
            {
                var errors = new PMR_LifecycleErrors();
                errors.Capture(Shutdown, "Global framework initialization rollback");
                errors.Rethrow(error, "Global framework initialization and rollback failed");
                throw;
            }
            finally { isInitializing = false; }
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
                scheduler.UpdateSystems(systemManager);
        }

        private void LateUpdate()
        {
            if (isInitialized && systemManager != null)
                scheduler.LateUpdateSystems(systemManager);
        }

        private void FixedUpdate()
        {
            if (isInitialized && systemManager != null)
                scheduler.FixedUpdateSystems(systemManager);
        }

        /// <summary>关闭框架，依次清理场景、System、Model 和服务，并重置可用状态。</summary>
        /// <remarks>单个释放钩子失败不会阻止后续清理；清理完成后统一抛出包含原始异常的 AggregateException。可重复调用。</remarks>
        /// <exception cref="AggregateException">一个或多个生命周期清理步骤失败。</exception>
        public void Shutdown()
        {
            if (isShuttingDown || (!isInitialized && !isInitializing && systemManager == null &&
                modelManager == null && serviceContainer == null && cli == null && createdSystemObjects.Count == 0)) return;
            isShuttingDown = true;
            isInitialized = false;
            isInitializing = false;
            var errors = new PMR_LifecycleErrors();
            try
            {
                scheduler?.CancelAsyncInitialization();
                if (asyncInitialization != null)
                    errors.Capture(() => StopCoroutine(asyncInitialization), "stop asynchronous initialization");
                asyncInitialization = null;

                var runtimes = new List<PMR_SceneRuntime>(runtimesByScene.Values);
                for (int i = 0; i < runtimes.Count; i++)
                {
                    PMR_SceneRuntime runtime = runtimes[i];
                    if (runtime != null)
                        errors.Capture(() => runtime.ExitFromGlobalRuntime(false), "exit Scene '" + runtime.FrameworkKey + "'");
                }
                runtimesByScene.Clear();
                runtimesByKey.Clear();
                if (cli != null) errors.Capture(cli.Dispose, "dispose CLI");
                if (systemManager != null) errors.Capture(systemManager.Dispose, "dispose Global Systems");
                if (modelManager != null) errors.Capture(modelManager.Clear, "dispose remaining Models");
                if (eventCenterManager != null) errors.Capture(eventCenterManager.Clear, "clear Global event centers");
                foreach (GameObject host in createdSystemObjects)
                    if (host != null) errors.Capture(() => Destroy(host), "destroy framework-created System object");
                if (serviceContainer != null) errors.Capture(serviceContainer.Clear, "clear Global services");
            }
            finally
            {
                createdSystemObjects.Clear();
                pendingSystemRegistrations.Clear();
                pendingModelRegistrations.Clear();
                cli = null;
                systemManager = null;
                modelManager = null;
                eventCenterManager = null;
                serviceContainer = null;
                isShuttingDown = false;
            }
            errors.ThrowIfAny("Framework shutdown failed");
        }

        /// <summary>Queries only Global event centers. Never creates or falls back to a Scene.</summary>
        public static T GetEventCenter<T>() where T : PMR_EventCenter => Instance?.eventCenterManager?.Get<T>();

        public static bool TryGetEventCenter<T>(out T center) where T : PMR_EventCenter
        { center = GetEventCenter<T>(); return center != null; }

        public static bool HasEventCenter<T>() where T : PMR_EventCenter => GetEventCenter<T>() != null;

        /// <summary>Creates an untagged center in Global. Declared centers are created at startup.</summary>
        public static T CreateEventCenter<T>() where T : PMR_EventCenter, new()
        {
            var owner = Instance;
            return owner != null && owner.CanRegisterObjects ? owner.eventCenterManager?.Create<T>() : null;
        }

        public static bool TryCreateEventCenter<T>(out T center) where T : PMR_EventCenter, new()
        { center = CreateEventCenter<T>(); return center != null; }

        /// <summary>Registers an existing center to Global after the owner becomes available.</summary>
        public static bool RegisterEventCenter(PMR_EventCenter center)
        {
            var owner = Instance;
            return owner != null && owner.CanRegisterObjects && owner.eventCenterManager != null && owner.eventCenterManager.Register(center);
        }

        public static bool DestroyEventCenter<T>() where T : PMR_EventCenter
            => Instance?.eventCenterManager?.Destroy<T>() ?? false;

        /// <summary>通过调度器同步调用 Global 归属的 System。</summary>
        /// <typeparam name="TSystem">目标 System 的具体类型、基类或接口。</typeparam>
        /// <param name="call">在目标已就绪实例上执行的业务回调。</param>
        /// <remarks>只定位 Global，不初始化或创建目标、不查询场景、不自动记录撤销。业务回调异常原样传播。</remarks>
        /// <exception cref="ArgumentNullException">call 为 null。</exception>
        /// <exception cref="InvalidOperationException">框架不可用，或目标缺失、尚未完成同步初始化或已失去对应注册。</exception>
        public static void Call<TSystem>(Action<TSystem> call) where TSystem : class, ISystem
        {
            if (!TryCall(call))
                throw new InvalidOperationException($"[PMR] Global System '{typeof(TSystem).Name}' is not ready for a business call.");
        }

        /// <summary>尝试通过调度器同步调用 Global 归属的 System。</summary>
        /// <typeparam name="TSystem">目标 System 的具体类型、基类或接口。</typeparam>
        /// <param name="call">在目标已就绪实例上执行的业务回调。</param>
        /// <returns>找到已就绪的 Global 目标并完成回调时返回 true；框架或目标不可用时返回 false。</returns>
        /// <remarks>不初始化或创建目标，不回退到场景。false 只表示未能调度；业务回调异常不会被吞掉。</remarks>
        /// <exception cref="ArgumentNullException">call 为 null。</exception>
        public static bool TryCall<TSystem>(Action<TSystem> call) where TSystem : class, ISystem
        {
            if (call == null) throw new ArgumentNullException(nameof(call));
            PMR_Framework owner = Instance;
            return owner != null && owner.isInitialized &&
                owner.scheduler.TryCall(owner.systemManager, PMR_RegistrationScope.Global, string.Empty, owner.serviceContainer, call);
        }

        /// <summary>通过调度器同步查询 Global 归属的 System，并返回回调结果。</summary>
        /// <typeparam name="TSystem">目标 System 的具体类型、基类或接口。</typeparam>
        /// <typeparam name="TResult">查询回调的返回类型。</typeparam>
        /// <param name="query">在目标已就绪实例上执行的查询回调。</param>
        /// <returns>查询回调的返回值。</returns>
        /// <remarks>只定位 Global，不初始化、创建或查询场景目标。Query 名称不强制回调只读；回调异常原样传播。</remarks>
        /// <exception cref="ArgumentNullException">query 为 null。</exception>
        /// <exception cref="InvalidOperationException">框架或目标不可用，或目标未完成同步初始化、已失去对应注册。</exception>
        public static TResult Query<TSystem, TResult>(Func<TSystem, TResult> query) where TSystem : class, ISystem
        {
            if (!TryQuery(query, out TResult result))
                throw new InvalidOperationException($"[PMR] Global System '{typeof(TSystem).Name}' is not ready for a business query.");
            return result;
        }

        /// <summary>尝试通过调度器同步查询 Global 归属的 System。</summary>
        /// <typeparam name="TSystem">目标 System 的具体类型、基类或接口。</typeparam>
        /// <typeparam name="TResult">查询回调的返回类型。</typeparam>
        /// <param name="query">在目标已就绪实例上执行的查询回调。</param>
        /// <param name="result">成功时为回调返回值；未能调度时为 TResult 的默认值。</param>
        /// <returns>找到已就绪的 Global 目标并完成回调时返回 true，否则返回 false。</returns>
        /// <remarks>不初始化或创建目标，不回退到场景。业务回调异常原样传播，不转换为 false。</remarks>
        /// <exception cref="ArgumentNullException">query 为 null。</exception>
        public static bool TryQuery<TSystem, TResult>(Func<TSystem, TResult> query, out TResult result)
            where TSystem : class, ISystem
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            PMR_Framework owner = Instance;
            if (owner != null && owner.isInitialized)
                return owner.scheduler.TryQuery(owner.systemManager, PMR_RegistrationScope.Global,
                    string.Empty, owner.serviceContainer, query, out result);
            result = default;
            return false;
        }

        /// <summary>只查询 Global 归属的 System，不初始化或创建实例。</summary>
        /// <typeparam name="T">目标 System 的具体类型、基类或接口。</typeparam>
        /// <returns>匹配实例；框架不可用或目标不存在时返回 null。</returns>
        /// <remarks>不根据类型注册位置或活动场景选择归属，不回退到任何 Scene。场景对象请通过指定 ScenesFramework 实例查询。</remarks>
        public static T GetSystem<T>() where T : class, ISystem
        {
            PMR_Framework owner = Instance;
            return owner != null && owner.systemManager != null
                ? owner.systemManager.GetSystem<T>(PMR_RegistrationScope.Global)
                : null;
        }

        /// <summary>尝试查询 Global 归属的 System，不初始化或创建实例。</summary>
        /// <typeparam name="T">目标 System 的具体类型、基类或接口。</typeparam>
        /// <param name="system">匹配实例；查询失败时为 null。</param>
        /// <returns>仅在 Global 归属内找到目标时返回 true。</returns>
        /// <remarks>不跨域回退。</remarks>
        public static bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            PMR_Framework owner = Instance;
            if (owner != null && owner.systemManager != null)
                return owner.systemManager.TryGetSystem(PMR_RegistrationScope.Global, string.Empty, out system);
            system = null;
            return false;
        }

        /// <summary>检查 Global 归属是否已注册 System，不触发生命周期。</summary>
        /// <typeparam name="T">目标 System 的具体类型、基类或接口。</typeparam>
        /// <returns>存在匹配实例时返回 true。</returns>
        public static bool HasSystem<T>() where T : class, ISystem
        {
            return TryGetSystem(out T _);
        }

        /// <summary>显式初始化 Global 归属中已存在的 System。</summary>
        /// <typeparam name="T">目标 System 的具体类型、基类或接口。</typeparam>
        /// <returns>目标完成同步初始化且仍受该归属管理时返回 true；目标缺失或初始化仍在进行时返回 false。</returns>
        /// <remarks>不创建对象，不改变归属；已经初始化的对象不重复执行钩子。初始化异常原样传播。</remarks>
        public static bool InitializeSystem<T>() where T : class, ISystem
        {
            PMR_Framework owner = Instance;
            if (owner == null || !owner.isInitialized) return false;
            return owner.scheduler.InitializeSystem<T>(owner.systemManager, PMR_RegistrationScope.Global, string.Empty, owner.serviceContainer);
        }

        /// <summary>只查询 Global 归属的 Model，不初始化或创建实例。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <returns>匹配实例；框架不可用或目标不存在时返回 null。</returns>
        /// <remarks>不根据类型注册位置或活动场景选择归属，不回退到任何 Scene。场景对象请通过指定 ScenesFramework 实例查询。</remarks>
        public static T GetModel<T>() where T : class
        {
            PMR_Framework owner = Instance;
            return owner != null && owner.modelManager != null
                ? owner.modelManager.GetModel<T>(PMR_RegistrationScope.Global)
                : null;
        }

        /// <summary>尝试查询 Global 归属的 Model，不初始化或创建实例。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <param name="model">匹配实例；查询失败时为 null。</param>
        /// <returns>仅在 Global 归属内找到目标时返回 true。</returns>
        /// <remarks>不跨域回退。</remarks>
        public static bool TryGetModel<T>(out T model) where T : class
        {
            PMR_Framework owner = Instance;
            if (owner != null && owner.modelManager != null)
                return owner.modelManager.TryGetModel(PMR_RegistrationScope.Global, string.Empty, out model);
            model = null;
            return false;
        }

        /// <summary>检查 Global 归属是否已注册 Model，不触发生命周期。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <returns>存在匹配实例时返回 true。</returns>
        public static bool HasModel<T>() where T : class
        {
            return TryGetModel(out T _);
        }

        /// <summary>显式初始化 Global 归属中已存在的 Model。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <returns>目标完成同步初始化且仍受该归属管理时返回 true；目标缺失或初始化仍在进行时返回 false。</returns>
        /// <remarks>不创建对象，不改变归属；已经初始化的对象不重复执行钩子。初始化异常原样传播。</remarks>
        public static bool InitializeModel<T>() where T : class
        {
            PMR_Framework owner = Instance;
            if (owner == null || !owner.isInitialized) return false;
            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Global, string.Empty, owner.serviceContainer))
                return owner.modelManager.InitializeModel<T>(PMR_RegistrationScope.Global);
        }

        /// <summary>显式创建并初始化一个 Global System。</summary>
        /// <typeparam name="T">待创建的 System 组件类型。</typeparam>
        /// <returns>新实例；归属未就绪或已有该类型实例时返回 null。</returns>
        public static T CreateSystem<T>() where T : PMR_BaseSystem
        {
            if (TryCreateSystem(out T system)) return system;
            Debug.LogWarning($"[PMR_Framework] Cannot create Global System '{typeof(T).Name}': owner is not ready or the System already exists.");
            return null;
        }

        /// <summary>尝试创建并初始化一个 Global System。</summary>
        /// <typeparam name="T">待创建的 System 组件类型。</typeparam>
        /// <param name="system">成功时为新实例，否则为 null。</param>
        /// <returns>创建成功时返回 true。</returns>
        public static bool TryCreateSystem<T>(out T system) where T : PMR_BaseSystem
        {
            system = null;
            PMR_Framework owner = Instance;
            if (owner == null || !owner.CanRegisterObjects || owner.systemManager.HasSystem<T>(PMR_RegistrationScope.Global)) return false;
            var host = new GameObject(typeof(T).Name);
            host.transform.SetParent(owner.transform, false);
            owner.createdSystemObjects.Add(host);
            try
            {
                system = PMR_RuntimeRegistry.CreateSystemComponent<T>(host);
                if (system != null && owner.RegisterGlobalSystem(system)) return true;
            }
            catch (Exception error)
            {
                var errors = new PMR_LifecycleErrors();
                T failed = system;
                if (failed != null) errors.Capture(() => owner.systemManager?.UnRegisterSystem(failed), "remove failed System " + typeof(T).FullName);
                errors.Capture(() => Destroy(host), "destroy failed System object");
                owner.createdSystemObjects.Remove(host);
                errors.Rethrow(error, "System creation and rollback failed");
                throw;
            }
            Destroy(host);
            owner.createdSystemObjects.Remove(host);
            system = null;
            return false;
        }

        /// <summary>创建、托管并初始化一个 Global Model。</summary>
        /// <typeparam name="T">具有公开无参构造函数的 Model 类型。</typeparam>
        /// <returns>新实例；框架未就绪或对象已存在时返回 null。</returns>
        public static T CreateModel<T>() where T : PMR_BaseModel, new()
        {
            PMR_Framework owner = Instance;
            return owner != null && owner.CanRegisterObjects
                ? owner.modelManager.CreateModel<T>(PMR_RegistrationScope.Global)
                : null;
        }

        /// <summary>尝试创建、托管并初始化一个 Global Model。</summary>
        /// <typeparam name="T">具有公开无参构造函数的 Model 类型。</typeparam>
        /// <param name="model">成功时为新实例，否则为 null。</param>
        /// <returns>创建成功时返回 true。</returns>
        public static bool TryCreateModel<T>(out T model) where T : PMR_BaseModel, new()
        {
            PMR_Framework owner = Instance;
            if (owner != null && owner.CanRegisterObjects)
                return owner.modelManager.TryCreateModel(PMR_RegistrationScope.Global, string.Empty, out model);
            model = null;
            return false;
        }

        /// <summary>移除并释放 Global 归属中的 Model。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <returns>找到并移除目标时返回 true。</returns>
        /// <remarks>不影响任何场景中的同类型 Model。</remarks>
        public static bool DestroyModel<T>() where T : class
        {
            PMR_Framework owner = Instance;
            return owner != null && owner.modelManager != null &&
                owner.modelManager.DestroyModel<T>(PMR_RegistrationScope.Global);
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
                scheduler.NotifySystemRegistered(system, registration);
            if (initialize && !system.IsInitialized)
                scheduler.InitializeSystem(system, PMR_RegistrationScope.Global);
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

        private void InitializeGlobalSystems()
        {
            if (systemManager == null)
                return;

            IReadOnlyList<ISystem> systems = systemManager.Systems;
            for (int i = 0; i < systems.Count && isInitializing; i++)
            {
                ISystem system = systems[i];
                if (system == null)
                    continue;

                PMR_SystemRegistrationInfo registration = systemManager.GetRegistration(system);
                if (registration.Scope != PMR_RegistrationScope.Global)
                    continue;

                PMR_RuntimeRegistry.ApplySystemBinding(serviceContainer, system);
                serviceContainer.Inject(system);
                scheduler.InitializeSystem(system, PMR_RegistrationScope.Global);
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
            var errors = new PMR_LifecycleErrors();
            errors.Capture(Shutdown, "framework destruction cleanup");
            if (isOwner)
            {
                errors.Capture(PMR_RuntimeRegistry.Reset, "reset runtime registry");
                errors.Capture(PMR_MonoSingletonRuntime.ResetAll, "reset Mono singletons");
            }
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            base.OnDestroy();
            try { errors.ThrowIfAny("Framework destruction failed"); }
            catch (Exception error) { Debug.LogException(error, this); }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (PMR_BaseSystem system in root.GetComponentsInChildren<PMR_BaseSystem>(true))
                    RegisterDeclaredSystem(system);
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
