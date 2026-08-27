using System;
using System.Collections.Generic;
using UnityEngine;

namespace PMR_Base
{
    internal static class PMR_MonoSingletonRuntime
    {
        private static readonly List<Action> Resetters = new List<Action>();

        internal static void Register(Action reset)
        {
            if (reset != null && !Resetters.Contains(reset))
                Resetters.Add(reset);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetAll()
        {
            for (int i = 0; i < Resetters.Count; i++)
                Resetters[i]();
        }
    }

    public class PMR_MonoSingleton<T> : MonoBehaviour where T : MonoBehaviour
    {
        private static T _instance;
        private static bool _isShuttingDown;

        static PMR_MonoSingleton()
        {
            PMR_MonoSingletonRuntime.Register(ResetStatics);
        }

        /// <summary>
        /// 子类重写此属性以控制是否跨场景（默认 true）。
        /// </summary>
        [SerializeField] protected bool IsDontDestroyOnLoad;

        public static T Instance
        {
            get
            {
                if (_isShuttingDown)
                    return null;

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

        public static bool TryGetExistingInstance(out T instance)
        {
            instance = _instance;
            return !_isShuttingDown && instance != null;
        }

        private static void ResetStatics()
        {
            _instance = null;
            _isShuttingDown = false;
        }

        protected virtual void Awake()
        {
            if (_instance == null)
            {
                _isShuttingDown = false;
                _instance = this as T;
                if (IsDontDestroyOnLoad)
                    DontDestroyOnLoad(gameObject);
            }
            else if (_instance != this)
            {
                Debug.Log(
                    $"[{typeof(T).Name}] 重复实例。保留：{DescribeLocation(_instance.gameObject)}；销毁：{DescribeLocation(gameObject)}。",
                    this);
                Destroy(gameObject);
                return; // 阻止子类 Awake 继续执行
            }
        }

        private static string DescribeLocation(GameObject target)
        {
            var scene = target.scene;
            string scenePath = string.IsNullOrEmpty(scene.path) ? "<runtime/unsaved>" : scene.path;
            return $"Scene='{scene.name}', Path='{scenePath}', GameObject='{target.name}'";
        }
        
        protected virtual void OnDestroy()
        {
            if (_instance == this)
            {
                _isShuttingDown = true;
                _instance = null;
            }
        }

        protected virtual void OnApplicationQuit()
        {
            _isShuttingDown = true;
        }
    }
}
