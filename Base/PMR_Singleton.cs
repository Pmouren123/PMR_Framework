using System;

namespace PMR_Base
{
    /// <summary>
    /// 非 MonoBehaviour 的泛型单例基类。
    /// 使用反射调用私有构造函数，确保无法从外部直接 new 实例。
    /// </summary>
    /// <typeparam name="T">单例类型，必须为 class</typeparam>
    public class PMR_Singleton<T> where T : class
    {
        private static T _instance;
        private static readonly object _lock = new object();

        /// <summary>
        /// 获取单例实例（线程安全）。
        /// </summary>
        public static T Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                        {
                            // 使用反射创建实例，允许调用私有构造器
                            _instance = (T)Activator.CreateInstance(typeof(T), true);
                        }
                    }
                }
                return _instance;
            }
        }

        /// <summary>
        /// 释放当前实例（可选），并清理资源。
        /// </summary>
        public static void DestroyInstance()
        {
            lock (_lock)
            {
                if (_instance != null)
                {
                    // 若实例实现了 IDisposable，则调用 Dispose
                    if (_instance is IDisposable disposable)
                    {
                        disposable.Dispose();
                    }
                    _instance = null;
                }
            }
        }
    }
}