using System;
using System.Collections;
using UnityEngine;

namespace PMR
{
    /// <summary>UI 过渡动画工具</summary>
    public static class PMR_UIKitTransition
    {
        /// <summary>淡入: 透明度 0->1</summary>
        public static IEnumerator FadeIn(CanvasGroup cg, float duration, Action onComplete = null)
        {
            cg.alpha = 0f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                cg.alpha = Mathf.Clamp01(elapsed / duration);
                yield return null;
            }
            cg.alpha = 1f;
            onComplete?.Invoke();
        }

        /// <summary>淡出: 透明度 1->0</summary>
        public static IEnumerator FadeOut(CanvasGroup cg, float duration, Action onComplete = null)
        {
            float startAlpha = cg.alpha;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                cg.alpha = Mathf.Lerp(startAlpha, 0f, elapsed / duration);
                yield return null;
            }
            cg.alpha = 0f;
            onComplete?.Invoke();
        }

        /// <summary>缩放弹入: 0.8->1</summary>
        public static IEnumerator ScaleIn(RectTransform rt, float duration, Action onComplete = null)
        {
            rt.localScale = Vector3.one * 0.8f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = elapsed / duration;
                // ease-out cubic
                float scale = 1f - Mathf.Pow(1f - t, 3f);
                rt.localScale = Vector3.one * (0.8f + scale * 0.2f);
                yield return null;
            }
            rt.localScale = Vector3.one;
            onComplete?.Invoke();
        }

        /// <summary>缩放弹出: 1->0.8</summary>
        public static IEnumerator ScaleOut(RectTransform rt, float duration, Action onComplete = null)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = elapsed / duration;
                // ease-in cubic
                float scale = Mathf.Pow(t, 3f);
                rt.localScale = Vector3.one * (1f - scale * 0.2f);
                yield return null;
            }
            rt.localScale = Vector3.one * 0.8f;
            onComplete?.Invoke();
        }

        /// <summary>滑入: 从上方滑入</summary>
        public static IEnumerator SlideIn(RectTransform rt, float duration, Vector2 fromOffset, Action onComplete = null)
        {
            Vector2 targetPos = rt.anchoredPosition;
            rt.anchoredPosition = targetPos + fromOffset;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = elapsed / duration;
                float eased = 1f - Mathf.Pow(1f - t, 2f);
                rt.anchoredPosition = Vector2.Lerp(targetPos + fromOffset, targetPos, eased);
                yield return null;
            }
            rt.anchoredPosition = targetPos;
            onComplete?.Invoke();
        }

        /// <summary>滑出</summary>
        public static IEnumerator SlideOut(RectTransform rt, float duration, Vector2 toOffset, Action onComplete = null)
        {
            Vector2 startPos = rt.anchoredPosition;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = elapsed / duration;
                float eased = t * t;
                rt.anchoredPosition = Vector2.Lerp(startPos, startPos + toOffset, eased);
                yield return null;
            }
            rt.anchoredPosition = startPos + toOffset;
            onComplete?.Invoke();
        }
    }
}
