using System;
using System.Collections.Generic;

namespace PMR
{
    /// <summary>泛型对象池 (纯C#对象复用, 减少GC)</summary>
    public class PMR_ObjectPool<T> where T : class
    {
        private readonly Stack<T> pool = new Stack<T>();
        private readonly Func<T> createFunc;
        private readonly Action<T> onGet;
        private readonly Action<T> onReturn;
        private readonly Action<T> onDestroy;
        private readonly int maxSize;

        /// <summary>当前池中可用对象数</summary>
        public int Count => pool.Count;

        /// <param name="createFunc">创建新实例的工厂方法</param>
        /// <param name="onGet">取出时的回调 (如重置状态)</param>
        /// <param name="onReturn">归还时的回调 (如清理引用)</param>
        /// <param name="onDestroy">超容量销毁时的回调</param>
        /// <param name="maxSize">最大容量, 0=不限制</param>
        public PMR_ObjectPool(Func<T> createFunc, Action<T> onGet = null, Action<T> onReturn = null,
            Action<T> onDestroy = null, int maxSize = 0)
        {
            this.createFunc = createFunc ?? throw new ArgumentNullException(nameof(createFunc));
            this.onGet = onGet;
            this.onReturn = onReturn;
            this.onDestroy = onDestroy;
            this.maxSize = maxSize;
        }

        /// <summary>从池中取出, 池空时自动创建</summary>
        public T Get()
        {
            T item;
            if (pool.Count > 0)
                item = pool.Pop();
            else
                item = createFunc();

            onGet?.Invoke(item);
            return item;
        }

        /// <summary>归还对象 (超 maxSize 时销毁)</summary>
        public void Return(T item)
        {
            if (item == null) return;

            onReturn?.Invoke(item);

            if (maxSize > 0 && pool.Count >= maxSize)
            {
                onDestroy?.Invoke(item);
                return;
            }

            pool.Push(item);
        }

        /// <summary>预创建指定数量的实例入池</summary>
        public void Prewarm(int count)
        {
            for (int i = 0; i < count; i++)
                pool.Push(createFunc());
        }

        /// <summary>清空池中所有对象</summary>
        public void Clear()
        {
            if (onDestroy != null)
            {
                while (pool.Count > 0)
                    onDestroy(pool.Pop());
            }
            else
            {
                pool.Clear();
            }
        }
    }
}
