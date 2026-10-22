using System.Collections;
using System.Collections.Generic;
using PMR_System;
using UnityEngine;

namespace PMR
{
    public class PMR_SystemMgr : System.IDisposable
    {
        private readonly List<ISystem> registeredSystems = new List<ISystem>(16);
        private readonly Dictionary<ISystem, PMR_SystemRegistrationInfo> registrationsBySystem =
            new Dictionary<ISystem, PMR_SystemRegistrationInfo>();
        private readonly Dictionary<SystemLookupKey, ISystem> lookupCache =
            new Dictionary<SystemLookupKey, ISystem>();

        private bool isListening;
        private bool eventsEnabled;

        public IReadOnlyList<ISystem> Systems => registeredSystems;
        public int Count => registeredSystems.Count;

        public bool IsAsyncInitializing { get; private set; }
        public float AsyncInitProgress { get; private set; }

        public void Initialize(bool enableEvents = true)
        {
            if (isListening) return;

            if (enableEvents)
            {
                PMR_FrameworkEventCenter.RegisterSystem.Register(OnExternalRegister);
                PMR_FrameworkEventCenter.UnregisterSystem.Register(OnExternalUnregister);
            }

            eventsEnabled = enableEvents;
            isListening = true;
        }

        public void Dispose()
        {
            if (isListening && eventsEnabled)
            {
                PMR_FrameworkEventCenter.RegisterSystem.UnRegister(OnExternalRegister);
                PMR_FrameworkEventCenter.UnregisterSystem.UnRegister(OnExternalUnregister);
            }

            isListening = false;

            for (int i = registeredSystems.Count - 1; i >= 0; i--)
                registeredSystems[i]?.DisposeSystem();

            registeredSystems.Clear();
            registrationsBySystem.Clear();
            lookupCache.Clear();
        }

        public void RegisterSystem(ISystem system)
        {
            RegisterSystem(system, PMR_RegistrationScope.Global, string.Empty);
        }

        public void RegisterSystem(ISystem system, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (system == null) return;

            var registration = new PMR_SystemRegistrationInfo(scope, NormalizeSceneName(scope, sceneName));
            registrationsBySystem[system] = registration;

            if (!registeredSystems.Contains(system))
            {
                int insertIndex = FindInsertIndex(system.Priority);
                registeredSystems.Insert(insertIndex, system);
            }

            ClearLookupCache();
        }

        public void UnRegisterSystem(ISystem system)
        {
            if (system == null) return;

            if (registeredSystems.Remove(system))
                system.DisposeSystem();

            registrationsBySystem.Remove(system);
            ClearLookupCache();
        }

        public void UnRegisterSceneSystems(string sceneName, bool notifySceneRuntimeDestroying = true)
        {
            var targets = new List<ISystem>();
            for (int i = registeredSystems.Count - 1; i >= 0; i--)
            {
                ISystem system = registeredSystems[i];
                PMR_SystemRegistrationInfo registration = GetRegistration(system);
                if (registration.Scope == PMR_RegistrationScope.Scene &&
                    (string.IsNullOrEmpty(sceneName) || registration.SceneName == sceneName))
                {
                    targets.Add(system);
                }
            }

            for (int i = 0; i < targets.Count; i++)
            {
                if (notifySceneRuntimeDestroying && targets[i] is PMR_BaseSystem baseSystem)
                    baseSystem.NotifySceneRuntimeDestroying();
                UnRegisterSystem(targets[i]);
            }
        }

        public PMR_SystemRegistrationInfo GetRegistration(ISystem system)
        {
            if (system != null && registrationsBySystem.TryGetValue(system, out PMR_SystemRegistrationInfo info))
                return info;
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        public bool IsRegistered(ISystem system)
        {
            return system != null && registrationsBySystem.ContainsKey(system);
        }

        public List<ISystem> GetSystems(PMR_RegistrationScope scope, string sceneName = null)
        {
            var result = new List<ISystem>();
            string normalizedSceneName = NormalizeSceneName(scope, sceneName);

            for (int i = 0; i < registeredSystems.Count; i++)
            {
                PMR_SystemRegistrationInfo registration = GetRegistration(registeredSystems[i]);
                if (registration.Scope != scope) continue;
                if (scope == PMR_RegistrationScope.Scene &&
                    !string.IsNullOrEmpty(normalizedSceneName) &&
                    registration.SceneName != normalizedSceneName) continue;

                result.Add(registeredSystems[i]);
            }

            return result;
        }

        public bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            return TryGetSystem(out system, false);
        }

        public bool TryGetSystem<T>(out T system, bool initializeIfNeeded) where T : class, ISystem
        {
            return TryGetSystem(PMR_RegistrationScope.Global, string.Empty, out system, initializeIfNeeded);
        }

        public bool TryGetSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system)
            where T : class, ISystem
        {
            return TryGetSystem(scope, sceneName, out system, false);
        }

        public bool TryGetSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system, bool initializeIfNeeded) where T : class, ISystem
        {
            System.Type queryType = typeof(T);
            var key = new SystemLookupKey(queryType, scope, NormalizeSceneName(scope, sceneName));

            if (lookupCache.TryGetValue(key, out ISystem cached))
            {
                if (cached is T typed && IsRegisteredInScope(cached, key.Scope, key.SceneName))
                {
                    if (initializeIfNeeded) EnsureSystemInitialized(typed);
                    system = typed;
                    return true;
                }

                lookupCache.Remove(key);
            }

            for (int i = 0; i < registeredSystems.Count; i++)
            {
                if (registeredSystems[i] is T target && IsRegisteredInScope(target, key.Scope, key.SceneName))
                {
                    if (initializeIfNeeded) EnsureSystemInitialized(target);
                    system = target;
                    lookupCache[key] = target;
                    return true;
                }
            }

            system = null;
            return false;
        }

        public T GetSystem<T>() where T : class, ISystem
        {
            return GetSystem<T>(false);
        }

        public T GetSystem<T>(bool initializeIfNeeded) where T : class, ISystem
        {
            return GetSystem<T>(PMR_RegistrationScope.Global, string.Empty, initializeIfNeeded);
        }

        public T GetSystem<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class, ISystem
        {
            return GetSystem<T>(scope, sceneName, false);
        }

        public T GetSystem<T>(PMR_RegistrationScope scope, string sceneName, bool initializeIfNeeded) where T : class, ISystem
        {
            if (TryGetSystem(scope, sceneName, out T system, initializeIfNeeded)) return system;

            Debug.LogWarning($"[PMR_SystemMgr] System '{typeof(T).Name}' is not registered in {DescribeScope(scope, sceneName)}.");
            return null;
        }

        public T GetSystem<T>(PMR_RegistrationScope scope, bool initializeIfNeeded) where T : class, ISystem
        {
            return GetSystem<T>(scope, null, initializeIfNeeded);
        }

        public bool HasSystem(System.Type type)
        {
            return HasSystem(type, PMR_RegistrationScope.Global, string.Empty);
        }

        public bool HasSystem(System.Type type, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (type == null) return false;

            var key = new SystemLookupKey(type, scope, NormalizeSceneName(scope, sceneName));
            if (lookupCache.TryGetValue(key, out ISystem cached) &&
                cached != null &&
                cached.GetType() == type &&
                IsRegisteredInScope(cached, key.Scope, key.SceneName))
            {
                return true;
            }

            for (int i = 0; i < registeredSystems.Count; i++)
            {
                if (registeredSystems[i] != null && registeredSystems[i].GetType() == type &&
                    IsRegisteredInScope(registeredSystems[i], key.Scope, key.SceneName))
                {
                    lookupCache[key] = registeredSystems[i];
                    return true;
                }
            }

            return false;
        }

        public bool HasSystem<T>() where T : class, ISystem
        {
            return HasSystem<T>(PMR_RegistrationScope.Global, string.Empty);
        }

        public bool HasSystem<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class, ISystem
        {
            var key = new SystemLookupKey(typeof(T), scope, NormalizeSceneName(scope, sceneName));
            if (lookupCache.TryGetValue(key, out ISystem cached) &&
                cached is T &&
                IsRegisteredInScope(cached, key.Scope, key.SceneName))
                return true;

            for (int i = 0; i < registeredSystems.Count; i++)
            {
                if (registeredSystems[i] is T target && IsRegisteredInScope(target, key.Scope, key.SceneName))
                {
                    lookupCache[key] = target;
                    return true;
                }
            }

            return false;
        }

        public List<ISystem> GetAllSystems()
        {
            return new List<ISystem>(registeredSystems);
        }

        public IEnumerator AsyncInitSystems(MonoBehaviour host)
        {
            IsAsyncInitializing = true;
            AsyncInitProgress = 0f;

            var asyncList = new List<IAsyncInitSystem>();
            for (int i = 0; i < registeredSystems.Count; i++)
                if (registeredSystems[i] is IAsyncInitSystem asyncSystem) asyncList.Add(asyncSystem);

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
            int count = registeredSystems.Count;
            for (int i = 0; i < count; i++)
                if (registeredSystems[i] is IUpdateSystem updatable) updatable.OnSystemUpdate();
        }

        public void LateUpdateSystems()
        {
            int count = registeredSystems.Count;
            for (int i = 0; i < count; i++)
                if (registeredSystems[i] is ILateUpdateSystem updatable) updatable.OnSystemLateUpdate();
        }

        public void FixedUpdateSystems()
        {
            int count = registeredSystems.Count;
            for (int i = 0; i < count; i++)
                if (registeredSystems[i] is IFixedUpdateSystem updatable) updatable.OnSystemFixedUpdate();
        }

        private bool IsRegisteredInScope(ISystem system, PMR_RegistrationScope scope, string sceneName)
        {
            if (system == null || !registrationsBySystem.TryGetValue(system, out PMR_SystemRegistrationInfo registration))
                return false;
            if (registration.Scope != scope) return false;
            return scope != PMR_RegistrationScope.Scene ||
                   (!string.IsNullOrEmpty(sceneName) && registration.SceneName == sceneName);
        }

        private void EnsureSystemInitialized<T>(T system) where T : class, ISystem
        {
            if (system == null || system.IsInitialized) return;

            if (system is PMR_BaseSystem baseSystem && baseSystem.IsInitializing)
            {
                Debug.LogWarning(
                    "[PMR_SystemMgr] Circular System initialization: " +
                    PMR_BaseSystem.FormatInitializingCycle(baseSystem) +
                    ". Returning the in-progress instance.");
                return;
            }

            PMR_SystemRegistrationInfo registration = GetRegistration(system);
            system.InitSystem(registration.Scope == PMR_RegistrationScope.Global);
        }

        private void OnExternalRegister(ISystem system)
        {
            if (system == null || IsRegistered(system)) return;

            RegisterSystem(system, PMR_RegistrationScope.Global, string.Empty);
        }

        private void OnExternalUnregister(ISystem system)
        {
            UnRegisterSystem(system);
        }

        private void ClearLookupCache()
        {
            lookupCache.Clear();
        }

        private int FindInsertIndex(int priority)
        {
            int lo = 0;
            int hi = registeredSystems.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (registeredSystems[mid].Priority <= priority)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo;
        }

        private static string NormalizeSceneName(PMR_RegistrationScope scope, string sceneName)
        {
            return scope == PMR_RegistrationScope.Scene ? sceneName ?? string.Empty : string.Empty;
        }

        private static string DescribeScope(PMR_RegistrationScope scope, string sceneName)
        {
            return scope == PMR_RegistrationScope.Scene
                ? "Scene '" + NormalizeSceneName(scope, sceneName) + "'"
                : "Global";
        }

        private readonly struct SystemLookupKey
        {
            public SystemLookupKey(System.Type queryType, PMR_RegistrationScope scope, string sceneName)
            {
                QueryType = queryType;
                Scope = scope;
                SceneName = NormalizeSceneName(scope, sceneName);
            }

            public System.Type QueryType { get; }
            public PMR_RegistrationScope Scope { get; }
            public string SceneName { get; }
        }
    }
}
