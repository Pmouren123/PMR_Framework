using System;
using System.Collections.Generic;

namespace PMR
{
    /// <summary>
    /// 共享盒。按类型挂内部字典，用 id 精确存取。
    /// 首次 Put 某类型时从对象池租用字典；该类型取空后字典还池，之后按 id 查询返回空。
    /// </summary>
    public class PMR_ShareBox
    {
        private readonly Dictionary<Type, IShareBin> bins = new Dictionary<Type, IShareBin>();
        private readonly Dictionary<Type, object> pools = new Dictionary<Type, object>();

        public int TypeCount => bins.Count;

        public void Put<T>(string id, T item)
        {
            if (string.IsNullOrEmpty(id))
                return;

            Rent<T>()[id] = item;
        }

        public T Get<T>(string id) where T : class
        {
            return TryGet(id, out T item) ? item : null;
        }

        public bool TryGet<T>(string id, out T item)
        {
            if (string.IsNullOrEmpty(id) || !TryGetItems(out Dictionary<string, T> items) ||
                !items.TryGetValue(id, out item))
            {
                item = default;
                return false;
            }

            return true;
        }

        public T Take<T>(string id) where T : class
        {
            return TryTake(id, out T item) ? item : null;
        }

        public bool TryTake<T>(string id, out T item)
        {
            if (string.IsNullOrEmpty(id) || !TryGetItems(out Dictionary<string, T> items) ||
                !items.TryGetValue(id, out item))
            {
                item = default;
                return false;
            }

            items.Remove(id);
            if (items.Count == 0)
                Recycle<T>();
            return true;
        }

        public bool Has<T>(string id)
        {
            return !string.IsNullOrEmpty(id) &&
                   TryGetItems(out Dictionary<string, T> items) &&
                   items.ContainsKey(id);
        }

        public int Count<T>()
        {
            return TryGetItems(out Dictionary<string, T> items) ? items.Count : 0;
        }

        public void Clear()
        {
            foreach (KeyValuePair<Type, IShareBin> pair in bins)
                pair.Value.Recycle();
            bins.Clear();
        }

        private Dictionary<string, T> Rent<T>()
        {
            if (TryGetItems(out Dictionary<string, T> items))
                return items;

            PMR_ObjectPool<Dictionary<string, T>> pool = GetPool<T>();
            items = pool.Get();
            bins[typeof(T)] = new ShareBin<T>(items, pool);
            return items;
        }

        private bool TryGetItems<T>(out Dictionary<string, T> items)
        {
            if (bins.TryGetValue(typeof(T), out IShareBin bin) && bin is ShareBin<T> typed)
            {
                items = typed.Items;
                return true;
            }

            items = null;
            return false;
        }

        private void Recycle<T>()
        {
            if (!bins.TryGetValue(typeof(T), out IShareBin bin))
                return;

            bins.Remove(typeof(T));
            bin.Recycle();
        }

        private PMR_ObjectPool<Dictionary<string, T>> GetPool<T>()
        {
            Type type = typeof(T);
            if (pools.TryGetValue(type, out object raw))
                return (PMR_ObjectPool<Dictionary<string, T>>)raw;

            var pool = new PMR_ObjectPool<Dictionary<string, T>>(
                () => new Dictionary<string, T>(StringComparer.Ordinal),
                onReturn: items => items.Clear());
            pools[type] = pool;
            return pool;
        }

        private interface IShareBin
        {
            void Recycle();
        }

        private sealed class ShareBin<T> : IShareBin
        {
            public ShareBin(Dictionary<string, T> items, PMR_ObjectPool<Dictionary<string, T>> pool)
            {
                Items = items;
                this.pool = pool;
            }

            public Dictionary<string, T> Items { get; }
            private readonly PMR_ObjectPool<Dictionary<string, T>> pool;

            public void Recycle()
            {
                pool.Return(Items);
            }
        }
    }
}
