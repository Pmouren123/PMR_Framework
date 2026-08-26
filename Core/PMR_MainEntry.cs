using System;
using System.Collections;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// Explicit application-level entry point. PMR_Framework remains the compatibility facade.
    /// Adding this component does not change projects that still use PMR_Framework directly.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PMR_Framework))]
    [DefaultExecutionOrder(-11000)]
    [AddComponentMenu("PMR_Framework/Main Entry")]
    public sealed class PMR_MainEntry : MonoBehaviour
    {
        public static PMR_MainEntry Current { get; private set; }

        public event Action<PMR_MainEntry> Ready;

        public PMR_Framework Framework { get; private set; }
        public bool IsReady { get; private set; }

        private void Awake()
        {
            Framework = GetComponent<PMR_Framework>();
            if (Current != null && Current != this)
            {
                Debug.LogWarning("[PMR_MainEntry] A main entry already exists. The duplicate entry is disabled.", this);
                enabled = false;
                return;
            }

            Current = this;
        }

        private IEnumerator Start()
        {
            if (!enabled) yield break;
            while (Framework != null && !Framework.IsInitialized)
                yield return null;

            if (Framework == null) yield break;
            IsReady = true;
            Ready?.Invoke(this);
        }

        private void OnDestroy()
        {
            if (Current != this) return;
            Current = null;
            IsReady = false;
        }
    }
}
