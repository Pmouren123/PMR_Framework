using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    /// <summary>GameObject 对象池 (减少 Instantiate/Destroy 产生的 GC)</summary>
    public class PMR_GameObjectPool
    {
        private readonly GameObject prefab;
        private readonly Transform parent;
        private readonly Stack<GameObject> pool = new Stack<GameObject>();
        private int maxSize;

        /// <summary>当前池中可用对象数</summary>
        public int Count => pool.Count;

        /// <param name="prefab">预制体</param>
        /// <param name="parent">父节点, null=场景根</param>
        /// <param name="prewarmCount">预热数量</param>
        /// <param name="maxSize">最大容量, 0=不限制</param>
        public PMR_GameObjectPool(GameObject prefab, Transform parent = null, int prewarmCount = 0, int maxSize = 0)
        {
            this.prefab = prefab;
            this.parent = parent;
            this.maxSize = maxSize;

            if (prewarmCount > 0)
                Prewarm(prewarmCount);
        }

        /// <summary>从池中取出, 激活并返回</summary>
        public GameObject Get()
        {
            GameObject obj;
            if (pool.Count > 0)
            {
                obj = pool.Pop();
                obj.SetActive(true);
            }
            else
            {
                obj = Object.Instantiate(prefab, parent);
            }
            return obj;
        }

        /// <summary>从池中取出, 设置位置/旋转/父节点</summary>
        public GameObject Get(Vector3 position, Quaternion rotation, Transform newParent = null)
        {
            var obj = Get();
            var t = obj.transform;
            t.SetParent(newParent ?? parent);
            t.SetPositionAndRotation(position, rotation);
            return obj;
        }

        /// <summary>归还对象 (停用并压入池)</summary>
        public void Return(GameObject obj)
        {
            if (obj == null) return;

            obj.SetActive(false);
            obj.transform.SetParent(parent);

            if (maxSize > 0 && pool.Count >= maxSize)
            {
                Object.Destroy(obj);
                return;
            }

            pool.Push(obj);
        }

        /// <summary>预创建实例</summary>
        public void Prewarm(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var obj = Object.Instantiate(prefab, parent);
                obj.SetActive(false);
                pool.Push(obj);
            }
        }

        /// <summary>清空池, 销毁所有对象</summary>
        public void Clear()
        {
            while (pool.Count > 0)
                Object.Destroy(pool.Pop());
        }
    }

    /// <summary>组件对象池 (直接返回 Component, 无需 GetComponent)</summary>
    public class PMR_ComponentPool<T> where T : Component
    {
        private readonly T prefab;
        private readonly Transform parent;
        private readonly Stack<T> pool = new Stack<T>();
        private int maxSize;

        public int Count => pool.Count;

        public PMR_ComponentPool(T prefab, Transform parent = null, int prewarmCount = 0, int maxSize = 0)
        {
            this.prefab = prefab;
            this.parent = parent;
            this.maxSize = maxSize;

            if (prewarmCount > 0)
                Prewarm(prewarmCount);
        }

        public T Get()
        {
            T obj;
            if (pool.Count > 0)
            {
                obj = pool.Pop();
                obj.gameObject.SetActive(true);
            }
            else
            {
                obj = Object.Instantiate(prefab, parent);
            }
            return obj;
        }

        public T Get(Vector3 position, Quaternion rotation, Transform newParent = null)
        {
            var obj = Get();
            var t = obj.transform;
            t.SetParent(newParent ?? parent);
            t.SetPositionAndRotation(position, rotation);
            return obj;
        }

        public void Return(T obj)
        {
            if (obj == null) return;

            obj.gameObject.SetActive(false);
            obj.transform.SetParent(parent);

            if (maxSize > 0 && pool.Count >= maxSize)
            {
                Object.Destroy(obj.gameObject);
                return;
            }

            pool.Push(obj);
        }

        public void Prewarm(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var obj = Object.Instantiate(prefab, parent);
                obj.gameObject.SetActive(false);
                pool.Push(obj);
            }
        }

        public void Clear()
        {
            while (pool.Count > 0)
            {
                var obj = pool.Pop();
                if (obj != null) Object.Destroy(obj.gameObject);
            }
        }
    }
}
