using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PMR_Model;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// Framework-owned Model repository. Model instances are isolated by registration scope and scene.
    /// </summary>
    internal sealed class PMR_ModelMgr : IDisposable
    {
        private readonly Dictionary<ModelLookupKey, ModelEntry> modelsByContract =
            new Dictionary<ModelLookupKey, ModelEntry>();
        private readonly Dictionary<object, ModelEntry> entriesByInstance =
            new Dictionary<object, ModelEntry>(ReferenceComparer.Instance);
        private readonly Dictionary<ModelLookupKey, ModelEntry> subTypeCache =
            new Dictionary<ModelLookupKey, ModelEntry>();
        internal PMR_ModelMgr() { }

        public int Count => modelsByContract.Count;
        public int UniqueCount => entriesByInstance.Count;

        public bool HasModel<T>() where T : class
        {
            return HasModel<T>(PMR_RegistrationScope.Global);
        }

        public bool HasModel<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class
        {
            if (!TryNormalizeOwner(scope, sceneName, out string normalizedSceneName))
                return false;

            var key = new ModelLookupKey(typeof(T), scope, normalizedSceneName);
            if (modelsByContract.TryGetValue(key, out ModelEntry exactEntry) &&
                exactEntry.Instance is T)
                return true;

            foreach (KeyValuePair<ModelLookupKey, ModelEntry> pair in modelsByContract)
            {
                if (MatchesOwner(pair.Value.Registration, scope, normalizedSceneName) &&
                    pair.Value.Instance is T)
                    return true;
            }

            return false;
        }

        public T CreateModel<T>() where T : PMR_BaseModel, new()
        {
            return CreateModel<T>(PMR_RegistrationScope.Global);
        }

        public T CreateModel<T>(PMR_RegistrationScope scope, string sceneName = null)
            where T : PMR_BaseModel, new()
        {
            if (!TryNormalizeOwner(scope, sceneName, out string normalizedSceneName))
            {
                WarnMissingSceneName<T>("create");
                return null;
            }

            if (TryFindEntry<T>(scope, normalizedSceneName, out _))
            {
                Debug.LogError(
                    $"[PMR_ModelMgr] Model '{typeof(T).Name}' already exists in {DescribeOwner(scope, normalizedSceneName)}. " +
                    "Use GetModel/TryGetModel to access it.");
                return null;
            }

            T model = CreateModelInstance<T>();
            if (model == null)
                return null;

            return RegisterModel(typeof(T), model, scope, normalizedSceneName) ? model : null;
        }

        public bool TryCreateModel<T>(out T model) where T : PMR_BaseModel, new()
        {
            return TryCreateModel(PMR_RegistrationScope.Global, string.Empty, out model);
        }

        public bool TryCreateModel<T>(PMR_RegistrationScope scope, string sceneName, out T model)
            where T : PMR_BaseModel, new()
        {
            if (!TryNormalizeOwner(scope, sceneName, out string normalizedSceneName) ||
                TryFindEntry<T>(scope, normalizedSceneName, out _))
            {
                model = null;
                return false;
            }

            model = CreateModelInstance<T>();
            return model != null &&
                   RegisterModel(typeof(T), model, scope, normalizedSceneName);
        }

        public bool TryGetModel<T>(out T model) where T : class
        {
            return TryGetModel(out model, false);
        }

        public bool TryGetModel<T>(out T model, bool initializeIfNeeded) where T : class
        {
            return TryGetModel(PMR_RegistrationScope.Global, string.Empty, out model, initializeIfNeeded);
        }

        public bool TryGetModel<T>(PMR_RegistrationScope scope, string sceneName, out T model) where T : class
        {
            return TryGetModel(scope, sceneName, out model, false);
        }

        public bool TryGetModel<T>(PMR_RegistrationScope scope, string sceneName, out T model, bool initializeIfNeeded) where T : class
        {
            if (!TryNormalizeOwner(scope, sceneName, out string normalizedSceneName))
            {
                model = null;
                return false;
            }

            var queryKey = new ModelLookupKey(typeof(T), scope, normalizedSceneName);
            if (TryGetCached(queryKey, out model, initializeIfNeeded))
                return true;

            if (modelsByContract.TryGetValue(queryKey, out ModelEntry exactEntry) && exactEntry.Instance is T exact)
            {
                if (initializeIfNeeded) EnsureInitialized(exactEntry);
                model = exact;
                return true;
            }

            foreach (KeyValuePair<ModelLookupKey, ModelEntry> pair in modelsByContract)
            {
                if (!MatchesOwner(pair.Value.Registration, scope, normalizedSceneName))
                    continue;
                if (!(pair.Value.Instance is T typedModel))
                    continue;

                if (initializeIfNeeded) EnsureInitialized(pair.Value);
                subTypeCache[queryKey] = pair.Value;
                model = typedModel;
                return true;
            }

            model = null;
            return false;
        }

        public T GetModel<T>() where T : class
        {
            return GetModel<T>(false);
        }

        public T GetModel<T>(bool initializeIfNeeded) where T : class
        {
            return GetModel<T>(PMR_RegistrationScope.Global, initializeIfNeeded);
        }

        public T GetModel<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class
        {
            return GetModel<T>(scope, sceneName, false);
        }

        public T GetModel<T>(PMR_RegistrationScope scope, string sceneName, bool initializeIfNeeded) where T : class
        {
            if (TryGetModel(scope, sceneName, out T model, initializeIfNeeded))
                return model;

            Debug.LogWarning(
                $"[PMR_ModelMgr] Model '{typeof(T).Name}' is not managed in {DescribeOwner(scope, sceneName)}.");
            return null;
        }

        public T GetModel<T>(PMR_RegistrationScope scope, bool initializeIfNeeded) where T : class
        {
            return GetModel<T>(scope, null, initializeIfNeeded);
        }

        public bool DestroyModel<T>() where T : class
        {
            return DestroyModel<T>(PMR_RegistrationScope.Global);
        }

        public bool DestroyModel<T>(PMR_RegistrationScope scope, string sceneName = null) where T : class
        {
            if (!TryNormalizeOwner(scope, sceneName, out string normalizedSceneName))
                return false;

            if (!TryFindEntry<T>(scope, normalizedSceneName, out ModelEntry entry))
                return false;

            DestroyEntry(entry);
            return true;
        }

        public PMR_SystemRegistrationInfo GetRegistration(object model)
        {
            return model != null && entriesByInstance.TryGetValue(model, out ModelEntry entry)
                ? entry.Registration
                : new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        public void ClearSceneModels(string sceneName)
        {
            var targets = new HashSet<ModelEntry>();
            foreach (ModelEntry entry in entriesByInstance.Values)
            {
                if (entry.Registration.Scope != PMR_RegistrationScope.Scene)
                    continue;
                if (!string.IsNullOrEmpty(sceneName) && entry.Registration.SceneName != sceneName)
                    continue;
                targets.Add(entry);
            }

            foreach (ModelEntry entry in targets)
                DestroyEntry(entry);
        }

        public void Clear()
        {
            var entries = new List<ModelEntry>(entriesByInstance.Values);
            for (int i = 0; i < entries.Count; i++)
                DisposeEntry(entries[i]);

            modelsByContract.Clear();
            entriesByInstance.Clear();
            subTypeCache.Clear();
        }

        public void Dispose()
        {
            Clear();
        }

        public IEnumerable<object> GetAllModels()
        {
            return entriesByInstance.Keys;
        }

        internal void CreateRegisteredModels(PMR_RegistrationScope scope, string sceneName = null)
        {
            var pending = new List<ModelEntry>();
            var registrations = new List<PMR_RuntimeRegistry.ModelRegistration>(PMR_RuntimeRegistry.Models);
            foreach (PMR_RuntimeRegistry.ModelRegistration registration in registrations)
            {
                if (registration.Scope != scope ||
                    (scope == PMR_RegistrationScope.Scene &&
                     !string.IsNullOrEmpty(registration.SceneKey) && registration.SceneKey != sceneName))
                    continue;

                var key = new ModelLookupKey(registration.ModelType, scope,
                    scope == PMR_RegistrationScope.Scene ? sceneName : string.Empty);
                if (modelsByContract.ContainsKey(key))
                    continue;

                PMR_BaseModel model = registration.Factory();
                if (model != null && RegisterModel(registration.ModelType, model, scope, sceneName, false))
                    pending.Add(entriesByInstance[model]);
            }

            foreach (ModelEntry entry in pending)
                EnsureInitialized(entry);
        }

        internal bool RegisterModel(Type contractType, object model, PMR_RegistrationScope scope,
            string sceneName, bool initializeIfNeeded = true)
        {
            if (contractType == null)
                throw new ArgumentNullException(nameof(contractType));
            if (model == null)
                throw new ArgumentNullException(nameof(model));
            if (!TryNormalizeOwner(scope, sceneName, out string normalizedSceneName))
                return false;

            var key = new ModelLookupKey(contractType, scope, normalizedSceneName);
            if (modelsByContract.TryGetValue(key, out ModelEntry current))
            {
                if (ReferenceEquals(current.Instance, model))
                    return true;
                DestroyEntry(current);
            }

            if (entriesByInstance.TryGetValue(model, out ModelEntry existingEntry))
            {
                if (!SameOwner(existingEntry.Registration, scope, normalizedSceneName))
                {
                    Debug.LogWarning(
                        $"[PMR_ModelMgr] Model '{model.GetType().Name}' cannot be shared across Global and Scene owners.");
                    return false;
                }

                modelsByContract[key] = existingEntry;
                subTypeCache.Clear();
                return true;
            }

            var registration = new PMR_SystemRegistrationInfo(scope, normalizedSceneName);
            var entry = new ModelEntry(model, registration);
            entriesByInstance.Add(model, entry);
            modelsByContract.Add(key, entry);
            subTypeCache.Clear();
            if (initializeIfNeeded) EnsureInitialized(entry);
            return true;
        }

        private bool TryGetCached<T>(ModelLookupKey key, out T model, bool initializeIfNeeded) where T : class
        {
            if (subTypeCache.TryGetValue(key, out ModelEntry cached) &&
                entriesByInstance.ContainsKey(cached.Instance) &&
                MatchesOwner(cached.Registration, key.Scope, key.SceneName) &&
                cached.Instance is T typedModel)
            {
                if (initializeIfNeeded) EnsureInitialized(cached);
                model = typedModel;
                return true;
            }

            subTypeCache.Remove(key);
            model = null;
            return false;
        }

        private bool TryFindEntry<T>(PMR_RegistrationScope scope, string sceneName, out ModelEntry entry)
            where T : class
        {
            var key = new ModelLookupKey(typeof(T), scope, sceneName);
            if (modelsByContract.TryGetValue(key, out entry))
                return true;

            foreach (KeyValuePair<ModelLookupKey, ModelEntry> pair in modelsByContract)
            {
                if (!MatchesOwner(pair.Value.Registration, scope, sceneName))
                    continue;
                if (pair.Value.Instance is T)
                {
                    entry = pair.Value;
                    return true;
                }
            }

            entry = null;
            return false;
        }

        private void DestroyEntry(ModelEntry entry)
        {
            if (entry == null)
                return;

            var contracts = new List<ModelLookupKey>();
            foreach (KeyValuePair<ModelLookupKey, ModelEntry> pair in modelsByContract)
                if (ReferenceEquals(pair.Value, entry)) contracts.Add(pair.Key);

            for (int i = 0; i < contracts.Count; i++)
                modelsByContract.Remove(contracts[i]);

            entriesByInstance.Remove(entry.Instance);
            subTypeCache.Clear();
            DisposeEntry(entry);
        }

        private static void EnsureInitialized(ModelEntry entry)
        {
            if (entry == null || entry.Initialized)
                return;

            if (entry.Instance is PMR_BaseModel baseModel && baseModel.IsInitializing)
            {
                Debug.LogWarning(
                    "[PMR_ModelMgr] Circular Model initialization: " +
                    PMR_BaseModel.FormatInitializingCycle(baseModel) +
                    ". Returning the in-progress instance.");
                return;
            }

            if (entry.Instance is IPMR_ModelLifecycle lifecycle)
                lifecycle.InitModel();
            entry.Initialized = true;
        }

        private static void DisposeEntry(ModelEntry entry)
        {
            if (entry == null || !entry.Initialized)
                return;

            if (entry.Instance is IPMR_ModelLifecycle lifecycle)
                lifecycle.DisposeModel();
            else if (entry.Instance is IDisposable disposable)
                disposable.Dispose();

            entry.Initialized = false;
        }

        private static T CreateModelInstance<T>() where T : PMR_BaseModel, new()
        {
            if (PMR_RuntimeRegistry.TryCreateModel(out T registeredModel))
                return registeredModel;

            return new T();
        }

        private static bool TryNormalizeOwner(
            PMR_RegistrationScope scope,
            string sceneName,
            out string normalizedSceneName)
        {
            normalizedSceneName = scope == PMR_RegistrationScope.Scene ? sceneName ?? string.Empty : string.Empty;
            return scope != PMR_RegistrationScope.Scene || !string.IsNullOrEmpty(normalizedSceneName);
        }

        private static bool MatchesOwner(
            PMR_SystemRegistrationInfo registration,
            PMR_RegistrationScope scope,
            string sceneName)
        {
            return registration.Scope == scope &&
                   (scope != PMR_RegistrationScope.Scene || registration.SceneName == sceneName);
        }

        private static bool SameOwner(
            PMR_SystemRegistrationInfo registration,
            PMR_RegistrationScope scope,
            string sceneName)
        {
            return MatchesOwner(registration, scope, sceneName);
        }

        private static string DescribeOwner(PMR_RegistrationScope scope, string sceneName)
        {
            return scope == PMR_RegistrationScope.Scene
                ? $"Scene '{sceneName ?? string.Empty}'"
                : "Global";
        }

        private static void WarnMissingSceneName<T>(string operation)
        {
            Debug.LogWarning(
                $"[PMR_ModelMgr] Cannot {operation} Scene Model '{typeof(T).Name}' without a scene name.");
        }

        private sealed class ModelEntry
        {
            public ModelEntry(object instance, PMR_SystemRegistrationInfo registration)
            {
                Instance = instance;
                Registration = registration;
            }

            public object Instance { get; }
            public PMR_SystemRegistrationInfo Registration { get; }
            public bool Initialized { get; set; }
        }

        private readonly struct ModelLookupKey : IEquatable<ModelLookupKey>
        {
            public ModelLookupKey(Type contractType, PMR_RegistrationScope scope, string sceneName)
            {
                ContractType = contractType;
                Scope = scope;
                SceneName = scope == PMR_RegistrationScope.Scene ? sceneName ?? string.Empty : string.Empty;
            }

            public Type ContractType { get; }
            public PMR_RegistrationScope Scope { get; }
            public string SceneName { get; }

            public bool Equals(ModelLookupKey other)
            {
                return ContractType == other.ContractType && Scope == other.Scope && SceneName == other.SceneName;
            }

            public override bool Equals(object obj)
            {
                return obj is ModelLookupKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = ContractType != null ? ContractType.GetHashCode() : 0;
                    hash = (hash * 397) ^ (int)Scope;
                    hash = (hash * 397) ^ (SceneName != null ? SceneName.GetHashCode() : 0);
                    return hash;
                }
            }
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public new bool Equals(object left, object right)
            {
                return ReferenceEquals(left, right);
            }

            public int GetHashCode(object obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }
    }
}
