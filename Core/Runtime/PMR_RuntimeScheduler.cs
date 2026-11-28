using System;
using System.Collections;
using System.Collections.Generic;
using PMR_Model;
using PMR_System;
using UnityEngine;

namespace PMR
{
    /// <summary>由框架持有的 System / Model 调度器，统一执行生命周期与业务调度。</summary>
    /// <remarks>业务通过 MainFrameWork 或指定 ScenesFramework 调度；此对象仅公开异步初始化状态。</remarks>
    public sealed class PMR_RuntimeScheduler
    {
        private readonly List<DispatchEntry> updateSnapshot = new List<DispatchEntry>();
        private readonly List<DispatchEntry> lateUpdateSnapshot = new List<DispatchEntry>();
        private readonly List<DispatchEntry> fixedUpdateSnapshot = new List<DispatchEntry>();
        private int asyncVersion;

        internal PMR_RuntimeScheduler() { }

        /// <summary>框架当前是否正在执行异步 System 初始化批次。</summary>
        public bool IsAsyncInitializing { get; private set; }
        /// <summary>当前异步初始化批次的进度，范围为 0 到 1；取消后重置为 0。</summary>
        public float AsyncInitProgress { get; private set; }

        internal bool TryCall<TSystem>(PMR_SystemMgr manager, PMR_RegistrationScope scope,
            string sceneKey, PMR_ServiceContainer services, Action<TSystem> call) where TSystem : class, ISystem
        {
            if (call == null) throw new ArgumentNullException(nameof(call));
            using (PMR_RuntimeContext.Push(scope, sceneKey, services))
            {
                if (!TryResolveReadySystem(manager, scope, sceneKey, out TSystem system)) return false;
                call(system);
                return true;
            }
        }

        internal bool TryQuery<TSystem, TResult>(PMR_SystemMgr manager, PMR_RegistrationScope scope,
            string sceneKey, PMR_ServiceContainer services, Func<TSystem, TResult> query, out TResult result)
            where TSystem : class, ISystem
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            using (PMR_RuntimeContext.Push(scope, sceneKey, services))
            {
                if (!TryResolveReadySystem(manager, scope, sceneKey, out TSystem system))
                {
                    result = default;
                    return false;
                }
                result = query(system);
                return true;
            }
        }

        private static bool TryResolveReadySystem<TSystem>(PMR_SystemMgr manager, PMR_RegistrationScope scope,
            string sceneKey, out TSystem system) where TSystem : class, ISystem
        {
            if (!manager.TryGetSystem(scope, sceneKey, out system) ||
                !IsAlive(system) || !system.IsInitialized || !manager.IsRegistered(system)) return false;
            PMR_SystemRegistrationInfo registration = manager.GetRegistration(system);
            return registration.Scope == scope &&
                (scope != PMR_RegistrationScope.Scene || registration.SceneName == sceneKey);
        }

        internal void NotifySystemRegistered(PMR_BaseSystem system, PMR_SystemRegistrationInfo registration)
        {
            system.NotifyRegistered(registration);
        }

        internal void NotifySystemUnregistering(ISystem system, PMR_SystemRegistrationInfo registration)
        {
            if (system is PMR_BaseSystem baseSystem) baseSystem.NotifyUnregistering(registration);
        }

        internal void NotifySceneRuntimeDestroying(ISystem system)
        {
            if (system is PMR_BaseSystem baseSystem) baseSystem.NotifySceneRuntimeDestroying();
        }

        internal void InitializeSystem(ISystem system, PMR_RegistrationScope scope)
        {
            if (!IsAlive(system) || system.IsInitialized) return;
            if (system is PMR_BaseSystem baseSystem && baseSystem.IsInitializing)
            {
                Debug.LogWarning("[PMR_RuntimeScheduler] Circular System initialization: " +
                    PMR_BaseSystem.FormatInitializingCycle(baseSystem) + ". Returning the in-progress instance.");
                return;
            }
            if (system is IPMR_SystemLifecycle lifecycle)
                lifecycle.InitSystem(scope == PMR_RegistrationScope.Global);
        }

        internal bool InitializeSystem<TSystem>(PMR_SystemMgr manager, PMR_RegistrationScope scope,
            string sceneKey, PMR_ServiceContainer services) where TSystem : class, ISystem
        {
            using (PMR_RuntimeContext.Push(scope, sceneKey, services))
            {
                if (!manager.TryGetSystem(scope, sceneKey, out TSystem system)) return false;
                int version = manager.GetRegistrationVersion(system);
                InitializeSystem(system, scope);
                return IsAlive(system) && system.IsInitialized && manager.IsRegistered(system) &&
                    manager.GetRegistrationVersion(system) == version;
            }
        }

        internal void DisposeSystem(ISystem system)
        {
            // Destroyed Unity components still hold managed subscriptions and Command receipts.
            if (system is IPMR_SystemLifecycle lifecycle)
                lifecycle.DisposeSystem();
        }

        internal bool InitializeModel(object model)
        {
            if (model is PMR_BaseModel baseModel)
            {
                if (baseModel.IsInitialized) return true;
                if (baseModel.IsInitializing)
                {
                    Debug.LogWarning("[PMR_RuntimeScheduler] Circular Model initialization: " +
                        PMR_BaseModel.FormatInitializingCycle(baseModel) + ". Returning the in-progress instance.");
                    return false;
                }
            }
            if (model is IPMR_ModelLifecycle lifecycle) lifecycle.InitModel();
            return !(model is PMR_BaseModel initializedModel) || initializedModel.IsInitialized;
        }

        internal void DisposeModel(object model)
        {
            if (model is IPMR_ModelLifecycle lifecycle) lifecycle.DisposeModel();
            else if (model is IDisposable disposable) disposable.Dispose();
        }

        internal IEnumerator AsyncInitSystems(PMR_SystemMgr manager)
        {
            if (IsAsyncInitializing) yield break;
            int version = ++asyncVersion;
            IsAsyncInitializing = true;
            AsyncInitProgress = 0f;
            var snapshot = new List<DispatchEntry>();
            try
            {
                Capture(manager, snapshot);
                snapshot.RemoveAll(entry => !(entry.System is IAsyncInitSystem));
                for (int i = 0; i < snapshot.Count && version == asyncVersion; i++)
                {
                    ISystem system = snapshot[i].System;
                    if (!CanTick(manager, snapshot[i])) continue;
                    float baseProgress = (float)i / snapshot.Count;
                    yield return ((IAsyncInitSystem)system).OnAsyncInit(progress =>
                    {
                        if (version == asyncVersion)
                            AsyncInitProgress = baseProgress + Mathf.Clamp01(progress) / snapshot.Count;
                    });
                }
                if (version == asyncVersion) AsyncInitProgress = 1f;
            }
            finally
            {
                if (version == asyncVersion) IsAsyncInitializing = false;
            }
        }

        internal void CancelAsyncInitialization()
        {
            asyncVersion++;
            IsAsyncInitializing = false;
            AsyncInitProgress = 0f;
        }

        internal void UpdateSystems(PMR_SystemMgr manager)
        {
            Capture(manager, updateSnapshot);
            for (int i = 0; i < updateSnapshot.Count; i++)
                if (CanTick(manager, updateSnapshot[i]) && updateSnapshot[i].System is IUpdateSystem target)
                    target.OnSystemUpdate();
        }

        internal void LateUpdateSystems(PMR_SystemMgr manager)
        {
            Capture(manager, lateUpdateSnapshot);
            for (int i = 0; i < lateUpdateSnapshot.Count; i++)
                if (CanTick(manager, lateUpdateSnapshot[i]) && lateUpdateSnapshot[i].System is ILateUpdateSystem target)
                    target.OnSystemLateUpdate();
        }

        internal void FixedUpdateSystems(PMR_SystemMgr manager)
        {
            Capture(manager, fixedUpdateSnapshot);
            for (int i = 0; i < fixedUpdateSnapshot.Count; i++)
                if (CanTick(manager, fixedUpdateSnapshot[i]) && fixedUpdateSnapshot[i].System is IFixedUpdateSystem target)
                    target.OnSystemFixedUpdate();
        }

        private static bool CanTick(PMR_SystemMgr manager, DispatchEntry entry)
        {
            return IsAlive(entry.System) && entry.System.IsInitialized &&
                manager.GetRegistrationVersion(entry.System) == entry.Version;
        }

        private static void Capture(PMR_SystemMgr manager, List<DispatchEntry> snapshot)
        {
            manager.RemoveDestroyedSystems();
            snapshot.Clear();
            for (int i = 0; i < manager.Systems.Count; i++)
                snapshot.Add(new DispatchEntry(manager.Systems[i], manager.GetRegistrationVersion(manager.Systems[i])));
        }

        private readonly struct DispatchEntry
        {
            internal DispatchEntry(ISystem system, int version) { System = system; Version = version; }
            internal ISystem System { get; }
            internal int Version { get; }
        }

        internal static bool IsAlive(ISystem system)
        {
            return system != null && (!(system is UnityEngine.Object unityObject) || unityObject != null);
        }
    }
}
