using PMR_Base;
using PMR_System;
using UnityEngine;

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

        protected override void Awake()
        {
            base.Awake();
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
            PMR_ColorDebug.Success("PMR_Framework 启动完成");
        }

        private void Update()
        {
            if (initialized && systemMgr != null)
                systemMgr.UpdateSystems();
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
            if (Instance.systemMgr == null)
                return null;
            return Instance.systemMgr.GetSystem<T>();
        }

        public static bool TryGetSystem<T>(out T system) where T : class, ISystem
        {
            if (Instance.systemMgr == null)
            {
                system = null;
                return false;
            }
            return Instance.systemMgr.TryGetSystem(out system);
        }

        public static T GetModel<T>() where T : class
        {
            if (Instance.modelMgr == null)
                return null;
            return Instance.modelMgr.GetModel<T>();
        }

        public static bool TryGetModel<T>(out T model) where T : class
        {
            if (Instance.modelMgr == null)
            {
                model = null;
                return false;
            }
            return Instance.modelMgr.TryGetModel(out model);
        }

        public static T GetOrCreateModel<T>() where T : class
        {
            if (Instance.modelMgr == null)
                return null;
            return Instance.modelMgr.GetOrCreateModel<T>();
        }

        #endregion

        protected override void OnDestroy()
        {
            Shutdown();
            base.OnDestroy();
        }
    }
}
