using PMR_Model;
using UnityEngine;

namespace PMR
{
    /// <summary>Common contract for a capability attached to a Model.</summary>
    public interface IModelSkill
    {
        IModel Model { get; }
    }

    /// <summary>
    /// Decorates a Model with persistence operations. This class is a capability object,
    /// not a Model base class; it owns no provider and forwards calls to PMR Storage.
    /// </summary>
    public sealed class ModelStorageSkill : IModelSkill
    {
        public ModelStorageSkill(IModel model)
        {
            Model = model ?? throw new System.ArgumentNullException(nameof(model));
        }

        public IModel Model { get; }

        public bool Save(string key = null,
            StorageBackend backend = StorageBackend.Binary)
        {
            PMR_StorageSystem storage = MainFrameWork.GetSystem<PMR_StorageSystem>();
            if (storage == null)
            {
                Debug.LogWarning("[ModelStorageSkill] PMR_StorageSystem is not available.");
                return false;
            }

            storage.SaveModel(Model, key, backend);
            return true;
        }

        public bool Load(string key = null,
            StorageBackend backend = StorageBackend.Binary)
        {
            PMR_StorageSystem storage = MainFrameWork.GetSystem<PMR_StorageSystem>();
            if (storage == null)
            {
                Debug.LogWarning("[ModelStorageSkill] PMR_StorageSystem is not available.");
                return false;
            }

            return storage.LoadModel(Model, key, backend);
        }
    }
}
