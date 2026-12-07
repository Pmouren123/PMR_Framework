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
        private PMR_EventCenterMgr eventCenterManager;
        private bool entered;
        private bool entering;
        private bool exiting;
        private readonly List<GameObject> createdSystemObjects = new List<GameObject>();
        private bool registeringSystems;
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

        /// <summary>在本场景 FrameworkKey 下创建并注册一个 System。</summary>
        /// <typeparam name="T">待创建的 System 组件类型。</typeparam>
        /// <returns>新实例；场景未进入或已存在匹配实例时返回 null。</returns>
        /// <remarks>同步初始化遵循 initializeSystemsOnEnter 配置。带注册特性的类型由框架创建，业务应直接查询。</remarks>
        public T CreateSystem<T>() where T : PMR_BaseSystem
        {
            if (TryCreateSystem(out T system))
                return system;

            Debug.LogWarning($"[PMR_SceneRuntime] Cannot create System '{typeof(T).Name}' in '{FrameworkKey}': owner is not ready or the System already exists.", this);
            return null;
        }

        /// <summary>通过调度器同步调用当前场景框架 FrameworkKey 下的 System。</summary>
        /// <typeparam name="TSystem">目标 System 的具体类型、基类或接口。</typeparam>
        /// <param name="call">在目标已就绪实例上执行的业务回调。</param>
        /// <remarks>只定位本实例绑定的场景，不根据 Unity 活动场景选取，不回退到 Global 或其他场景，不初始化、创建目标或自动记录撤销。</remarks>
        /// <exception cref="ArgumentNullException">call 为 null。</exception>
        /// <exception cref="InvalidOperationException">本场景框架未进入、全局框架不可用，或目标缺失、未完成同步初始化、已失去对应注册。</exception>
        public void Call<TSystem>(Action<TSystem> call) where TSystem : class, ISystem
        {
            if (!TryCall(call))
                throw new InvalidOperationException($"[PMR] Scene System '{typeof(TSystem).Name}' in '{FrameworkKey}' is not ready for a business call.");
        }

        /// <summary>尝试通过调度器同步调用当前场景框架 FrameworkKey 下的 System。</summary>
        /// <typeparam name="TSystem">目标 System 的具体类型、基类或接口。</typeparam>
        /// <param name="call">在目标已就绪实例上执行的业务回调。</param>
        /// <returns>找到本场景已就绪目标并完成回调时返回 true；框架或目标不可用时返回 false。</returns>
        /// <remarks>不跨域回退、不初始化或创建目标。业务回调异常原样传播，不转换为 false。</remarks>
        /// <exception cref="ArgumentNullException">call 为 null。</exception>
        public bool TryCall<TSystem>(Action<TSystem> call) where TSystem : class, ISystem
        {
            if (call == null) throw new ArgumentNullException(nameof(call));
            return entered && framework != null && framework.IsInitialized &&
                framework.Scheduler.TryCall(systemManager, PMR_RegistrationScope.Scene, FrameworkKey, services, call);
        }

        /// <summary>通过调度器同步查询当前场景框架 FrameworkKey 下的 System。</summary>
        /// <typeparam name="TSystem">目标 System 的具体类型、基类或接口。</typeparam>
        /// <typeparam name="TResult">查询回调的返回类型。</typeparam>
        /// <param name="query">在目标已就绪实例上执行的查询回调。</param>
        /// <returns>查询回调的返回值。</returns>
        /// <remarks>不初始化或创建目标，不回退到 Global 或其他场景。Query 名称不强制回调只读；回调异常原样传播。</remarks>
        /// <exception cref="ArgumentNullException">query 为 null。</exception>
        /// <exception cref="InvalidOperationException">场景未进入、全局框架不可用，或目标缺失、未完成同步初始化、已失去对应注册。</exception>
        public TResult Query<TSystem, TResult>(Func<TSystem, TResult> query) where TSystem : class, ISystem
        {
            if (!TryQuery(query, out TResult result))
                throw new InvalidOperationException($"[PMR] Scene System '{typeof(TSystem).Name}' in '{FrameworkKey}' is not ready for a business query.");
            return result;
        }

        /// <summary>尝试通过调度器同步查询当前场景框架 FrameworkKey 下的 System。</summary>
        /// <typeparam name="TSystem">目标 System 的具体类型、基类或接口。</typeparam>
        /// <typeparam name="TResult">查询回调的返回类型。</typeparam>
        /// <param name="query">在目标已就绪实例上执行的查询回调。</param>
        /// <param name="result">成功时为回调返回值；未能调度时为 TResult 的默认值。</param>
        /// <returns>找到本场景已就绪目标并完成回调时返回 true，否则返回 false。</returns>
        /// <remarks>不跨域回退、不初始化或创建目标。业务回调异常原样传播，不转换为 false。</remarks>
        /// <exception cref="ArgumentNullException">query 为 null。</exception>
        public bool TryQuery<TSystem, TResult>(Func<TSystem, TResult> query, out TResult result)
            where TSystem : class, ISystem
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (entered && framework != null && framework.IsInitialized)
                return framework.Scheduler.TryQuery(systemManager, PMR_RegistrationScope.Scene,
                    FrameworkKey, services, query, out result);
            result = default;
            return false;
        }

        /// <summary>尝试在本场景 FrameworkKey 下创建并注册一个 System。</summary>
        /// <typeparam name="T">待创建的 System 组件类型。</typeparam>
        /// <param name="system">成功时为新实例，失败时为 null。</param>
        /// <returns>成功创建并注册时返回 true。</returns>
        /// <remarks>不返回已有实例，不跨域回退。同步初始化遵循 initializeSystemsOnEnter 配置；初始化异常原样传播。</remarks>
        public bool TryCreateSystem<T>(out T system) where T : PMR_BaseSystem
        {
            system = null;
            if (!entered || systemManager == null ||
                systemManager.HasSystem<T>(PMR_RegistrationScope.Scene, FrameworkKey))
                return false;

            var host = new GameObject(typeof(T).Name);
            host.transform.SetParent(transform, false);
            createdSystemObjects.Add(host);
            try
            {
                system = PMR_RuntimeRegistry.CreateSystemComponent<T>(host);
                if (system != null && RegisterExplicitSystem(system)) return true;
            }
            catch (Exception error)
            {
                var errors = new PMR_LifecycleErrors();
                T failed = system;
                if (failed != null) errors.Capture(() => systemManager?.UnRegisterSystem(failed), "remove failed Scene System " + typeof(T).FullName);
                errors.Capture(() => Destroy(host), "destroy failed Scene System object");
                createdSystemObjects.Remove(host);
                errors.Rethrow(error, "Scene System creation and rollback failed");
                throw;
            }
            Destroy(host);
            createdSystemObjects.Remove(host);
            system = null;
            return false;
        }

        /// <summary>只查询本场景实例 FrameworkKey 下的 System，不初始化或创建。</summary>
        /// <typeparam name="T">目标 System 的具体类型、基类或接口。</typeparam>
        /// <returns>匹配实例；归属不可用或目标不存在时返回 null。</returns>
        /// <remarks>不使用 Current 或 Unity 活动场景选择目标，不回退到 Global 或其他场景。</remarks>
        public T GetSystem<T>() where T : class, ISystem
        {
            return systemManager != null
                ? systemManager.GetSystem<T>(PMR_RegistrationScope.Scene, FrameworkKey)
                : null;
        }

        /// <summary>尝试查询本场景实例 FrameworkKey 下的 System，不触发生命周期。</summary>
        /// <typeparam name="T">目标 System 的具体类型、基类或接口。</typeparam>
        /// <param name="system">匹配实例；查询失败时为 null。</param>
        /// <returns>仅在本场景归属内找到目标时返回 true。</returns>
        public bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            if (systemManager != null)
                return systemManager.TryGetSystem(PMR_RegistrationScope.Scene, FrameworkKey, out system);
            system = null;
            return false;
        }

        /// <summary>检查本场景归属是否已注册 System，不触发生命周期。</summary>
        /// <typeparam name="T">目标 System 的具体类型、基类或接口。</typeparam>
        /// <returns>存在匹配实例时返回 true。</returns>
        public bool HasSystem<T>() where T : class, ISystem
        {
            return TryGetSystem(out T _);
        }

        /// <summary>显式初始化本场景归属中已存在的 System。</summary>
        /// <typeparam name="T">目标 System 的具体类型、基类或接口。</typeparam>
        /// <returns>目标完成同步初始化且仍受本场景管理时返回 true；缺失或初始化仍在进行时返回 false。</returns>
        /// <remarks>不创建、不跨域回退、不重复执行已完成的初始化。初始化异常原样传播。</remarks>
        public bool InitializeSystem<T>() where T : class, ISystem
        {
            if (!entered || framework == null || !framework.IsInitialized) return false;
            return framework.Scheduler.InitializeSystem<T>(systemManager, PMR_RegistrationScope.Scene, FrameworkKey, services);
        }

        /// <summary>Snapshot of this Scene owner's live event centers.</summary>
        public IReadOnlyList<PMR_EventCenter> EventCenters => eventCenterManager?.Snapshot() ?? Array.Empty<PMR_EventCenter>();

        /// <summary>Queries this Scene only; no fallback to Global or another Scene.</summary>
        public T GetEventCenter<T>() where T : PMR_EventCenter => eventCenterManager?.Get<T>();
        public bool TryGetEventCenter<T>(out T center) where T : PMR_EventCenter
        { center = GetEventCenter<T>(); return center != null; }
        public bool HasEventCenter<T>() where T : PMR_EventCenter => GetEventCenter<T>() != null;

        /// <summary>Creates an untagged center after this Scene has entered.</summary>
        public T CreateEventCenter<T>() where T : PMR_EventCenter, new()
            => entered && !exiting ? eventCenterManager?.Create<T>() : null;
        public bool TryCreateEventCenter<T>(out T center) where T : PMR_EventCenter, new()
        { center = CreateEventCenter<T>(); return center != null; }
        public bool RegisterEventCenter(PMR_EventCenter center)
            => entered && !exiting && eventCenterManager != null && eventCenterManager.Register(center);
        public bool DestroyEventCenter<T>() where T : PMR_EventCenter
            => eventCenterManager?.Destroy<T>() ?? false;

        /// <summary>只查询本场景实例 FrameworkKey 下的 Model，不初始化或创建。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <returns>匹配实例；归属不可用或目标不存在时返回 null。</returns>
        /// <remarks>不使用 Current 或 Unity 活动场景选择目标，不回退到 Global 或其他场景。</remarks>
        public T GetModel<T>() where T : class
        {
            return CanAccessModels()
                ? framework.ModelMgr.GetModel<T>(PMR_RegistrationScope.Scene, FrameworkKey)
                : null;
        }

        /// <summary>尝试查询本场景实例 FrameworkKey 下的 Model，不触发生命周期。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <param name="model">匹配实例；查询失败时为 null。</param>
        /// <returns>仅在本场景归属内找到目标时返回 true。</returns>
        public bool TryGetModel<T>(out T model) where T : class
        {
            if (CanAccessModels())
                return framework.ModelMgr.TryGetModel(PMR_RegistrationScope.Scene, FrameworkKey, out model);
            model = null;
            return false;
        }

        /// <summary>检查本场景归属是否已注册 Model，不触发生命周期。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <returns>存在匹配实例时返回 true。</returns>
        public bool HasModel<T>() where T : class
        {
            return TryGetModel(out T _);
        }

        /// <summary>显式初始化本场景归属中已存在的 Model。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <returns>目标完成同步初始化且仍受本场景管理时返回 true；缺失或初始化仍在进行时返回 false。</returns>
        /// <remarks>不创建、不跨域回退、不重复执行已完成的初始化。初始化异常原样传播。</remarks>
        public bool InitializeModel<T>() where T : class
        {
            if (!entered || framework == null || !framework.IsInitialized) return false;
            using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Scene, FrameworkKey, services))
                return framework.ModelMgr.InitializeModel<T>(PMR_RegistrationScope.Scene, FrameworkKey);
        }

        /// <summary>在本场景 FrameworkKey 下创建、托管并同步初始化一个 Model。</summary>
        /// <typeparam name="T">具有公开无参构造函数的 Model 类型。</typeparam>
        /// <returns>新实例；归属不可用或已有匹配实例时返回 null。</returns>
        /// <remarks>带注册特性的类型由框架创建，业务应直接查询。初始化异常原样传播。</remarks>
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

        /// <summary>尝试在本场景 FrameworkKey 下创建、托管并同步初始化一个 Model。</summary>
        /// <typeparam name="T">具有公开无参构造函数的 Model 类型。</typeparam>
        /// <param name="model">成功时为新实例，失败时为 null。</param>
        /// <returns>成功创建并托管时返回 true。</returns>
        /// <remarks>不返回已有实例，不跨域回退。初始化异常原样传播。</remarks>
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

        /// <summary>移除并释放本场景 FrameworkKey 下的 Model 及其全部类型映射。</summary>
        /// <typeparam name="T">目标 Model 的具体类型、基类或接口。</typeparam>
        /// <returns>找到并移除目标时返回 true；归属不可用或目标缺失时返回 false。</returns>
        /// <remarks>不影响 Global 或其他场景的同类型 Model。</remarks>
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
                framework.Scheduler.NotifySystemRegistered(system, registration);
            if (initializeSystemsOnEnter && !registeringSystems && !system.IsInitialized)
                framework.Scheduler.InitializeSystem(system, PMR_RegistrationScope.Scene);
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
            if (entered || entering || exiting || owner == null || !gameObject.scene.IsValid() || !gameObject.scene.isLoaded) return;

            entering = true;
            try
            {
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

                foreach (GameObject root in Scene.GetRootGameObjects())
                    foreach (PMR_BaseSystem system in root.GetComponentsInChildren<PMR_BaseSystem>(true))
                        PMR_Framework.RegisterDeclaredSystem(system);

                entered = true;
                eventCenterManager = new PMR_EventCenterMgr(PMR_RegistrationScope.Scene, FrameworkKey);
                using (PMR_RuntimeContext.Push(PMR_RegistrationScope.Scene, FrameworkKey, services))
                {
                    eventCenterManager.CreateRegistered();
                    owner.FlushPendingSceneModelRegistrations(this);
                    owner.ModelMgr.CreateRegisteredModels(PMR_RegistrationScope.Scene, FrameworkKey);
                    registeringSystems = true;
                    try
                    {
                        owner.FlushPendingSceneSystemRegistrations(this);
                    }
                    finally
                    {
                        registeringSystems = false;
                    }

                    if (initializeSystemsOnEnter)
                        foreach (ISystem system in systemManager.GetSystems(PMR_RegistrationScope.Scene, FrameworkKey))
                            owner.Scheduler.InitializeSystem(system, PMR_RegistrationScope.Scene);
                }
                Entered?.Invoke(this);
                PMR_FrameworkEventCenter.SceneRuntimeRegistered.Invoke(this);
                PMR_ColorDebug.Success(
                    "ScenesFramework 创建成功 场景=" + gameObject.scene.name +
                    " Key=" + FrameworkKey +
                    " System=" + ownedSystems.Count,
                    this);
            }
            catch (Exception error)
            {
                var errors = new PMR_LifecycleErrors();
                errors.Capture(() => ExitFromGlobalRuntime(false), "Scene '" + FrameworkKey + "' initialization rollback");
                errors.Rethrow(error, "Scene '" + FrameworkKey + "' initialization and rollback failed");
                throw;
            }
            finally { entering = false; }
        }

        /// <summary>退出本场景归属；即使释放钩子失败，也继续清理其余 System、Model 和服务。</summary>
        /// <exception cref="AggregateException">清理完成后统一报告释放失败及其原始异常。</exception>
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
            if (exiting || (!entered && !entering && ownedSystems.Count == 0 && services == null &&
                systemManager == null && createdSystemObjects.Count == 0)) return;
            exiting = true;
            bool notifyExit = entered;
            entered = false;
            var errors = new PMR_LifecycleErrors();
            try
            {
                if (notifyExit) errors.Capture(() => PMR_FrameworkEventCenter.SceneRuntimeDestroying.Invoke(this), "Scene destroying notification");
                if (systemManager != null) errors.Capture(() => systemManager.UnRegisterSceneSystems(FrameworkKey, true), "Scene '" + FrameworkKey + "' System cleanup");
                if (framework != null && framework.ModelMgr != null)
                    errors.Capture(() => framework.ModelMgr.ClearSceneModels(FrameworkKey), "Scene '" + FrameworkKey + "' Model cleanup");
                if (eventCenterManager != null) errors.Capture(eventCenterManager.Clear, "Scene '" + FrameworkKey + "' event center cleanup");
                foreach (GameObject host in createdSystemObjects)
                    if (host != null) errors.Capture(() => Destroy(host), "destroy framework-created Scene System object");
                if (services != null) errors.Capture(services.Clear, "clear Scene services");
            }
            finally
            {
                ownedSystems.Clear();
                createdSystemObjects.Clear();
                services = null;
                eventCenterManager = null;
                systemManager = null;
                ulong sceneHandle = GetSceneHandleId(gameObject.scene);
                if (runtimesByScene.TryGetValue(sceneHandle, out PMR_SceneRuntime runtime) && runtime == this)
                    runtimesByScene.Remove(sceneHandle);
                framework?.UnregisterSceneRuntime(this);
                exiting = false;
            }
            if (notifyExit) errors.Capture(() => Exited?.Invoke(this), "Scene exited notification");
            if (destroyGameObject && this != null) errors.Capture(() => Destroy(gameObject), "destroy Scene framework object");
            errors.ThrowIfAny("Scene '" + FrameworkKey + "' exit failed");
        }

        protected virtual void OnDestroy()
        {
            try { ExitFromGlobalRuntime(false); }
            catch (Exception error) { Debug.LogException(error, this); }
        }

        private bool CanAccessModels()
        {
            return framework != null && framework.ModelMgr != null && services != null;
        }

    }
}
