using System.Collections.Generic;

namespace PMR
{
    public interface IMailbox<T>
    {
        int Count { get; }
        bool IsEmpty { get; }
        void Post(T item);
        bool TryPost(T item);
        bool TryReceive(out T item);
        bool TryPeek(out T item);
        void Clear();
    }

    /// <summary>
    /// FIFO 信箱。按投递顺序取出。capacity 为 0 时不限制条数；
    /// 有容量时 Post 会丢掉最旧的一条再放入，TryPost 在满员时失败。
    /// </summary>
    public class PMR_Mailbox<T> : IMailbox<T>
    {
        private readonly Queue<T> items;
        private readonly int capacity;

        public int Count => items.Count;
        public bool IsEmpty => items.Count == 0;
        public int Capacity => capacity;

        public PMR_Mailbox(int capacity = 0)
        {
            this.capacity = capacity > 0 ? capacity : 0;
            items = new Queue<T>(this.capacity > 0 ? this.capacity : 4);
        }

        public void Post(T item)
        {
            if (capacity > 0 && items.Count >= capacity)
                items.Dequeue();
            items.Enqueue(item);
        }

        public bool TryPost(T item)
        {
            if (capacity > 0 && items.Count >= capacity)
                return false;

            items.Enqueue(item);
            return true;
        }

        public bool TryReceive(out T item)
        {
            if (items.Count == 0)
            {
                item = default;
                return false;
            }

            item = items.Dequeue();
            return true;
        }

        public bool TryPeek(out T item)
        {
            if (items.Count == 0)
            {
                item = default;
                return false;
            }

            item = items.Peek();
            return true;
        }

        public int Drain(List<T> results)
        {
            if (results == null)
                return 0;

            int count = items.Count;
            while (items.Count > 0)
                results.Add(items.Dequeue());
            return count;
        }

        public void Clear()
        {
            items.Clear();
        }
    }
}
