using System;
using System.Collections;
using UnityEngine;

namespace PMR
{
    /// <summary>通用 UI 淡入淡出器。可挂到任意物体；禁用组件或取消勾选后立即显示/隐藏。</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    [AddComponentMenu("PMR_Framework/PMR UI Fader")]
    public class PMR_UIFader : MonoBehaviour
    {
        [SerializeField] private bool useFadeIn = true;
        [Min(0f)] [SerializeField] private float fadeInDuration = 0.25f;
        [SerializeField] private AnimationCurve fadeInCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [SerializeField] private bool useFadeOut = true;
        [Min(0f)] [SerializeField] private float fadeOutDuration = 0.25f;
        [SerializeField] private AnimationCurve fadeOutCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        private CanvasGroup canvasGroup;
        private Coroutine routine;
        private int token;

        public CanvasGroup CanvasGroup
        {
            get
            {
                if (canvasGroup == null)
                    canvasGroup = GetComponent<CanvasGroup>();
                return canvasGroup;
            }
        }

        public bool UseFadeIn
        {
            get => useFadeIn;
            set => useFadeIn = value;
        }

        public bool UseFadeOut
        {
            get => useFadeOut;
            set => useFadeOut = value;
        }

        public float FadeInDuration
        {
            get => fadeInDuration;
            set => fadeInDuration = Mathf.Max(0f, value);
        }

        public float FadeOutDuration
        {
            get => fadeOutDuration;
            set => fadeOutDuration = Mathf.Max(0f, value);
        }

        public AnimationCurve FadeInCurve
        {
            get => fadeInCurve;
            set => fadeInCurve = value;
        }

        public AnimationCurve FadeOutCurve
        {
            get => fadeOutCurve;
            set => fadeOutCurve = value;
        }

        public bool IsFading => routine != null;

        public bool ShouldFadeIn(bool animate = true) => animate && isActiveAndEnabled && useFadeIn;
        public bool ShouldFadeOut(bool animate = true) => animate && isActiveAndEnabled && useFadeOut;

        public void SetVisible() => PMR_UIFadeUtility.SetVisible(CanvasGroup);
        public void SetHidden() => PMR_UIFadeUtility.SetHidden(CanvasGroup);

        public void Stop()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
                routine = null;
            }

            token++;
        }

        /// <summary>显示物体。按设置淡入，或立即显示。</summary>
        public void Show(bool animate = true, Action onComplete = null, float? durationOverride = null, AnimationCurve curveOverride = null)
        {
            EnsureActive();
            if (durationOverride.HasValue || ShouldFadeIn(animate))
            {
                SetHidden();
                FadeIn(onComplete, durationOverride, curveOverride);
                return;
            }

            SetVisible();
            onComplete?.Invoke();
        }

        /// <summary>隐藏物体。按设置淡出，或立即隐藏。不会关闭 GameObject。</summary>
        public void Hide(bool animate = true, Action onComplete = null, float? durationOverride = null, AnimationCurve curveOverride = null)
        {
            if (durationOverride.HasValue || ShouldFadeOut(animate))
            {
                FadeOut(onComplete, durationOverride, curveOverride);
                return;
            }

            SetHidden();
            onComplete?.Invoke();
        }

        /// <summary>从当前透明度淡入到完全显示。</summary>
        public void FadeIn(Action onComplete = null, float? durationOverride = null, AnimationCurve curveOverride = null)
        {
            EnsureActive();
            FadeTo(1f, onComplete, durationOverride ?? fadeInDuration, curveOverride ?? fadeInCurve);
        }

        /// <summary>从当前透明度淡出到完全隐藏。</summary>
        public void FadeOut(Action onComplete = null, float? durationOverride = null, AnimationCurve curveOverride = null)
        {
            FadeTo(0f, onComplete, durationOverride ?? fadeOutDuration, curveOverride ?? fadeOutCurve);
        }

        /// <summary>从当前透明度过渡到目标透明度。</summary>
        public void FadeTo(float targetAlpha, Action onComplete = null, float? duration = null, AnimationCurve curve = null)
        {
            targetAlpha = Mathf.Clamp01(targetAlpha);
            float resolvedDuration = duration ?? (targetAlpha >= 0.5f ? fadeInDuration : fadeOutDuration);
            AnimationCurve resolvedCurve = curve ?? (targetAlpha >= 0.5f ? fadeInCurve : fadeOutCurve);
            Play(targetAlpha, resolvedDuration, resolvedCurve, onComplete);
        }

        internal void ApplyMigratedSettings(
            bool fadeInEnabled,
            bool fadeOutEnabled,
            float inDuration,
            float outDuration,
            AnimationCurve inCurve,
            AnimationCurve outCurve)
        {
            useFadeIn = fadeInEnabled;
            useFadeOut = fadeOutEnabled;
            fadeInDuration = Mathf.Max(0f, inDuration);
            fadeOutDuration = Mathf.Max(0f, outDuration);
            if (inCurve != null && inCurve.length > 0)
                fadeInCurve = inCurve;
            if (outCurve != null && outCurve.length > 0)
                fadeOutCurve = outCurve;
        }

        private void Play(float targetAlpha, float duration, AnimationCurve curve, Action onComplete)
        {
            Stop();

            if (!isActiveAndEnabled)
            {
                ApplyFinishedState(targetAlpha);
                onComplete?.Invoke();
                return;
            }

            if (targetAlpha < 1f)
            {
                CanvasGroup.interactable = false;
                CanvasGroup.blocksRaycasts = false;
            }

            int current = ++token;
            routine = StartCoroutine(Run(targetAlpha, duration, curve, () =>
            {
                if (current != token)
                    return;

                routine = null;
                ApplyFinishedState(targetAlpha);
                onComplete?.Invoke();
            }));
        }

        private void ApplyFinishedState(float targetAlpha)
        {
            if (targetAlpha >= 1f)
                SetVisible();
            else if (targetAlpha <= 0f)
                SetHidden();
            else
                CanvasGroup.alpha = targetAlpha;
        }

        private IEnumerator Run(float targetAlpha, float duration, AnimationCurve curve, Action onComplete)
        {
            yield return PMR_UIFadeUtility.Fade(CanvasGroup, targetAlpha, duration, curve);
            onComplete?.Invoke();
        }

        private void EnsureActive()
        {
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }

        private void Awake()
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }

        private void OnDisable()
        {
            Stop();
        }
    }
}
