using System;

namespace PMR
{
    /// <summary>存储后端接口</summary>
    public interface IPMR_StorageProvider
    {
        /// <summary>保存数据 (自动选择序列化方式)</summary>
        void Save<T>(string key, T data);

        /// <summary>读取数据</summary>
        /// <returns>成功返回 true</returns>
        bool Load<T>(string key, out T data);

        /// <summary>删除数据</summary>
        void Delete(string key);

        /// <summary>是否存在</summary>
        bool Exists(string key);

        /// <summary>删除所有数据</summary>
        void ClearAll();
    }
}
