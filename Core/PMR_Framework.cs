using System.Collections;
using PMR_Base;
using PMR_System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PMR
{
    public class PMR_Framework : PMR_MonoSingleton<PMR_Framework>
    {
        [SerializeField] private PMR_Setting setting;
        private PMR_ModelMgr modelMgr;
        private PMR_SystemMgr systemMgr;
        private bool initialized;

        public PMR_ModelMgr ModelMgr => modelMgr;
        public PMR_SystemMgr SystemMgr => systemMgr;
        public PMR_Setting Setting => setting;
        public bool IsInitialized => initialized;

        #region 场景生命周期事件

        /// <summary>场景加载前触发</summary>
        public static event System.Action<Scene, LoadSceneMode> OnBeforeSceneLoad;

        /// <summary>场景加载完成后触发</summary>
        public static event System.Action<Scene, LoadSceneMode> OnAfterSceneLoad;

        /// <summary>场景卸载前触发</summary>
        public static event System.Action<Scene> OnBeforeSceneUnload;

        /// <summary>场景卸载后触发</summary>
        public static event System.Action<Scene> OnAfterSceneUnload;

        #endregion

        protected override void Awake()
        {
            base.Awake();

            // 重复实例已被 base.Awake() 销毁，跳过后续初始化
            if (Instance != this) return;

            DontDestroyOnLoad(gameObject);

            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;

            if (setting == null)
            {
                Debug.LogWarning("[PMR_Framework] 未配置 Setting，跳过初始化。");
                return;
            }
            Initialize();
        }

        private void Initialize()
        {
            if (initialized) return;

            if (setting.enableModelMgr)
                modelMgr = PMR_ModelMgr.Instance;

            if (setting.enableSystemMgr)
            {
                systemMgr = PMR_SystemMgr.Instance;
                systemMgr.Initialize(setting.enableFrameworkEvents);
            }

            initialized = true;
            PMR_ColorDebug.Success("PMR_Framework 同步初始化完成");

            // 按配置自动创建内置 System
            AutoCreate<PMR_AudioMgr>(setting.enableAudio);
            AutoCreate<PMR_UIMgr>(setting.enableUI);
            AutoCreate<PMR_StorageMgr>(setting.enableStorage);
            AutoCreate<PMR_NetMgr>(setting.enableServerNet);
            AutoCreate<PMR_LocalNetMgr>(setting.enableLocalNet);
            AutoCreate<PMR_NetworkSync>(setting.enableLocalNet);

            if (systemMgr != null)
                StartCoroutine(systemMgr.AsyncInitSystems(this));
        }

        private void AutoCreate<T>(bool enabled) where T : Component, ISystem
        {
            if (!enabled || systemMgr == null) return;
            if (systemMgr.HasSystem<T>()) return;

            var go = new GameObject(typeof(T).Name);
            var comp = go.AddComponent<T>();
            go.transform.SetParent(transform);
            systemMgr.RegisterSystem(comp);
            comp.InitSystem();
            PMR_ColorDebug.Info($"[PMR] 自动创建 {typeof(T).Name}");
        }

        private void Update()
        {
            if (initialized && systemMgr != null)
                systemMgr.UpdateSystems();
        }

        private void LateUpdate()
        {
            if (initialized && systemMgr != null)
                systemMgr.LateUpdateSystems();
        }

        private void FixedUpdate()
        {
            if (initialized && systemMgr != null)
                systemMgr.FixedUpdateSystems();
        }

        public void Shutdown()
        {
            if (!initialized) return;

            systemMgr?.Dispose();
            modelMgr?.Clear();
            initialized = false;
        }

        #region 静态快捷API

        public static T GetSystem<T>() where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
                return null;
            return framework.systemMgr.GetSystem<T>();
        }

        public static bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.systemMgr == null)
            {
                system = null;
                return false;
            }
            return framework.systemMgr.TryGetSystem(out system);
        }

        public static T GetModel<T>() where T : class
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.modelMgr == null)
                return null;
            return framework.modelMgr.GetModel<T>();
        }

        public static bool TryGetModel<T>(out T model) where T : class
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.modelMgr == null)
            {
                model = null;
                return false;
            }
            return framework.modelMgr.TryGetModel(out model);
        }

        public static T GetOrCreateModel<T>() where T : class
        {
            PMR_Framework framework = Instance;
            if (framework == null || framework.modelMgr == null)
                return null;
            return framework.modelMgr.GetOrCreateModel<T>();
        }

        #endregion

        protected override void OnDestroy()
        {
            Shutdown();

            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;

            base.OnDestroy();
        }

        #region Scene Events

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            OnAfterSceneLoad?.Invoke(scene, mode);
        }

        private void OnSceneUnloaded(Scene scene)
        {
            OnAfterSceneUnload?.Invoke(scene);
        }

        /// <summary>异步加载场景 (进度回调)</summary>
        public static void LoadSceneAsync(string sceneName, System.Action<float> onProgress = null,
            System.Action onComplete = null, LoadSceneMode mode = LoadSceneMode.Single)
        {
            OnBeforeSceneLoad?.Invoke(default, mode);
            Instance.StartCoroutine(LoadSceneRoutine(sceneName, mode, onProgress, onComplete));
        }

        private static IEnumerator LoadSceneRoutine(string sceneName, LoadSceneMode mode,
            System.Action<float> onProgress, System.Action onComplete)
        {
            var op = SceneManager.LoadSceneAsync(sceneName, mode);
            if (op == null) yield break;

            op.allowSceneActivation = true;
            while (!op.isDone)
            {
                onProgress?.Invoke(op.progress);
                yield return null;
            }
            onProgress?.Invoke(1f);
            onComplete?.Invoke();
        }

        /// <summary>同步加载场景</summary>
        public static void LoadScene(string sceneName, LoadSceneMode mode = LoadSceneMode.Single)
        {
            OnBeforeSceneLoad?.Invoke(default, mode);
            SceneManager.LoadScene(sceneName, mode);
        }

        /// <summary>卸载场景</summary>
        public static void UnloadScene(string sceneName)
        {
            var scene = SceneManager.GetSceneByName(sceneName);
            if (scene.isLoaded)
            {
                OnBeforeSceneUnload?.Invoke(scene);
                SceneManager.UnloadSceneAsync(sceneName);
            }
        }

        /// <summary>叠加加载场景</summary>
        public static void AddScene(string sceneName, System.Action<float> onProgress = null,
            System.Action onComplete = null)
        {
            LoadSceneAsync(sceneName, onProgress, onComplete, LoadSceneMode.Additive);
        }

        /// <summary>移除叠加场景</summary>
        public static void RemoveScene(string sceneName)
        {
            UnloadScene(sceneName);
        }

        #endregion
    }
}
