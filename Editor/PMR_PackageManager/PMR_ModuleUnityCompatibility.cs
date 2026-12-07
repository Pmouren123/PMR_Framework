using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace PMR.Editor
{
    public enum PMR_ModuleUnityCompatibilityState
    {
        Undeclared,
        Compatible,
        Incompatible,
        Invalid
    }

    /// <summary>Unity editor versions are numeric tuples, followed by alpha, beta, final or patch releases.</summary>
    public static class PMR_ModuleUnityCompatibility
    {
        private static readonly Regex VersionPattern = new Regex(
            @"^(\d+)\.(\d+)(?:\.(\d+)(?:([abfp])(\d+))?)?$",
            RegexOptions.CultureInvariant);

        public static bool IsValidVersion(string value) => TryParse(value, out _);

        public static PMR_ModuleUnityCompatibilityState Evaluate(string minimum, string current = null)
        {
            if (string.IsNullOrWhiteSpace(minimum))
                return PMR_ModuleUnityCompatibilityState.Undeclared;
            if (!TryParse(minimum, out int[] required) ||
                !TryParse(current ?? Application.unityVersion, out int[] installed))
                return PMR_ModuleUnityCompatibilityState.Invalid;
            for (int i = 0; i < required.Length; i++)
            {
                if (installed[i] > required[i]) return PMR_ModuleUnityCompatibilityState.Compatible;
                if (installed[i] < required[i]) return PMR_ModuleUnityCompatibilityState.Incompatible;
            }
            return PMR_ModuleUnityCompatibilityState.Compatible;
        }

        public static bool CanInstall(string minimum, string current = null)
        {
            PMR_ModuleUnityCompatibilityState state = Evaluate(minimum, current);
            return state == PMR_ModuleUnityCompatibilityState.Compatible ||
                   state == PMR_ModuleUnityCompatibilityState.Undeclared;
        }

        public static string Describe(string minimum, string current = null)
        {
            string version = current ?? Application.unityVersion;
            switch (Evaluate(minimum, version))
            {
                case PMR_ModuleUnityCompatibilityState.Undeclared:
                    return "最低 Unity 版本未声明；兼容性未知，旧模块暂时允许安装。";
                case PMR_ModuleUnityCompatibilityState.Incompatible:
                    return "需要 Unity " + minimum + " 或更高版本，当前为 " + version + "。";
                case PMR_ModuleUnityCompatibilityState.Invalid:
                    return "Unity 版本格式无效：最低版本 " + minimum + "，当前版本 " + version + "。";
                default:
                    return "最低 Unity " + minimum + "；当前 " + version + " 满足要求。";
            }
        }

        public static bool ValidateDeclaration(string minimum, out string error)
        {
            error = IsValidVersion(minimum)
                ? string.Empty
                : "请填写有效的最低 Unity 版本，例如 2022.3、6000.4.0 或 6000.5.3f1。";
            return error.Length == 0;
        }

        private static bool TryParse(string value, out int[] parts)
        {
            parts = null;
            if (string.IsNullOrWhiteSpace(value)) return false;
            Match match = VersionPattern.Match(value.Trim());
            if (!match.Success) return false;
            var parsed = new int[5];
            for (int i = 0; i < 3; i++)
            {
                string number = match.Groups[i + 1].Value;
                if (number.Length > 0 && !int.TryParse(number, out parsed[i])) return false;
            }
            string channel = match.Groups[4].Value;
            parsed[3] = channel.Length == 0 ? 2 : "abfp".IndexOf(channel, StringComparison.Ordinal);
            if (match.Groups[5].Success && !int.TryParse(match.Groups[5].Value, out parsed[4])) return false;
            parts = parsed;
            return true;
        }
    }
}
