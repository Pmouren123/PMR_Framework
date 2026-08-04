using UnityEngine;

namespace PMR_Base
{
    public class PMR_MonoSingleton<T> : MonoBehaviour where T : MonoBehaviour
    {
        private static T _instance;

        /// <summary>
        /// 子类重写此属性以控制是否跨场景（默认 true）。
        /// </summary>
        [SerializeField] protected bool IsDontDestroyOnLoad;

        public static T Instance
        {
            get
            {
                if (_instance == null)
                {
#if UNITY_2023_1_OR_NEWER
                    _instance = FindAnyObjectByType<T>();
#else
                    _instance = FindObjectOfType<T>();
#endif
                    if (_instance == null)
                    {
                        GameObject go = new GameObject(typeof(T).Name + "_Singleton");
                        _instance = go.AddComponent<T>();
                    }
                }
                return _instance;
            }
        }

        protected virtual void Awake()
        {
            if (_instance == null)
            {
                _instance = this as T;
                if (IsDontDestroyOnLoad)
                    DontDestroyOnLoad(gameObject);
            }
            else if (_instance != this)
            {
                Debug.LogWarning($"[{typeof(T).Name}] 重复实例，销毁多余的。");
                Destroy(gameObject);
                return; // 阻止子类 Awake 继续执行
            }
        }
        
        protected virtual void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }
    }
}