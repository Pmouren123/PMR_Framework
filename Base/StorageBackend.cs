namespace PMR
{
    /// <summary>存储后端类型</summary>
    public enum StorageBackend
    {
        /// <summary>JSON 文件 (.json)</summary>
        Json,
        /// <summary>Unity PlayerPrefs</summary>
        PlayerPrefs,
        /// <summary>二进制文件 (.bin)</summary>
        Binary
    }
}
