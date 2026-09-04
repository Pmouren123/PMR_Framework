using System;
using System.Collections;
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

        public ScenesFramework ActiveSceneFramework => ActiveSceneRuntime as ScenesFramework;

        /// <summary>Raised after the synchronous framework managers have been created.</summary>
        public event Action<MainFrameWork> Ready;

        public bool IsReady { get; private set; }

        protected override void Awake()
        {
            if (PMR_Framework.TryGetExistingInstance(out PMR_Framework existing) && existing != this)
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

        private IEnumerator Start()
        {
            while (this != null && !IsInitialized)
                yield return null;

            if (this == null || Current != this)
                yield break;

            IsReady = true;
            Ready?.Invoke(this);
        }

        protected override void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
                IsReady = false;
            }

            base.OnDestroy();
        }
    }
}
