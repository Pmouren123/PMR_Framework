using System.Collections.Generic;

namespace PMR_Model
{
    public abstract class PMR_BaseModel : IModel, IPMR_ModelLifecycle
    {
        private readonly Dictionary<string, object> dataStore = new Dictionary<string, object>();

        public bool IsInitialized { get; private set; }

        void IPMR_ModelLifecycle.InitModel()
        {
            if (IsInitialized) return;

            OnInitModel();
            IsInitialized = true;
        }

        void IPMR_ModelLifecycle.DisposeModel()
        {
            if (!IsInitialized) return;

            OnDisposeModel();
            dataStore.Clear();
            IsInitialized = false;
        }

        protected virtual void OnInitModel() { }
        protected virtual void OnDisposeModel() { }

        public int DataCount => dataStore.Count;

        public Dictionary<string, object>.KeyCollection DataKeys => dataStore.Keys;

        public void Set<T>(string key, T value)
        {
            if (string.IsNullOrEmpty(key)) return;
            dataStore[key] = value;
        }

        public T Get<T>(string key, T defaultValue = default)
        {
            if (TryGet(key, out T value)) return value;
            return defaultValue;
        }

        public bool TryGet<T>(string key, out T value)
        {
            if (dataStore.TryGetValue(key, out object obj) && obj is T typed)
            {
                value = typed;
                return true;
            }

            value = default;
            return false;
        }

        public bool Remove(string key)
        {
            return dataStore.Remove(key);
        }

        public bool Has(string key)
        {
            return dataStore.ContainsKey(key);
        }

        public void ClearData()
        {
            dataStore.Clear();
        }
    }
}
