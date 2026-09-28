using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Tools.Editor
{
    public static class MonoScriptPathUtility
    {
        public static string NormalizeAssetPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return "Assets";
            return path.Replace('\\', '/').TrimEnd('/');
        }

        public static string GetFullPath(string assetPath)
        {
            string projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
            return Path.Combine(projectRoot, NormalizeAssetPath(assetPath).Replace('/', Path.DirectorySeparatorChar));
        }

        public static string GetSelectedFolder()
        {
            MethodInfo method = typeof(ProjectWindowUtil).GetMethod(
                "GetActiveFolderPath",
                BindingFlags.Static | BindingFlags.NonPublic);
            if (method != null)
            {
                string active = method.Invoke(null, null) as string;
                if (!string.IsNullOrEmpty(active) && AssetDatabase.IsValidFolder(active))
                    return NormalizeAssetPath(active);
            }

            if (Selection.activeObject != null)
            {
                string path = AssetDatabase.GetAssetPath(Selection.activeObject);
                if (!string.IsNullOrEmpty(path))
                {
                    if (!AssetDatabase.IsValidFolder(path))
                        path = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(path))
                        return NormalizeAssetPath(path);
                }
            }

            return "Assets";
        }

        public static string InferNamespace(string folder)
        {
            folder = NormalizeAssetPath(folder);
            const string scriptsPrefix = "Assets/Scripts/";
            if (folder.StartsWith(scriptsPrefix, StringComparison.OrdinalIgnoreCase))
                return folder.Substring(scriptsPrefix.Length).Replace('/', '.');

            if (folder.Equals("Assets/Scripts", StringComparison.OrdinalIgnoreCase)
                || folder.Equals("Assets", StringComparison.OrdinalIgnoreCase))
                return string.Empty;

            if (folder.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                return folder.Substring("Assets/".Length).Replace('/', '.');

            return Path.GetFileName(folder);
        }

        public static bool TryEnsureFolder(string assetPath, out string error)
        {
            assetPath = NormalizeAssetPath(assetPath);
            if (AssetDatabase.IsValidFolder(assetPath))
            {
                error = null;
                return true;
            }

            string[] parts = assetPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || !string.Equals(parts[0], "Assets", StringComparison.OrdinalIgnoreCase))
            {
                error = $"路径必须在 Assets 下：{assetPath}";
                return false;
            }

            string current = "Assets";
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    string guid = AssetDatabase.CreateFolder(current, parts[i]);
                    if (string.IsNullOrEmpty(guid))
                    {
                        error = $"无法创建文件夹：{next}";
                        return false;
                    }
                }

                current = next;
            }

            error = null;
            return true;
        }
    }
}
