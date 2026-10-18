using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PMR
{
    /// <summary>彩色调试日志工具, 使用 Unity Color 定义颜色</summary>
    public static class PMR_ColorDebug
    {
        private const string Prefix = "[PMR] ";

        // 预设颜色
        private static readonly Color InfoColor = new Color(0f, 0.737f, 0.831f);       // 青色
        private static readonly Color SuccessColor = new Color(0.298f, 0.686f, 0.314f); // 绿色
        private static readonly Color WarningColor = new Color(1f, 0.757f, 0.027f);     // 黄色
        private static readonly Color ErrorColor = new Color(0.957f, 0.263f, 0.212f);   // 红色
        private static readonly Color HighlightColor = new Color(1f, 0.596f, 0f);       // 亮橙色
        private static readonly Color NetColor = new Color(0.612f, 0.153f, 0.69f);      // 紫色
        private static readonly Color UIColor = new Color(0.129f, 0.588f, 0.953f);      // 蓝色
        private static readonly Color AudioColor = new Color(0.914f, 0.118f, 0.388f);   // 粉红色

        private static string ToRichText(object message, Color color)
        {
            return $"{Prefix}<color=#{ColorUtility.ToHtmlStringRGB(color)}>{message}</color>";
        }

        private static string ToRichTextBold(object message, Color color)
        {
            return $"{Prefix}<color=#{ColorUtility.ToHtmlStringRGB(color)}><b>{message}</b></color>";
        }

        /// <summary>普通日志 (白色)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Log(object message, Object context = null)
        {
            Debug.Log(Prefix + message, context);
        }

        /// <summary>普通日志 (自定义颜色)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Log(object message, Color color, Object context = null)
        {
            Debug.Log(ToRichText(message, color), context);
        }

        /// <summary>信息日志 (青色)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Info(object message, Object context = null)
        {
            Debug.Log(ToRichText(message, InfoColor), context);
        }

        /// <summary>成功日志 (绿色)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Success(object message, Object context = null)
        {
            Debug.Log(ToRichText(message, SuccessColor), context);
        }

        /// <summary>警告日志 (黄色)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Warning(object message, Object context = null)
        {
            Debug.LogWarning(ToRichText(message, WarningColor), context);
        }

        /// <summary>错误日志 (红色)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Error(object message, Object context = null)
        {
            Debug.LogError(ToRichText(message, ErrorColor), context);
        }

        /// <summary>严重错误 (红底白字加粗)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Fatal(object message, Object context = null)
        {
            Debug.LogError($"{Prefix}<color=white><b>{message}</b></color>", context);
        }

        /// <summary>高亮日志 (亮橙色加粗)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Highlight(object message, Object context = null)
        {
            Debug.Log(ToRichTextBold(message, HighlightColor), context);
        }

        /// <summary>网络相关日志 (紫色)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Net(object message, Object context = null)
        {
            Debug.Log(ToRichText(message, NetColor), context);
        }

        /// <summary>UI相关日志 (蓝色)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void UI(object message, Object context = null)
        {
            Debug.Log(ToRichText(message, UIColor), context);
        }

        /// <summary>音频相关日志 (粉红色)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void Audio(object message, Object context = null)
        {
            Debug.Log(ToRichText(message, AudioColor), context);
        }
    }
}
