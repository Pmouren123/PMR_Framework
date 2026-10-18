using System;
using System.Collections.Generic;

namespace PMR
{
    /// <summary>
    /// 池化信箱。外层按类型挂内部 FIFO 信箱；首次存入某类型时从对象池租用信箱，
    /// 该类型数据取空后信箱归还对象池并从外层移除，之后查询返回空。
    /// </summary>
    public class PMR_PooledMailbox
    {
        private readonly Dictionary<Type, IPooledBin> bins = new Dictionary<Type, IPooledBin>();
        private readonly Dictionary<Type, object> pools = new Dictionary<Type, object>();

        public int TypeCount => bins.Count;

        public void Put<T>(T item)
        {
            Rent<T>().Post(item);
        }

        public T Get<T>() where T : class
        {
            return TryGet(out T item) ? item : null;
        }

        public bool TryGet<T>(out T item)
        {
            if (!TryGetMailbox(out PMR_Mailbox<T> mailbox))
            {
                item = default;
                return false;
            }

            return mailbox.TryPeek(out item);
        }

        public T Take<T>() where T : class
        {
            return TryTake(out T item) ? item : null;
        }

        public bool TryTake<T>(out T item)
        {
            if (!TryGetMailbox(out PMR_Mailbox<T> mailbox))
            {
                item = default;
                return false;
            }

            if (!mailbox.TryReceive(out item))
                return false;

            if (mailbox.IsEmpty)
                Recycle<T>();

            return true;
        }

        public bool Has<T>()
        {
            return TryGetMailbox(out PMR_Mailbox<T> mailbox) && !mailbox.IsEmpty;
        }

        public int Count<T>()
        {
            return TryGetMailbox(out PMR_Mailbox<T> mailbox) ? mailbox.Count : 0;
        }

        public void Clear()
        {
            foreach (KeyValuePair<Type, IPooledBin> pair in bins)
                pair.Value.Recycle();
            bins.Clear();
        }

        private PMR_Mailbox<T> Rent<T>()
        {
            if (TryGetMailbox(out PMR_Mailbox<T> mailbox))
                return mailbox;

            PMR_ObjectPool<PMR_Mailbox<T>> pool = GetPool<T>();
            mailbox = pool.Get();
            bins[typeof(T)] = new PooledBin<T>(mailbox, pool);
            return mailbox;
        }

        private bool TryGetMailbox<T>(out PMR_Mailbox<T> mailbox)
        {
            if (bins.TryGetValue(typeof(T), out IPooledBin bin) && bin is PooledBin<T> typed)
            {
                mailbox = typed.Mailbox;
                return true;
            }

            mailbox = null;
            return false;
        }

        private void Recycle<T>()
        {
            if (!bins.TryGetValue(typeof(T), out IPooledBin bin))
                return;

            bins.Remove(typeof(T));
            bin.Recycle();
        }

        private PMR_ObjectPool<PMR_Mailbox<T>> GetPool<T>()
        {
            Type type = typeof(T);
            if (pools.TryGetValue(type, out object raw))
                return (PMR_ObjectPool<PMR_Mailbox<T>>)raw;

            var pool = new PMR_ObjectPool<PMR_Mailbox<T>>(
                () => new PMR_Mailbox<T>(),
                onReturn: mailbox => mailbox.Clear());
            pools[type] = pool;
            return pool;
        }

        private interface IPooledBin
        {
            void Recycle();
        }

        private sealed class PooledBin<T> : IPooledBin
        {
            public PooledBin(PMR_Mailbox<T> mailbox, PMR_ObjectPool<PMR_Mailbox<T>> pool)
            {
                Mailbox = mailbox;
                this.pool = pool;
            }

            public PMR_Mailbox<T> Mailbox { get; }
            private readonly PMR_ObjectPool<PMR_Mailbox<T>> pool;

            public void Recycle()
            {
                pool.Return(Mailbox);
            }
        }
    }
}
