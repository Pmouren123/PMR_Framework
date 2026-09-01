using System;
using UnityEngine;

namespace PMR
{
    /// <summary>PlayerPrefs 存储: 轻量 K/V, 适合少量配置</summary>
    public class PMR_Storage_PlayerPrefs : IPMR_StorageProvider
    {
        /// <summary>键前缀 (防冲突)</summary>
        public string KeyPrefix { get; set; } = "PMR_";

        public PMR_Storage_PlayerPrefs(string keyPrefix = null)
        {
            if (!string.IsNullOrEmpty(keyPrefix))
                KeyPrefix = keyPrefix;
        }

        public void Save<T>(string key, T data)
        {
            try
            {
                PlayerPrefs.SetString(KeyPrefix + key, JsonUtility.ToJson(data));
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogError($"[PMR_Storage_Prefs] 写入失败 key={key}: {e.Message}");
            }
        }

        public bool Load<T>(string key, out T data)
        {
            data = default;
            var fullKey = KeyPrefix + key;
            if (!PlayerPrefs.HasKey(fullKey)) return false;

            try
            {
                data = JsonUtility.FromJson<T>(PlayerPrefs.GetString(fullKey));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PMR_Storage_Prefs] 读取失败 key={key}: {e.Message}");
                return false;
            }
        }

        public void Delete(string key) { PlayerPrefs.DeleteKey(KeyPrefix + key); PlayerPrefs.Save(); }
        public bool Exists(string key) => PlayerPrefs.HasKey(KeyPrefix + key);
        public void ClearAll() { PlayerPrefs.DeleteAll(); PlayerPrefs.Save(); }
    }
}
