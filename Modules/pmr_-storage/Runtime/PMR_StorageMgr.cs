using System;
using System.Collections.Generic;
using System.IO;
using PMR_System;
using UnityEngine;

namespace PMR
{
    public class PMR_StorageMgr : PMR_BaseSystem, IPMR_PersistenceService
    {
        [Header("PlayerPrefs Settings")]
        [SerializeField] private string prefsKeyPrefix = "PMR_";
        [SerializeField] private string storagePath;

        private IPMR_StorageProvider provider;
        private readonly Dictionary<StorageBackend, IPMR_StorageProvider> providerCache =
            new Dictionary<StorageBackend, IPMR_StorageProvider>();

        public IPMR_StorageProvider Provider => provider;
        public string ProviderName => provider?.GetType().Name ?? "Not Enabled";

        protected override void OnInitSystem()
        {
            // Configuration is now stored directly on the system component.
        }

        public void SwitchProvider(StorageBackend mode)
        {
            var basePath = GetStoragePath();
            provider = mode switch
            {
                StorageBackend.PlayerPrefs => new PMR_Storage_PlayerPrefs(prefsKeyPrefix),
                StorageBackend.Binary => new PMR_Storage_Binary(basePath),
                _ => new PMR_Storage_Json(basePath)
            };

            Debug.Log($"[PMR_Storage] Using provider: {ProviderName}");
        }

        public void SetProvider(IPMR_StorageProvider customProvider)
        {
            provider = customProvider ?? throw new ArgumentNullException(nameof(customProvider));
            Debug.Log($"[PMR_Storage] Switched to custom provider: {ProviderName}");
        }

        public void Save<T>(string key, T data)
        {
            EnsureProvider();
            provider.Save(key, data);
        }

        public void Save<T>(string key, T data, StorageBackend backend)
        {
            GetOrCreateProvider(backend).Save(key, data);
        }

        public bool Load<T>(string key, out T data)
        {
            EnsureProvider();
            return provider.Load(key, out data);
        }

        public bool Load<T>(string key, out T data, StorageBackend backend)
        {
            return GetOrCreateProvider(backend).Load(key, out data);
        }

        public T LoadOrDefault<T>(string key, T defaultValue = default)
        {
            if (Load(key, out T data))
                return data;
            return defaultValue;
        }

        public T LoadOrDefault<T>(string key, StorageBackend backend, T defaultValue = default)
        {
            if (Load(key, out T data, backend))
                return data;
            return defaultValue;
        }

        public void Delete(string key)
        {
            EnsureProvider();
            provider.Delete(key);
        }

        public void Delete(string key, StorageBackend backend)
        {
            GetOrCreateProvider(backend).Delete(key);
        }

        public bool Exists(string key)
        {
            EnsureProvider();
            return provider.Exists(key);
        }

        public bool Exists(string key, StorageBackend backend)
        {
            return GetOrCreateProvider(backend).Exists(key);
        }

        public void ClearAll()
        {
            EnsureProvider();
            provider.ClearAll();
        }

        private void EnsureProvider()
        {
            if (provider == null)
                throw new InvalidOperationException("[PMR_Storage] Storage is not enabled or initialized, check storage module setting");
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
            return string.IsNullOrWhiteSpace(storagePath)
                ? Path.Combine(Application.persistentDataPath, "PMR_Saves")
                : storagePath;
        }

        protected override void OnDisposeSystem()
        {
            provider = null;
            providerCache.Clear();
        }
    }
}
