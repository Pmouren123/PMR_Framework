using System.Collections.Generic;
using PMR_System;
using UnityEngine;

namespace PMR
{
    internal sealed class PMR_SystemMgr : System.IDisposable
    {
        private readonly List<ISystem> registeredSystems = new List<ISystem>(16);
        private readonly Dictionary<ISystem, PMR_SystemRegistrationInfo> registrationsBySystem =
            new Dictionary<ISystem, PMR_SystemRegistrationInfo>();
        private readonly Dictionary<SystemLookupKey, ISystem> lookupCache =
            new Dictionary<SystemLookupKey, ISystem>();
        private readonly Dictionary<ISystem, int> registrationVersions = new Dictionary<ISystem, int>();
        private int nextRegistrationVersion;
        private bool disposing;

        private readonly PMR_RuntimeScheduler scheduler;

        internal PMR_SystemMgr(PMR_RuntimeScheduler scheduler)
        {
            this.scheduler = scheduler ?? throw new System.ArgumentNullException(nameof(scheduler));
        }

        public IReadOnlyList<ISystem> Systems => registeredSystems;
        public int Count => registeredSystems.Count;

        public void Dispose()
        {
            if (disposing) return;
            disposing = true;
            scheduler.CancelAsyncInitialization();
            var errors = new PMR_LifecycleErrors();
            var snapshot = new List<ISystem>(registeredSystems);
            try
            {
                for (int i = snapshot.Count - 1; i >= 0; i--)
                {
                    ISystem system = snapshot[i];
                    errors.Capture(() => UnRegisterSystem(system), "unregister System " + system.GetType().FullName);
                }
            }
            finally
            {
                registeredSystems.Clear();
                registrationsBySystem.Clear();
                registrationVersions.Clear();
                lookupCache.Clear();
                disposing = false;
            }
            errors.ThrowIfAny("System repository disposal failed");
        }

        public void RegisterSystem(ISystem system)
        {
            RegisterSystem(system, PMR_RegistrationScope.Global, string.Empty);
        }

        public void RegisterSystem(ISystem system, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (system == null || disposing) return;

            var registration = new PMR_SystemRegistrationInfo(scope, NormalizeSceneName(scope, sceneName));
            registrationsBySystem[system] = registration;
            registrationVersions[system] = ++nextRegistrationVersion;
            if (system is PMR_BaseSystem baseSystem)
                baseSystem.BindRuntimeOwner(PMR_Framework.Instance, registration);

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

            PMR_SystemRegistrationInfo registration = GetRegistration(system);
            bool removed = registeredSystems.Remove(system);
            registrationsBySystem.Remove(system);
            registrationVersions.Remove(system);
            ClearLookupCache();
            if (removed)
            {
                var errors = new PMR_LifecycleErrors();
                errors.Capture(() => scheduler.NotifySystemUnregistering(system, registration), system.GetType().FullName + ".OnUnregisterSystem");
                errors.Capture(() => scheduler.DisposeSystem(system), system.GetType().FullName + " disposal");
                errors.Capture(() => PMR_FrameworkEventCenter.UnregisterSystem.Invoke(system), system.GetType().FullName + " unregister notification");
                errors.ThrowIfAny("System unregistration failed");
            }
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

            var errors = new PMR_LifecycleErrors();
            for (int i = 0; i < targets.Count; i++)
            {
                ISystem system = targets[i];
                if (notifySceneRuntimeDestroying)
                    errors.Capture(() => scheduler.NotifySceneRuntimeDestroying(system), system.GetType().FullName + ".OnSceneRuntimeDestroying");
                PMR_SystemRegistrationInfo current = GetRegistration(system);
                if (IsRegistered(system) && current.Scope == PMR_RegistrationScope.Scene &&
                    (string.IsNullOrEmpty(sceneName) || current.SceneName == sceneName))
                    errors.Capture(() => UnRegisterSystem(system), "unregister Scene System " + system.GetType().FullName);
            }
            errors.ThrowIfAny("Scene '" + sceneName + "' System cleanup failed");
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

        internal int GetRegistrationVersion(ISystem system)
        {
            return registrationVersions.TryGetValue(system, out int version) ? version : 0;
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

        public bool TryGetSystem<T>(PMR_RegistrationScope scope, string sceneName, out T system) where T : class, ISystem
        {
            System.Type queryType = typeof(T);
            var key = new SystemLookupKey(queryType, scope, NormalizeSceneName(scope, sceneName));

            if (lookupCache.TryGetValue(key, out ISystem cached))
            {
                if (cached is T typed && IsRegisteredInScope(cached, key.Scope, key.SceneName))
                {
                    system = typed;
                    return true;
                }

                lookupCache.Remove(key);
            }

            for (int i = 0; i < registeredSystems.Count; i++)
            {
                if (registeredSystems[i] is T target && IsRegisteredInScope(target, key.Scope, key.SceneName))
                {
                    system = target;
                    lookupCache[key] = target;
                    return true;
                }
            }

            system = null;
            return false;
        }

        public T GetSystem<T>(PMR_RegistrationScope scope = PMR_RegistrationScope.Global, string sceneName = null) where T : class, ISystem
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

        private bool IsRegisteredInScope(ISystem system, PMR_RegistrationScope scope, string sceneName)
        {
            if (system == null || !registrationsBySystem.TryGetValue(system, out PMR_SystemRegistrationInfo registration))
                return false;
            if (registration.Scope != scope) return false;
            return scope != PMR_RegistrationScope.Scene ||
                   (!string.IsNullOrEmpty(sceneName) && registration.SceneName == sceneName);
        }

        internal void RemoveDestroyedSystems()
        {
            PMR_LifecycleErrors errors = null;
            for (int i = registeredSystems.Count - 1; i >= 0; i--)
                if (!PMR_RuntimeScheduler.IsAlive(registeredSystems[i]))
                {
                    ISystem destroyed = registeredSystems[i];
                    if (errors == null) errors = new PMR_LifecycleErrors();
                    errors.Capture(() => UnRegisterSystem(destroyed), "destroyed System " + destroyed.GetType().FullName);
                    // Disposal callbacks may unregister other Systems in the same collection.
                    i = System.Math.Min(i, registeredSystems.Count);
                }
            errors?.ThrowIfAny("Destroyed System cleanup failed");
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
