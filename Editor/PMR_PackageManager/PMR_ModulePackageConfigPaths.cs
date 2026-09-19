using System;
using System.IO;
using UnityEditor;

namespace PMR.Editor
{
    /// <summary>Asset paths for package-manager JSON configs under Config/Official and Config/Bundles.</summary>
    public static class PMR_ModulePackageConfigPaths
    {
        public const string ConfigFolderName = "Config";
        public const string OfficialFolderName = "Official";
        public const string BundlesFolderName = "Bundles";
        public const string OfficialRegistryFileName = "PMR_OfficialPackageRegistry.json";

        public static string PackageManagerFolderAssetPath
        {
            get
            {
                string[] guids = AssetDatabase.FindAssets("PMR_ModulePackageRegistry t:MonoScript");
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = PMR_ModulePackagePathUtility.NormalizePath(AssetDatabase.GUIDToAssetPath(guids[i]));
                    if (path.EndsWith("/PMR_ModulePackageRegistry.cs", StringComparison.Ordinal))
                        return PMR_ModulePackagePathUtility.NormalizePath(Path.GetDirectoryName(path));
                }

                return "Assets/pmr_-framework/Editor/PMR_PackageManager";
            }
        }

        public static string ConfigFolderAssetPath =>
            Combine(PackageManagerFolderAssetPath, ConfigFolderName);

        public static string OfficialFolderAssetPath =>
            Combine(ConfigFolderAssetPath, OfficialFolderName);

        public static string BundlesFolderAssetPath =>
            Combine(ConfigFolderAssetPath, BundlesFolderName);

        public static string BuiltInOfficialRegistryAssetPath =>
            Combine(OfficialFolderAssetPath, OfficialRegistryFileName);

        public static void EnsureOfficialFolder()
        {
            EnsureFolder(OfficialFolderAssetPath);
        }

        public static void EnsureBundlesFolder()
        {
            EnsureFolder(BundlesFolderAssetPath);
        }

        public static void EnsureFolder(string assetPath)
        {
            assetPath = PMR_ModulePackagePathUtility.NormalizePath(assetPath).Trim('/');
            if (string.IsNullOrWhiteSpace(assetPath) || AssetDatabase.IsValidFolder(assetPath))
                return;

            string[] parts = assetPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return;

            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        public static string Combine(string left, string right)
        {
            left = PMR_ModulePackagePathUtility.NormalizePath(left).TrimEnd('/');
            right = PMR_ModulePackagePathUtility.NormalizePath(right).Trim('/');
            if (string.IsNullOrWhiteSpace(left))
                return right;
            if (string.IsNullOrWhiteSpace(right))
                return left;
            return left + "/" + right;
        }

        public static string SanitizeFileName(string name)
        {
            name = string.IsNullOrWhiteSpace(name) ? "New" : name.Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            var buffer = new char[name.Length];
            int count = 0;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == ' ' || c == '\t')
                    buffer[count++] = '-';
                else if (Array.IndexOf(invalid, c) >= 0)
                    buffer[count++] = '_';
                else
                    buffer[count++] = c;
            }

            string sanitized = new string(buffer, 0, count).Trim('-', '_');
            return string.IsNullOrWhiteSpace(sanitized) ? "New" : sanitized;
        }

        public static bool IsBuiltInOfficialRegistry(string assetPath)
        {
            return string.Equals(
                PMR_ModulePackagePathUtility.NormalizePath(assetPath),
                BuiltInOfficialRegistryAssetPath,
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
