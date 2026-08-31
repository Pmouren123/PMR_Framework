namespace PMR
{
    public interface IPMR_PersistenceService
    {
        void Save<T>(string key, T data, StorageBackend backend);
        bool Load<T>(string key, out T data, StorageBackend backend);
    }
}
