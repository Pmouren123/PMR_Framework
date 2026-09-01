using System;
using System.IO;
using UnityEngine;

namespace PMR
{
    /// <summary>JSON 文件存储: 自定义路径, 人类可读</summary>
    public class PMR_Storage_Json : IPMR_StorageProvider
    {
        private readonly string basePath;

        /// <param name="basePath">存储根目录 (默认 Application.persistentDataPath/PMR_Saves)</param>
        public PMR_Storage_Json(string basePath = null)
        {
            this.basePath = basePath ?? Path.Combine(Application.persistentDataPath, "PMR_Saves");
            if (!Directory.Exists(this.basePath))
                Directory.CreateDirectory(this.basePath);
        }

        public void Save<T>(string key, T data)
        {
            var path = GetPath(key);
            var dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            try
            {
                var json = JsonUtility.ToJson(data, true);
                File.WriteAllText(path, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[PMR_Storage_Json] 写入失败 key={key}: {e.Message}");
            }
        }

        public bool Load<T>(string key, out T data)
        {
            data = default;
            var path = GetPath(key);
            if (!File.Exists(path)) return false;

            try
            {
                data = JsonUtility.FromJson<T>(File.ReadAllText(path));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PMR_Storage_Json] 读取失败 key={key}: {e.Message}");
                return false;
            }
        }

        public void Delete(string key)
        {
            var path = GetPath(key);
            if (File.Exists(path))
            {
                try { File.Delete(path); } catch (Exception e) { Debug.LogError($"[PMR_Storage_Json] 删除失败: {e.Message}"); }
            }
        }

        public bool Exists(string key) => File.Exists(GetPath(key));

        public void ClearAll()
        {
            if (!Directory.Exists(basePath)) return;
            try
            {
                foreach (var f in Directory.GetFiles(basePath, "*.json", SearchOption.AllDirectories))
                {
                    try { File.Delete(f); } catch { }
                }
            }
            catch (Exception e) { Debug.LogError($"[PMR_Storage_Json] 清除失败: {e.Message}"); }
        }

        private string GetPath(string key) => Path.Combine(basePath, key + ".json");
    }
}
