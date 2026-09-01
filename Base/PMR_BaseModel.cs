using System.Collections.Generic;
using PMR;
using UnityEngine;

namespace PMR_Model
{
    public abstract class PMR_BaseModel : IModel, IPMR_ModelLifecycle
    {
        private readonly Dictionary<string, object> dataStore = new Dictionary<string, object>();

        public bool IsInitialized { get; private set; }

        /// <summary>存储键 (默认类型名)</summary>
        protected virtual string StorageKey => GetType().Name;

        void IPMR_ModelLifecycle.InitModel()
        {
            if (IsInitialized) return;

            OnInitModel();
            IsInitialized = true;
        }

        void IPMR_ModelLifecycle.DisposeModel()
        {
            if (!IsInitialized) return;

            OnDisposeModel();
            dataStore.Clear();
            IsInitialized = false;
        }

        protected virtual void OnInitModel() { }
        protected virtual void OnDisposeModel() { }

        #region 存储

        /// <summary>保存此 Model 到存储系统</summary>
        public void Save(StorageBackend backend = StorageBackend.Binary)
        {
            var storage = PMR_Framework.Resolve<IPMR_PersistenceService>();
            if (storage == null)
            {
                Debug.LogError($"[PMR_Model] Save 失败: PMR_StorageMgr 未启用");
                return;
            }
            storage.Save(StorageKey, this, backend);
        }

        /// <summary>从存储系统加载并覆盖此 Model 的数据</summary>
        /// <returns>是否加载成功</returns>
        public bool Load(StorageBackend backend = StorageBackend.Binary)
        {
            var storage = PMR_Framework.Resolve<IPMR_PersistenceService>();
            if (storage == null)
            {
                Debug.LogError($"[PMR_Model] Load 失败: PMR_StorageMgr 未启用");
                return false;
            }

            if (!storage.Load(StorageKey, out object loadedData, backend))
                return false;

            if (loadedData == null || loadedData.GetType() != GetType())
            {
                Debug.LogWarning($"[PMR_Model] Load 类型不匹配: 期望 {GetType().Name}");
                return false;
            }

            // 反射复制字段值
            if (!ApplyLoadedState(loadedData))
                return false;
            OnLoadComplete();
            return true;
        }

        /// <summary>加载完成后回调</summary>
        protected virtual void OnLoadComplete() { }

        protected virtual bool ApplyLoadedState(object source)
        {
            if (PMR_RuntimeRegistry.TryCopyModel(this, source))
                return true;

            try
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source), this);
                return true;
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning($"[PMR_Model] Failed to apply loaded state: {exception.Message}");
                return false;
            }
        }

        #endregion

        #region 数据仓库

        public int DataCount => dataStore.Count;

        public Dictionary<string, object>.KeyCollection DataKeys => dataStore.Keys;

        public void Set<T>(string key, T value)
        {
            if (string.IsNullOrEmpty(key)) return;
            dataStore[key] = value;
        }

        public T Get<T>(string key, T defaultValue = default)
        {
            if (TryGet(key, out T value)) return value;
            return defaultValue;
        }

        public bool TryGet<T>(string key, out T value)
        {
            if (dataStore.TryGetValue(key, out object obj) && obj is T typed)
            {
                value = typed;
                return true;
            }
            value = default;
            return false;
        }

        public bool Remove(string key)
        {
            return dataStore.Remove(key);
        }

        public bool Has(string key)
        {
            return dataStore.ContainsKey(key);
        }

        /// <summary>仅清空数据，不影响 Model 生命周期</summary>
        public void ClearData()
        {
            dataStore.Clear();
        }

        #endregion
    }
}
