using System.Collections.Generic;

namespace PMR
{
    /// <summary>LRU 缓存: 容量满时淘汰最久未访问的键</summary>
    public class PMR_LRUCache<TKey, TValue>
    {
        private readonly int capacity;
        private readonly Dictionary<TKey, LinkedListNode<Entry>> map;
        private readonly LinkedList<Entry> order; // 头 = 最近访问, 尾 = 最久未访问

        public int Count => map.Count;
        public int Capacity => capacity;

        public PMR_LRUCache(int capacity)
        {
            this.capacity = capacity > 0 ? capacity : 16;
            map = new Dictionary<TKey, LinkedListNode<Entry>>(this.capacity);
            order = new LinkedList<Entry>();
        }

        public bool TryGet(TKey key, out TValue value)
        {
            if (map.TryGetValue(key, out var node))
            {
                MoveToHead(node);
                value = node.Value.Value;
                return true;
            }

            value = default;
            return false;
        }

        public void Put(TKey key, TValue value)
        {
            if (map.TryGetValue(key, out var node))
            {
                var entry = node.Value;
                entry.Value = value;
                node.Value = entry;
                MoveToHead(node);
                return;
            }

            if (map.Count >= capacity)
            {
                var tail = order.Last;
                map.Remove(tail.Value.Key);
                order.RemoveLast();
            }

            var newEntry = new Entry { Key = key, Value = value };
            var newNode = order.AddFirst(newEntry);
            map[key] = newNode;
        }

        public bool Remove(TKey key)
        {
            if (map.TryGetValue(key, out var node))
            {
                order.Remove(node);
                map.Remove(key);
                return true;
            }
            return false;
        }

        public bool ContainsKey(TKey key) => map.ContainsKey(key);

        /// <summary>取任意一个 key (不改变访问顺序)</summary>
        public TKey TakeAnyKey()
        {
            foreach (var kv in map)
                return kv.Key;
            return default;
        }

        /// <summary>放入键值, 返回因满容量而被淘汰的 key(未淘汰则返回 default)</summary>
        public TKey PutAndGetEvicted(TKey key, TValue value)
        {
            if (map.TryGetValue(key, out var node))
            {
                var entry = node.Value;
                entry.Value = value;
                node.Value = entry;
                MoveToHead(node);
                return default;
            }

            TKey evicted = default;
            if (map.Count >= capacity)
            {
                var tail = order.Last;
                evicted = tail.Value.Key;
                map.Remove(evicted);
                order.RemoveLast();
            }

            var newEntry = new Entry { Key = key, Value = value };
            var newNode = order.AddFirst(newEntry);
            map[key] = newNode;
            return evicted;
        }

        public void Clear()
        {
            order.Clear();
            map.Clear();
        }

        private void MoveToHead(LinkedListNode<Entry> node)
        {
            order.Remove(node);
            order.AddFirst(node);
        }

        private struct Entry
        {
            public TKey Key;
            public TValue Value;
        }
    }
}
