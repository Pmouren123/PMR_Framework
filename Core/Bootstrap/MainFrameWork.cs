using System;
using UnityEngine;

namespace PMR
{
    /// <summary>Persistent application entry and public framework facade.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(11000)]
    [AddComponentMenu("PMR_Framework/MainFrameWork")]
    public sealed class MainFrameWork : PMR_Framework
    {
        public static MainFrameWork Current { get; private set; }

        public new static MainFrameWork Instance => Current;

        /// <summary>所有同步初始化成功后触发；启动失败时不触发。</summary>
        public event Action<MainFrameWork> Ready;

        private bool ready;
        public bool IsReady => ready && IsInitialized;

        protected override void Awake()
        {
            if (PMR_Framework.TryGetExistingInstance(out PMR_Framework existingFramework) &&
                existingFramework != this)
            {
                Destroy(gameObject);
                return;
            }

            Current = this;
            base.Awake();
            if (Instance != this)
            {
                if (Current == this)
                    Current = null;
                return;
            }
        }

        private void Start()
        {
            if (Current != this || !IsInitialized) return;
            ready = true;
            Ready?.Invoke(this);
        }

        protected override void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
                ready = false;
            }

            base.OnDestroy();
        }
    }
}
