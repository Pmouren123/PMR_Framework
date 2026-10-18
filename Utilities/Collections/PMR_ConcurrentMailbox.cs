using System.Collections.Concurrent;
using System.Collections.Generic;

namespace PMR
{
    /// <summary>
    /// 线程安全 FIFO 信箱，内部使用 ConcurrentQueue。
    /// </summary>
    public class PMR_ConcurrentMailbox<T> : IMailbox<T>
    {
        private readonly ConcurrentQueue<T> items = new ConcurrentQueue<T>();

        public int Count => items.Count;
        public bool IsEmpty => items.IsEmpty;

        public void Post(T item)
        {
            items.Enqueue(item);
        }

        public bool TryPost(T item)
        {
            items.Enqueue(item);
            return true;
        }

        public bool TryReceive(out T item)
        {
            return items.TryDequeue(out item);
        }

        public bool TryPeek(out T item)
        {
            return items.TryPeek(out item);
        }

        public int Drain(List<T> results)
        {
            if (results == null)
                return 0;

            int count = 0;
            while (items.TryDequeue(out T item))
            {
                results.Add(item);
                count++;
            }

            return count;
        }

        public void Clear()
        {
            while (items.TryDequeue(out _))
            {
            }
        }
    }
}
