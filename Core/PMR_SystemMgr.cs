using System.Collections;
using System.Collections.Generic;
using PMR_System;
using UnityEngine;

namespace PMR
{
    public class PMR_SystemMgr : System.IDisposable
    {
        private readonly List<ISystem> systems = new List<ISystem>(16);
        private readonly Dictionary<ISystem, PMR_SystemRegistrationInfo> registrations =
            new Dictionary<ISystem, PMR_SystemRegistrationInfo>();
        private readonly Dictionary<SystemLookupKey, ISystem> subTypeCache =
            new Dictionary<SystemLookupKey, ISystem>();

        private bool isListening;
        private bool eventsEnabled;

        [System.Obsolete("Use PMR_Framework.SystemMgr. This compatibility property does not create a standalone singleton.")]
        public static PMR_SystemMgr Instance
        {
            get
            {
                return PMR_Framework.TryGetExistingInstance(out PMR_Framework framework) && framework != null
                    ? framework.SystemMgr
                    : null;
            }
        }

        public IReadOnlyList<ISystem> Systems => systems;
        public int Count => systems.Count;

        public bool IsAsyncInitializing { get; private set; }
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
            if (isListening && eventsEnabled)
            {
                PMR_FrameworkEventCenter.RegisterSystem.UnRegister(OnExternalRegister);
                PMR_FrameworkEventCenter.UnregisterSystem.UnRegister(OnExternalUnRegister);
            }

            isListening = false;

            for (int i = systems.Count - 1; i >= 0; i--)
                systems[i]?.DisposeSystem();

            systems.Clear();
            registrations.Clear();
            subTypeCache.Clear();
        }

        public void RegisterSystem(ISystem system)
        {
            RegisterSystem(system, PMR_RegistrationScope.Global, string.Empty);
        }

        public void RegisterSystem(ISystem system, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (system == null) return;

            bool hadRegistration = registrations.TryGetValue(system, out PMR_SystemRegistrationInfo previousRegistration);
            var registration = new PMR_SystemRegistrationInfo(scope, NormalizeSceneName(scope, sceneName));
            registrations[system] = registration;

            if (!systems.Contains(system))
            {
                int insertIndex = BinarySearchInsertIndex(system.Priority);
                systems.Insert(insertIndex, system);
            }

            if (hadRegistration)
                InvalidateCache(system.GetType(), previousRegistration);
            InvalidateCache(system.GetType(), registration);
        }

        public void UnRegisterSystem(ISystem system)
        {
            if (system == null) return;

            PMR_SystemRegistrationInfo registration = GetRegistration(system);
            if (systems.Remove(system))
                system.DisposeSystem();

            registrations.Remove(system);
            InvalidateCache(system.GetType(), registration);
        }

        public void UnRegisterSceneSystems(string sceneName, bool notifySceneRuntimeDestroying = true)
        {
            var targets = new List<ISystem>();
            for (int i = systems.Count - 1; i >= 0; i--)
            {
                ISystem system = systems[i];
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
            if (system != null && registrations.TryGetValue(system, out PMR_SystemRegistrationInfo info))
                return info;
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        public bool IsRegistered(ISystem system)
        {
            return system != null && registrations.ContainsKey(system);
        }

        public List<ISystem> GetSystems(PMR_RegistrationScope scope, string sceneName = null)
        {
            var result = new List<ISystem>();
            string normalizedSceneName = NormalizeSceneName(scope, sceneName);

            for (int i = 0; i < systems.Count; i++)
            {
                PMR_SystemRegistrationInfo registration = GetRegistration(systems[i]);
                if (registration.Scope != scope) continue;
                if (scope == PMR_RegistrationScope.Scene &&
                    !string.IsNullOrEmpty(normalizedSceneName) &&
                    registration.SceneName != normalizedSceneName) continue;

                result.Add(systems[i]);
            }

            return result;
        }

        public bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            return TryGetSystem(PMR_RegistrationScope.Global, string.Empty, out system);
        }

        public bool TryGetSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system)
            where T : class, ISystem
        {
            System.Type queryType = typeof(T);
            var key = new SystemLookupKey(queryType, scope, NormalizeSceneName(scope, sceneName));

            if (subTypeCache.TryGetValue(key, out ISystem cached))
            {
                if (cached is T typed && IsRegisteredInScope(cached, key.Scope, key.SceneName))
                {
                    EnsureInitialized(typed);
                    system = typed;
                    return true;
                }

                subTypeCache.Remove(key);
            }

            for (int i = 0; i < systems.Count; i++)
            {
                if (systems[i] is T target && IsRegisteredInScope(target, key.Scope, key.SceneName))
                {
                    EnsureInitialized(target);
                    system = target;
                    subTypeCache[key] = target;
                    return true;
                }
            }

            system = null;
            return false;
        }

        public T GetSystem<T>() where T : class, ISystem
        {
            return GetSystem<T>(PMR_RegistrationScope.Global, string.Empty);
        }

        public T GetSystem<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class, ISystem
        {
            if (TryGetSystem(scope, sceneName, out T system)) return system;

            Debug.LogWarning($"[PMR_SystemMgr] System '{typeof(T).Name}' is not registered in {DescribeScope(scope, sceneName)}.");
            return null;
        }

        public bool HasSystem(System.Type type)
        {
            return HasSystem(type, PMR_RegistrationScope.Global, string.Empty);
        }

        public bool HasSystem(System.Type type, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (type == null) return false;

            var key = new SystemLookupKey(type, scope, NormalizeSceneName(scope, sceneName));
            if (subTypeCache.TryGetValue(key, out ISystem cached) &&
                cached != null &&
                type.IsInstanceOfType(cached) &&
                IsRegisteredInScope(cached, key.Scope, key.SceneName))
            {
                return true;
            }

            for (int i = 0; i < systems.Count; i++)
            {
                if (type.IsInstanceOfType(systems[i]) && IsRegisteredInScope(systems[i], key.Scope, key.SceneName))
                {
                    subTypeCache[key] = systems[i];
                    return true;
                }
            }

            return false;
        }

        public bool HasSystem<T>() where T : class, ISystem
        {
            return HasSystem(typeof(T));
        }

        public bool HasSystem<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class, ISystem
        {
            return HasSystem(typeof(T), scope, sceneName);
        }

        public List<ISystem> GetAllSystems()
        {
            return new List<ISystem>(systems);
        }

        public void RegisterSceneSystems()
        {
            PMR_BaseSystem[] sceneSystems = UnityEngine.Object.FindObjectsOfType<PMR_BaseSystem>(true);
            for (int i = 0; i < sceneSystems.Length; i++)
            {
                PMR_BaseSystem system = sceneSystems[i];
                if (system == null) continue;

                if (PMR_FrameworkTagUtility.TryGetSystemScope(system.GetType(), out PMR_RegistrationScope taggedScope) &&
                    taggedScope == PMR_RegistrationScope.Global)
                {
                    RegisterSystem(system, PMR_RegistrationScope.Global, string.Empty);
                }
                else if (taggedScope == PMR_RegistrationScope.Scene || PMR_SceneRuntime.IsSceneManaged(system.gameObject.scene))
                {
                    RegisterSystem(system, PMR_RegistrationScope.Scene, system.gameObject.scene.name);
                }
                else
                {
                    RegisterSystem(system, PMR_RegistrationScope.Global, string.Empty);
                }
            }
        }

        public IEnumerator AsyncInitSystems(MonoBehaviour host)
        {
            IsAsyncInitializing = true;
            AsyncInitProgress = 0f;

            var asyncList = new List<IAsyncInitSystem>();
            for (int i = 0; i < systems.Count; i++)
                if (systems[i] is IAsyncInitSystem asyncSys) asyncList.Add(asyncSys);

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
                if (systems[i] is IUpdateSystem updatable) updatable.OnSystemUpdate();
        }

        public void LateUpdateSystems()
        {
            int count = systems.Count;
            for (int i = 0; i < count; i++)
                if (systems[i] is ILateUpdateSystem updatable) updatable.OnSystemLateUpdate();
        }

        public void FixedUpdateSystems()
        {
            int count = systems.Count;
            for (int i = 0; i < count; i++)
                if (systems[i] is IFixedUpdateSystem updatable) updatable.OnSystemFixedUpdate();
        }

        private bool IsRegisteredInScope(ISystem system, PMR_RegistrationScope scope, string sceneName)
        {
            if (system == null || !registrations.TryGetValue(system, out PMR_SystemRegistrationInfo registration))
                return false;
            if (registration.Scope != scope) return false;
            return scope != PMR_RegistrationScope.Scene ||
                   string.IsNullOrEmpty(sceneName) ||
                   registration.SceneName == sceneName;
        }

        private void EnsureInitialized<T>(T system) where T : class, ISystem
        {
            if (system.IsInitialized) return;

            PMR_SystemRegistrationInfo registration = GetRegistration(system);
            system.InitSystem(registration.Scope == PMR_RegistrationScope.Global);
        }

        private void OnExternalRegister(ISystem system)
        {
            if (system == null || IsRegistered(system)) return;

            PMR_SystemRegistrationInfo registration = ResolveDefaultRegistration(system);
            RegisterSystem(system, registration.Scope, registration.SceneName);
        }

        private void OnExternalUnRegister(ISystem system)
        {
            UnRegisterSystem(system);
        }

        private PMR_SystemRegistrationInfo ResolveDefaultRegistration(ISystem system)
        {
            if (PMR_FrameworkTagUtility.TryGetSystemScope(system.GetType(), out PMR_RegistrationScope taggedScope) &&
                taggedScope == PMR_RegistrationScope.Global)
            {
                return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
            }

            if (taggedScope == PMR_RegistrationScope.Scene && system is Component taggedComponent)
                return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Scene, taggedComponent.gameObject.scene.name);

            if (system is Component component && PMR_SceneRuntime.IsSceneManaged(component.gameObject.scene))
                return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Scene, component.gameObject.scene.name);

            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        private void InvalidateCache(System.Type systemType, PMR_SystemRegistrationInfo registration)
        {
            if (systemType == null)
            {
                subTypeCache.Clear();
                return;
            }

            var targets = new List<SystemLookupKey>();
            foreach (SystemLookupKey key in subTypeCache.Keys)
            {
                if (key.Scope != registration.Scope) continue;
                if (registration.Scope == PMR_RegistrationScope.Scene && key.SceneName != registration.SceneName) continue;
                if (key.QueryType.IsAssignableFrom(systemType) || systemType.IsAssignableFrom(key.QueryType))
                    targets.Add(key);
            }

            for (int i = 0; i < targets.Count; i++)
                subTypeCache.Remove(targets[i]);
        }

        private int BinarySearchInsertIndex(int priority)
        {
            int lo = 0;
            int hi = systems.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (systems[mid].Priority <= priority)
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
