using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PMR_Base;
using PMR_Model;
using UnityEngine;

namespace PMR
{
    public class PMR_ModelMgr : PMR_Singleton<PMR_ModelMgr>
    {
        private readonly Dictionary<Type, ModelEntry> modelsByType = new Dictionary<Type, ModelEntry>();
        private readonly Dictionary<object, ModelEntry> modelEntries =
            new Dictionary<object, ModelEntry>(ReferenceComparer.Instance);
        private readonly Dictionary<object, PMR_SystemRegistrationInfo> registrations =
            new Dictionary<object, PMR_SystemRegistrationInfo>(ReferenceComparer.Instance);

        /// <summary>子类型查询缓存，避免每次 TryGetModel 遍历全表 (key: 查询Type, value: 命中的ModelEntry)</summary>
        private readonly Dictionary<Type, ModelEntry> subTypeCache = new Dictionary<Type, ModelEntry>();

        /// <summary>防重入：构造器中注册时不触发 InitModel</summary>
        private int registerDepth;

        public int Count => modelsByType.Count;
        public int UniqueCount => modelEntries.Count;

        public bool ContainsModel<T>() where T : class
        {
            return TryGetModel(out T _);
        }

        public bool RegisterModel<T>(T model) where T : class
        {
            return RegisterModel(typeof(T), model);
        }

        public bool RegisterModel<TContract, TModel>(TModel model)
            where TContract : class
            where TModel : class, TContract
        {
            return RegisterModel(typeof(TContract), model);
        }

        public T RegisterModel<T>() where T : class
        {
            T model = CreateModel<T>();
            if (model != null)
            {
                RegisterModel(model);
            }

            return model;
        }

        public TModel RegisterModel<TContract, TModel>()
            where TContract : class
            where TModel : class, TContract
        {
            TModel model = CreateModel<TModel>();
            if (model != null)
            {
                RegisterModel<TContract, TModel>(model);
            }

            return model;
        }

        public bool RegisterModel(Type type, object model)
        {
            if (type == null)
            {
                Debug.LogWarning("[PMR_ModelMgr] Register model failed: type is null.");
                return false;
            }

            if (model == null)
            {
                Debug.LogWarning("[PMR_ModelMgr] Register model failed: model is null.");
                return false;
            }

            if (!type.IsInstanceOfType(model))
            {
                Debug.LogWarning(
                    $"[PMR_ModelMgr] Register model failed: '{model.GetType().Name}' does not implement '{type.Name}'.");
                return false;
            }

            if (modelsByType.TryGetValue(type, out ModelEntry oldEntry))
            {
                if (ReferenceEquals(oldEntry.Instance, model))
                {
                    registrations[model] = CurrentRegistration();
                    return false;
                }

                modelsByType.Remove(type);
                ReleaseEntry(oldEntry);
            }

            // 构造器中注册时仅登记，不触发 InitModel
            registerDepth++;
            ModelEntry entry = GetOrCreateEntry(model);
            entry.RefCount++;
            modelsByType[type] = entry;
            registrations[model] = CurrentRegistration();
            SubTypeCacheInvalidate(type);
            registerDepth--;

            // 非构造器路径直接初始化
            if (registerDepth == 0 && !entry.Initialized && entry.Instance is IModel lifecycle)
            {
                lifecycle.InitModel();
                entry.Initialized = true;
            }

            return true;
        }

        public T GetOrCreateModel<T>() where T : class
        {
            if (TryGetModel(out T model))
            {
                return model;
            }

            return RegisterModel<T>();
        }

        public bool TryGetModel<T>(out T model) where T : class
        {
            // 精确类型命中
            if (TryGetExactModel(typeof(T), out model))
            {
                EnsureInitialized(model);
                return true;
            }

            // 子类型缓存命中
            Type queryType = typeof(T);
            if (subTypeCache.TryGetValue(queryType, out ModelEntry cachedEntry))
            {
                if (cachedEntry.Instance is T typedModel)
                {
                    model = typedModel;
                    EnsureInitialized(model);
                    return true;
                }

                subTypeCache.Remove(queryType);
            }

            // 遍历子类型
            foreach (ModelEntry entry in modelsByType.Values)
            {
                if (entry.Instance is T typedModel)
                {
                    model = typedModel;
                    subTypeCache[queryType] = entry;
                    EnsureInitialized(model);
                    return true;
                }
            }

            model = null;
            return false;
        }

        public T GetModel<T>() where T : class
        {
            if (TryGetModel(out T model))
            {
                return model;
            }

            Debug.LogWarning($"[PMR_ModelMgr] Model '{typeof(T).Name}' is not registered.");
            return null;
        }

        public bool UnRegisterModel<T>() where T : class
        {
            return UnRegisterModel(typeof(T));
        }

        public bool UnRegisterModel(Type type)
        {
            if (type == null)
            {
                return false;
            }

            if (!modelsByType.TryGetValue(type, out ModelEntry entry))
            {
                return false;
            }

            modelsByType.Remove(type);
            SubTypeCacheInvalidate(type);
            ReleaseEntry(entry);
            return true;
        }

        public PMR_SystemRegistrationInfo GetRegistration(object model)
        {
            if (model != null && registrations.TryGetValue(model, out PMR_SystemRegistrationInfo info))
                return info;
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        public void ClearSceneModels(string sceneName)
        {
            var typesToRemove = new List<Type>();
            foreach (KeyValuePair<Type, ModelEntry> pair in modelsByType)
            {
                PMR_SystemRegistrationInfo registration = GetRegistration(pair.Value.Instance);
                if (registration.Scope == PMR_RegistrationScope.Scene &&
                    (string.IsNullOrEmpty(sceneName) || registration.SceneName == sceneName))
                {
                    typesToRemove.Add(pair.Key);
                }
            }

            for (int i = 0; i < typesToRemove.Count; i++)
                UnRegisterModel(typesToRemove[i]);
        }

        public void Clear()
        {
            foreach (ModelEntry entry in modelEntries.Values)
            {
                DisposeEntry(entry);
            }

            modelsByType.Clear();
            modelEntries.Clear();
            registrations.Clear();
            subTypeCache.Clear();
        }

        /// <summary>零分配枚举所有已注册 Model</summary>
        public IEnumerable<object> GetAllModels()
        {
            return modelEntries.Keys;
        }

        /// <summary>确保 Model 已完成初始化（懒 Initialization）</summary>
        private static void EnsureInitialized<T>(T model) where T : class
        {
            if (model is PMR_BaseModel baseModel && !baseModel.IsInitialized)
            {
                baseModel.InitModel();
            }
        }

        private bool TryGetExactModel<T>(Type type, out T model) where T : class
        {
            if (modelsByType.TryGetValue(type, out ModelEntry entry) && entry.Instance is T typedModel)
            {
                model = typedModel;
                return true;
            }

            model = null;
            return false;
        }

        private ModelEntry GetOrCreateEntry(object model)
        {
            if (modelEntries.TryGetValue(model, out ModelEntry entry))
            {
                return entry;
            }

            entry = new ModelEntry(model);
            modelEntries.Add(model, entry);
            return entry;
        }

        private void ReleaseEntry(ModelEntry entry)
        {
            entry.RefCount--;
            if (entry.RefCount > 0)
            {
                return;
            }

            DisposeEntry(entry);
            registrations.Remove(entry.Instance);
            modelEntries.Remove(entry.Instance);
        }

        private static PMR_SystemRegistrationInfo CurrentRegistration()
        {
            return new PMR_SystemRegistrationInfo(PMR_RuntimeContext.CurrentScope,
                PMR_RuntimeContext.CurrentScope == PMR_RegistrationScope.Scene
                    ? PMR_RuntimeContext.CurrentSceneName
                    : string.Empty);
        }

        private static void DisposeEntry(ModelEntry entry)
        {
            if (!entry.Initialized)
            {
                return;
            }

            if (entry.Instance is IModel lifecycle)
            {
                lifecycle.DisposeModel();
            }

            entry.Initialized = false;
            entry.RefCount = 0;
        }

        private void SubTypeCacheInvalidate(Type registeredType)
        {
            // 注册/注销时清除所有指向同类型或子类型的缓存
            var keysToRemove = new List<Type>();
            foreach (var kvp in subTypeCache)
            {
                if (kvp.Value.Instance.GetType() == registeredType || 
                    modelsByType.TryGetValue(registeredType, out ModelEntry entry) && kvp.Value == entry)
                {
                    keysToRemove.Add(kvp.Key);
                }
            }

            for (int i = 0; i < keysToRemove.Count; i++)
            {
                subTypeCache.Remove(keysToRemove[i]);
            }
        }

        private static T CreateModel<T>() where T : class
        {
            try
            {
                return (T)Activator.CreateInstance(typeof(T), true);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[PMR_ModelMgr] Create model '{typeof(T).Name}' failed: {exception.Message}");
                return null;
            }
        }

        private sealed class ModelEntry
        {
            public ModelEntry(object instance)
            {
                Instance = instance;
            }

            public object Instance { get; }
            public int RefCount { get; set; }
            public bool Initialized { get; set; }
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
