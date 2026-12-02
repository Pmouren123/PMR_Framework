using System;

namespace PMR.Editor
{
    internal static class EditorCommandPath
    {
        internal static string Required(string arguments)
        {
            string path = (arguments ?? string.Empty).Trim();
            if (path.StartsWith("\"", StringComparison.Ordinal) || path.StartsWith("'", StringComparison.Ordinal))
            {
                char quote = path[0];
                if (path.Length < 2 || path[path.Length - 1] != quote)
                    throw new ArgumentException("路径的外层引号必须成对。");
                path = path.Substring(1, path.Length - 2).Trim();
            }
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("请输入完整路径。");
            return path.Replace('\\', '/');
        }
    }
}
