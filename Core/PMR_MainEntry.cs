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
                Debug.Log(
                    $"[PMR_MainEntry] 检测到重复主入口。保留：{DescribeLocation(Current.gameObject)}；禁用：{DescribeLocation(gameObject)}。",
                    this);
                enabled = false;
                return;
            }

            Current = this;
        }

        private static string DescribeLocation(GameObject target)
        {
            var scene = target.scene;
            string scenePath = string.IsNullOrEmpty(scene.path) ? "<runtime/unsaved>" : scene.path;
            return $"Scene='{scene.name}', Path='{scenePath}', GameObject='{target.name}'";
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
