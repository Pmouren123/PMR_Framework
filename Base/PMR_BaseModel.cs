using System.Collections.Generic;
using PMR;
using UnityEngine;

namespace PMR_Model
{
    public abstract class PMR_BaseModel : IModel, System.IDisposable
    {
        private readonly Dictionary<string, object> dataStore = new Dictionary<string, object>();

        public bool IsInitialized { get; private set; }

        /// <summary>存储键 (默认类型名)</summary>
        protected virtual string StorageKey => GetType().Name;

        protected PMR_BaseModel()
        {
            PMR_ModelMgr.Instance.RegisterModel(GetType(), this);
        }

        public void InitModel()
        {
            if (IsInitialized) return;

            OnInitModel();
            IsInitialized = true;
        }

        public void DisposeModel()
        {
            if (!IsInitialized) return;

            OnDisposeModel();
            dataStore.Clear();
            IsInitialized = false;
        }

        protected virtual void OnInitModel() { }
        protected virtual void OnDisposeModel() { }

        public void Dispose()
        {
            DisposeModel();
        }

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
            CopyFieldsFrom(loadedData);
            OnLoadComplete();
            return true;
        }

        /// <summary>加载完成后回调</summary>
        protected virtual void OnLoadComplete() { }

        private void CopyFieldsFrom(object source)
        {
            var type = GetType();
            var fields = type.GetFields(System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.DeclaredOnly);

            foreach (var f in fields)
            {
                try
                {
                    f.SetValue(this, f.GetValue(source));
                }
                catch { }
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
