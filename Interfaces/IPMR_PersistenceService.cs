namespace PMR
{
    public interface IPMR_PersistenceService
    {
        void Save<T>(string key, T data, StorageBackend backend);
        bool Load<T>(string key, out T data, StorageBackend backend);
        void SaveModel<T>(T model, string key = null, StorageBackend backend = StorageBackend.Binary)
            where T : class, PMR_Model.IModel;
        bool LoadModel<T>(T model, string key = null, StorageBackend backend = StorageBackend.Binary)
            where T : class, PMR_Model.IModel;
    }
}
