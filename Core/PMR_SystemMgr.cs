using System.Collections;
using System.Collections.Generic;
using PMR_Base;
using PMR_System;
using UnityEngine;

namespace PMR
{
    public class PMR_SystemMgr : PMR_Singleton<PMR_SystemMgr>, System.IDisposable
    {
        private readonly List<ISystem> systems = new List<ISystem>(16);
        private readonly Dictionary<System.Type, ISystem> subTypeCache = new Dictionary<System.Type, ISystem>();
        private readonly Dictionary<ISystem, PMR_SystemRegistrationInfo> registrations =
            new Dictionary<ISystem, PMR_SystemRegistrationInfo>();

        private bool isListening;
        private bool eventsEnabled;

        public IReadOnlyList<ISystem> Systems => systems;
        public int Count => systems.Count;

        /// <summary>Returns a snapshot filtered by ownership scope.</summary>
        public List<ISystem> GetSystems(PMR_RegistrationScope scope, string sceneName = null)
        {
            var result = new List<ISystem>();
            for (int i = 0; i < systems.Count; i++)
            {
                PMR_SystemRegistrationInfo registration = GetRegistration(systems[i]);
                if (registration.Scope != scope) continue;
                if (scope == PMR_RegistrationScope.Scene &&
                    !string.IsNullOrEmpty(sceneName) && registration.SceneName != sceneName) continue;
                result.Add(systems[i]);
            }
            return result;
        }

        /// <summary>是否有系统正在异步初始化</summary>
        public bool IsAsyncInitializing { get; private set; }

        /// <summary>异步初始化进度 (0~1)</summary>
        public float AsyncInitProgress { get; private set; }

        public void Initialize(bool enableEvents = true)
        {
            if (isListening) return;

            if (enableEvents)
            {
                PMR_FrameworkEventCenter.RegisterSystem.Register(OnExternalRegister);
                PMR_FrameworkEventCenter.UnregisterSystem.Register(OnExternalUnRegister);
            }

            eventsEnabled = enableEvents;
            isListening = true;
            RegisterSceneSystems();
        }

        public void Dispose()
        {
            if (!isListening)
            {
                systems.Clear();
                subTypeCache.Clear();
                registrations.Clear();
                return;
            }

            if (eventsEnabled)
            {
                PMR_FrameworkEventCenter.RegisterSystem.UnRegister(OnExternalRegister);
                PMR_FrameworkEventCenter.UnregisterSystem.UnRegister(OnExternalUnRegister);
            }

            isListening = false;

            for (int i = systems.Count - 1; i >= 0; i--)
            {
                systems[i].DisposeSystem();
            }

            systems.Clear();
            subTypeCache.Clear();
            registrations.Clear();
        }

        public void RegisterSystem(ISystem system)
        {
            RegisterSystem(system, PMR_RegistrationScope.Global);
        }

        public void RegisterSystem(ISystem system, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (system == null) return;
            registrations[system] = new PMR_SystemRegistrationInfo(scope,
                scope == PMR_RegistrationScope.Scene ? sceneName : string.Empty);
            if (systems.Contains(system)) return;

            int insertIndex = BinarySearchInsertIndex(system.Priority);
            systems.Insert(insertIndex, system);

            subTypeCache.Clear();
        }

        public void UnRegisterSystem(ISystem system)
        {
            if (system == null) return;

            if (systems.Remove(system))
            {
                system.DisposeSystem();
                subTypeCache.Clear();
            }
            registrations.Remove(system);
        }

        public PMR_SystemRegistrationInfo GetRegistration(ISystem system)
        {
            if (system != null && registrations.TryGetValue(system, out PMR_SystemRegistrationInfo info))
                return info;
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        public bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            // 子类型缓存命中
            System.Type queryType = typeof(T);
            if (subTypeCache.TryGetValue(queryType, out ISystem cached))
            {
                if (cached is T typed)
                {
                    EnsureInitialized(typed);
                    system = typed;
                    return true;
                }

                subTypeCache.Remove(queryType);
            }

            // 遍历查找子类型
            for (int i = 0; i < systems.Count; i++)
            {
                if (systems[i] is T target)
                {
                    EnsureInitialized(target);
                    system = target;
                    subTypeCache[queryType] = target;
                    return true;
                }
            }

            system = null;
            return false;
        }

        public T GetSystem<T>() where T : class, ISystem
        {
            if (TryGetSystem(out T system)) return system;

            Debug.LogWarning($"[PMR_SystemMgr] System '{typeof(T).Name}' 未注册.");
            return null;
        }

        /// <summary>检查指定类型的 System 是否已注册</summary>
        public bool HasSystem(System.Type type)
        {
            if (type == null) return false;
            if (subTypeCache.TryGetValue(type, out ISystem cached) && cached != null)
                return true;

            for (int i = 0; i < systems.Count; i++)
            {
                if (type.IsInstanceOfType(systems[i]))
                {
                    subTypeCache[type] = systems[i];
                    return true;
                }
            }

            return false;
        }

        /// <summary>检查指定类型的 System 是否已注册</summary>
        public bool HasSystem<T>() where T : class, ISystem
        {
            return HasSystem(typeof(T));
        }

        public List<ISystem> GetAllSystems()
        {
            return new List<ISystem>(systems);
        }

        public void RegisterSceneSystems()
        {
#if UNITY_2023_2_OR_NEWER
            PMR_BaseSystem[] sceneSystems = Object.FindObjectsByType<PMR_BaseSystem>();
#else
            PMR_BaseSystem[] sceneSystems = Object.FindObjectsOfType<PMR_BaseSystem>();
#endif
            for (int i = 0; i < sceneSystems.Length; i++)
            {
                PMR_BaseSystem system = sceneSystems[i];
                if (system == null) continue;
                if (PMR_SceneEntry.IsSceneManaged(system.gameObject.scene))
                    RegisterSystem(system, PMR_RegistrationScope.Scene, system.gameObject.scene.name);
                else
                    RegisterSystem(system, PMR_RegistrationScope.Global);
            }
        }

        /// <summary>异步初始化所有实现 IAsyncInitSystem 的系统 (协程)</summary>
        public IEnumerator AsyncInitSystems(MonoBehaviour host)
        {
            IsAsyncInitializing = true;
            AsyncInitProgress = 0f;

            var asyncList = new List<IAsyncInitSystem>();
            for (int i = 0; i < systems.Count; i++)
            {
                if (systems[i] is IAsyncInitSystem asyncSys)
                    asyncList.Add(asyncSys);
            }

            if (asyncList.Count == 0)
            {
                IsAsyncInitializing = false;
                AsyncInitProgress = 1f;
                yield break;
            }

            for (int i = 0; i < asyncList.Count; i++)
            {
                float baseProgress = (float)i / asyncList.Count;
                yield return host.StartCoroutine(asyncList[i].OnAsyncInit(progress =>
                {
                    AsyncInitProgress = baseProgress + progress / asyncList.Count;
                }));
            }

            IsAsyncInitializing = false;
            AsyncInitProgress = 1f;
        }

        public void UpdateSystems()
        {
            int count = systems.Count;
            for (int i = 0; i < count; i++)
            {
                if (systems[i] is IUpdateSystem updatable)
                    updatable.OnSystemUpdate();
            }
        }

        public void LateUpdateSystems()
        {
            int count = systems.Count;
            for (int i = 0; i < count; i++)
            {
                if (systems[i] is ILateUpdateSystem updatable)
                    updatable.OnSystemLateUpdate();
            }
        }

        public void FixedUpdateSystems()
        {
            int count = systems.Count;
            for (int i = 0; i < count; i++)
            {
                if (systems[i] is IFixedUpdateSystem updatable)
                    updatable.OnSystemFixedUpdate();
            }
        }

        private void EnsureInitialized<T>(T system) where T : class, ISystem
        {
            if (!system.IsInitialized)
            {
                if (system is PMR_BaseSystem baseSystem)
                {
                    PMR_SystemRegistrationInfo registration = GetRegistration(system);
                    baseSystem.InitSystem(registration.Scope != PMR_RegistrationScope.Scene);
                }
                else
                {
                    system.InitSystem();
                }
            }
        }

        private void OnExternalRegister(ISystem system)
        {
            PMR_SystemRegistrationInfo registration = GetRegistration(system);
            RegisterSystem(system, registration.Scope, registration.SceneName);
        }

        private void OnExternalUnRegister(ISystem system)
        {
            UnRegisterSystem(system);
        }

        private int BinarySearchInsertIndex(int priority)
        {
            int lo = 0;
            int hi = systems.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (systems[mid].Priority <= priority)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            return lo;
        }
    }
}
