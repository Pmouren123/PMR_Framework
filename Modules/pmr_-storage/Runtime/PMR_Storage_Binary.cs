using System;
using System.IO;
using System.Runtime.Serialization.Formatters.Binary;
using UnityEngine;

namespace PMR
{
    /// <summary>二进制文件存储: 使用 BinaryFormatter 序列化, 体积小, 不可读, 适合存档防篡改</summary>
    public class PMR_Storage_Binary : IPMR_StorageProvider
    {
        private readonly string basePath;

        /// <param name="basePath">存储根目录 (默认 Application.persistentDataPath/PMR_Saves)</param>
        public PMR_Storage_Binary(string basePath = null)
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
                using var stream = new FileStream(path, FileMode.Create);
#if UNITY_6000_6_OR_NEWER
#pragma warning disable UAC0023 // Binary provider keeps BinaryFormatter for existing .bin save compatibility.
#endif
                var formatter = new BinaryFormatter();
                formatter.Serialize(stream, data);
#if UNITY_6000_6_OR_NEWER
#pragma warning restore UAC0023
#endif
            }
            catch (Exception e)
            {
                Debug.LogError($"[PMR_Storage_Binary] 写入失败 key={key}: {e.Message}");
            }
        }

        public bool Load<T>(string key, out T data)
        {
            data = default;
            var path = GetPath(key);
            if (!File.Exists(path)) return false;

            try
            {
                using var stream = new FileStream(path, FileMode.Open);
#if UNITY_6000_6_OR_NEWER
#pragma warning disable UAC0023 // Binary provider keeps BinaryFormatter for existing .bin save compatibility.
#endif
                var formatter = new BinaryFormatter();
                data = (T)formatter.Deserialize(stream);
#if UNITY_6000_6_OR_NEWER
#pragma warning restore UAC0023
#endif
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PMR_Storage_Binary] 读取失败 key={key}: {e.Message}");
                return false;
            }
        }

        public void Delete(string key)
        {
            var path = GetPath(key);
            if (File.Exists(path))
            {
                try { File.Delete(path); } catch (Exception e) { Debug.LogError($"[PMR_Storage_Binary] 删除失败: {e.Message}"); }
            }
        }

        public bool Exists(string key) => File.Exists(GetPath(key));

        public void ClearAll()
        {
            if (!Directory.Exists(basePath)) return;
            try
            {
                foreach (var f in Directory.GetFiles(basePath, "*.bin", SearchOption.AllDirectories))
                {
                    try { File.Delete(f); } catch { }
                }
            }
            catch (Exception e) { Debug.LogError($"[PMR_Storage_Binary] 清除失败: {e.Message}"); }
        }

        private string GetPath(string key) => Path.Combine(basePath, key + ".bin");
    }
}
