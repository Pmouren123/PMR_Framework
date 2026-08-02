using System;
using System.Collections.Generic;
using System.IO;
using PMR_System;
using UnityEngine;

namespace PMR
{
    /// <summary>存储管理器: 统一 Save/Load/Delete 入口, 可切换后端</summary>
    public class PMR_StorageMgr : PMR_BaseSystem
    {
        [Header("PlayerPrefs 配置")]
        [Tooltip("键前缀, 防止与其他模块冲突")]
        [SerializeField] private string prefsKeyPrefix = "PMR_";

        private IPMR_StorageProvider provider;
        private readonly Dictionary<StorageBackend, IPMR_StorageProvider> providerCache = new Dictionary<StorageBackend, IPMR_StorageProvider>();
        private bool enabledInSetting;

        /// <summary>当前使用的存储后端</summary>
        public IPMR_StorageProvider Provider => provider;

        /// <summary>当前后端类型名</summary>
        public string ProviderName => provider?.GetType().Name ?? "未启用";

        protected override void OnInitSystem()
        {
            enabledInSetting = PMR_Framework.Instance.Setting.enableStorage;
            if (!enabledInSetting)
            {
                Debug.Log("[PMR_Storage] 未启用 (Setting.enableStorage=false)");
                return;
            }
        }

        /// <summary>切换后端</summary>
        public void SwitchProvider(StorageBackend mode)
        {
            var basePath = GetStoragePath();
            provider = mode switch
            {
                StorageBackend.PlayerPrefs => new PMR_Storage_PlayerPrefs(prefsKeyPrefix),
                StorageBackend.Binary => new PMR_Storage_Binary(basePath),
                _ => new PMR_Storage_Json(basePath)
            };

            Debug.Log($"[PMR_Storage] 使用后端: {ProviderName}");
        }

        /// <summary>设置自定义存储后端</summary>
        public void SetProvider(IPMR_StorageProvider customProvider)
        {
            provider = customProvider ?? throw new ArgumentNullException(nameof(customProvider));
            Debug.Log($"[PMR_Storage] 切换为自定义后端: {ProviderName}");
        }

        #region API

        /// <summary>保存 (使用当前全局后端)</summary>
        public void Save<T>(string key, T data)
        {
            EnsureProvider();
            provider.Save(key, data);
        }

        /// <summary>保存 (指定后端)</summary>
        public void Save<T>(string key, T data, StorageBackend backend)
        {
            GetOrCreateProvider(backend).Save(key, data);
        }

        /// <summary>读取 (使用当前全局后端)</summary>
        public bool Load<T>(string key, out T data)
        {
            EnsureProvider();
            return provider.Load(key, out data);
        }

        /// <summary>读取 (指定后端)</summary>
        public bool Load<T>(string key, out T data, StorageBackend backend)
        {
            return GetOrCreateProvider(backend).Load(key, out data);
        }

        /// <summary>读取 (带默认值, 使用全局后端)</summary>
        public T LoadOrDefault<T>(string key, T defaultValue = default)
        {
            if (Load(key, out T data))
                return data;
            return defaultValue;
        }

        /// <summary>读取 (带默认值, 指定后端)</summary>
        public T LoadOrDefault<T>(string key, StorageBackend backend, T defaultValue = default)
        {
            if (Load(key, out T data, backend))
                return data;
            return defaultValue;
        }

        /// <summary>删除</summary>
        public void Delete(string key)
        {
            EnsureProvider();
            provider.Delete(key);
        }

        /// <summary>删除 (指定后端)</summary>
        public void Delete(string key, StorageBackend backend)
        {
            GetOrCreateProvider(backend).Delete(key);
        }

        /// <summary>是否存在</summary>
        public bool Exists(string key)
        {
            EnsureProvider();
            return provider.Exists(key);
        }

        /// <summary>是否存在 (指定后端)</summary>
        public bool Exists(string key, StorageBackend backend)
        {
            return GetOrCreateProvider(backend).Exists(key);
        }

        /// <summary>清除所有数据</summary>
        public void ClearAll()
        {
            EnsureProvider();
            provider.ClearAll();
        }

        #endregion

        private void EnsureProvider()
        {
            if (provider == null)
                throw new InvalidOperationException("[PMR_Storage] 存储未启用或未初始化, 请检查 Setting.enableStorage");
        }

        private IPMR_StorageProvider GetOrCreateProvider(StorageBackend backend)
        {
            if (providerCache.TryGetValue(backend, out var cached))
                return cached;

            var basePath = GetStoragePath();
            var p = backend switch
            {
                StorageBackend.PlayerPrefs => (IPMR_StorageProvider)new PMR_Storage_PlayerPrefs(prefsKeyPrefix),
                StorageBackend.Binary => new PMR_Storage_Binary(basePath),
                _ => new PMR_Storage_Json(basePath)
            };

            providerCache[backend] = p;
            return p;
        }

        public string GetStoragePath()
        {
            var setting = PMR_Framework.Instance.Setting;
            return string.IsNullOrWhiteSpace(setting.storagePath)
                ? Path.Combine(Application.persistentDataPath, "PMR_Saves")
                : setting.storagePath;
        }

        protected override void OnDisposeSystem()
        {
            provider = null;
            providerCache.Clear();
        }
    }
}
