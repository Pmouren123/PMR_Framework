using System.Diagnostics;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace PMR
{
    /// <summary>AOP日志追踪工具, 结合 [LogCall] 标记使用</summary>
    public static class PMR_AopLogger
    {
        /// <summary>追踪方法入口</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void TraceEntry(
            object[] args = null,
            [CallerMemberName] string member = "",
            [CallerFilePath] string file = "",
            [CallerLineNumber] int line = 0)
        {
            var className = System.IO.Path.GetFileNameWithoutExtension(file);
            var argStr = args != null && args.Length > 0
                ? $"({string.Join(", ", System.Array.ConvertAll(args, FormatArg))})"
                : "()";

            PMR_ColorDebug.Info($"{className}.{member}{argStr} [Entry]");
        }

        /// <summary>追踪方法出口</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void TraceExit(
            object returnValue = null,
            [CallerMemberName] string member = "",
            [CallerFilePath] string file = "",
            [CallerLineNumber] int line = 0)
        {
            var className = System.IO.Path.GetFileNameWithoutExtension(file);
            var returnStr = returnValue != null ? $" -> {returnValue}" : "";
            PMR_ColorDebug.Success($"{className}.{member}{returnStr} [Exit]");
        }

        /// <summary>追踪方法异常</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void TraceException(
            System.Exception ex,
            [CallerMemberName] string member = "",
            [CallerFilePath] string file = "",
            [CallerLineNumber] int line = 0)
        {
            var className = System.IO.Path.GetFileNameWithoutExtension(file);
            PMR_ColorDebug.Error($"{className}.{member} [Exception] {ex.GetType().Name}: {ex.Message}");
        }

        /// <summary>性能追踪: 创建计时器 (需配合 TraceProfile 使用)</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void TraceProfileStart(
            [CallerMemberName] string member = "",
            [CallerFilePath] string file = "")
        {
            var className = System.IO.Path.GetFileNameWithoutExtension(file);
            var key = $"{className}.{member}";
            PMR_ProfileTimer.Start(key);
        }

        /// <summary>性能追踪: 结束并输出耗时</summary>
#if UNITY_6000_6_OR_NEWER
        [Conditional("UNITY_EDITOR"), Conditional("DEBUG")]
#else
        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
        public static void TraceProfileEnd(
            [CallerMemberName] string member = "",
            [CallerFilePath] string file = "")
        {
            var className = System.IO.Path.GetFileNameWithoutExtension(file);
            var key = $"{className}.{member}";
            var ms = PMR_ProfileTimer.Stop(key);
            PMR_ColorDebug.Highlight($"{key} [Profile] {ms:F2}ms");
        }

        private static string FormatArg(object arg)
        {
            if (arg == null) return "null";
            if (arg is string s) return $"\"{s}\"";
            if (arg is bool b) return b ? "true" : "false";
            return arg.ToString();
        }
    }

    /// <summary>简易性能计时器</summary>
    internal static class PMR_ProfileTimer
    {
        private static readonly System.Collections.Generic.Dictionary<string, float> timers
            = new System.Collections.Generic.Dictionary<string, float>();

        public static void Start(string key)
        {
            timers[key] = Time.realtimeSinceStartup;
        }

        public static float Stop(string key)
        {
            if (timers.TryGetValue(key, out float start))
            {
                timers.Remove(key);
                return (Time.realtimeSinceStartup - start) * 1000f;
            }
            return 0f;
        }
    }
}
