using System;
using System.IO;
using UnityEngine;

namespace PMR.Editor
{
    /// <summary>Path helpers for module workspaces and external module assets.</summary>
    public static class PMR_ModulePath
    {
        public const string FrameworkFolderName = "pmr_-framework";
        public const string ModulesFolderName = "Modules";

        public static string ProjectRootPath
        {
            get
            {
                DirectoryInfo parent = Directory.GetParent(Application.dataPath);
                return parent != null ? NormalizePath(parent.FullName) : string.Empty;
            }
        }

        public static string AssetsRootPath => NormalizePath(Application.dataPath);

        public static string FrameworkRootPath => ResolveFrameworkRootPath();

        public static string ModulesRootPath => ResolveModulesRootPath();

        public static string ModulesRootAssetPath
        {
            get
            {
                string assetPath = ToAssetPath(ModulesRootPath);
                return string.IsNullOrWhiteSpace(assetPath)
                    ? NormalizePath("Assets/" + FrameworkFolderName + "/" + ModulesFolderName)
                    : assetPath.TrimEnd('/');
            }
        }

        public static bool IsModulesRootFolder(string path)
        {
            string assetPath = NormalizeAssetFolder(path);
            return !string.IsNullOrWhiteSpace(assetPath) &&
                   string.Equals(assetPath, ModulesRootAssetPath, StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryGetDirectModulesWorkspace(string path, out string workspacePath)
        {
            workspacePath = string.Empty;
            string assetPath = NormalizeAssetFolder(path);
            string modulesRoot = ModulesRootAssetPath;
            if (string.IsNullOrWhiteSpace(assetPath) || string.IsNullOrWhiteSpace(modulesRoot))
                return false;
            if (string.Equals(assetPath, modulesRoot, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!assetPath.StartsWith(modulesRoot + "/", StringComparison.OrdinalIgnoreCase))
                return false;

            string rest = assetPath.Substring(modulesRoot.Length + 1);
            int slash = rest.IndexOf('/');
            string workspaceName = slash < 0 ? rest : rest.Substring(0, slash);
            if (string.IsNullOrWhiteSpace(workspaceName))
                return false;

            workspacePath = modulesRoot + "/" + workspaceName;
            return true;
        }

        public static bool IsDirectModulesWorkspace(string path)
        {
            string assetPath = NormalizeAssetFolder(path);
            string workspacePath;
            return TryGetDirectModulesWorkspace(assetPath, out workspacePath) &&
                   string.Equals(assetPath, workspacePath, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeAssetFolder(string path)
        {
            path = NormalizePath(path).TrimEnd('/');
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            string assetPath = ToAssetPath(path);
            return string.IsNullOrWhiteSpace(assetPath) ? path : assetPath.TrimEnd('/');
        }

        public static string ResolveModulesPath(string relativePath)
        {
            relativePath = NormalizePath(relativePath);
            if (string.IsNullOrWhiteSpace(relativePath))
                return ModulesRootPath;

            if (Path.IsPathRooted(relativePath) || IsAssetPath(relativePath))
                return ToAbsolutePath(relativePath);

            string trimmed = relativePath.TrimStart('/');
            if (StartsWithSegment(trimmed, ModulesFolderName))
                return NormalizeFullPath(Path.Combine(FrameworkRootPath, trimmed));
            if (StartsWithSegment(trimmed, FrameworkFolderName))
                return NormalizeFullPath(Path.Combine(AssetsRootPath, trimmed));

            return NormalizeFullPath(Path.Combine(ModulesRootPath, trimmed));
        }

        public static string ResolveModulePath(string moduleFolder, string relativePath = null)
        {
            if (string.IsNullOrWhiteSpace(moduleFolder))
                return ResolveModulesPath(relativePath);

            string moduleRoot = ResolveModulesPath(moduleFolder);
            return ResolvePath(moduleRoot, relativePath);
        }

        public static string ResolvePath(string basePath, string relativePath)
        {
            basePath = ToAbsolutePath(basePath);
            relativePath = NormalizePath(relativePath);

            if (string.IsNullOrWhiteSpace(relativePath))
                return basePath;
            if (Path.IsPathRooted(relativePath) || IsAssetPath(relativePath))
                return ToAbsolutePath(relativePath);
            if (string.IsNullOrWhiteSpace(basePath))
                return NormalizePath(relativePath);

            return NormalizeFullPath(Path.Combine(basePath, relativePath));
        }

        public static string ToAssetPath(string path)
        {
            path = NormalizePath(path);
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;
            if (IsAssetPath(path))
                return path;

            string absolutePath = ToAbsolutePath(path);
            string assetsRoot = AssetsRootPath.TrimEnd('/') + "/";
            if (absolutePath.StartsWith(assetsRoot, StringComparison.OrdinalIgnoreCase))
                return "Assets/" + absolutePath.Substring(assetsRoot.Length);

            return string.Empty;
        }

        public static string ToProjectRelativePath(string path)
        {
            path = NormalizePath(path);
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;
            if (!Path.IsPathRooted(path))
                return path;

            string projectRoot = ProjectRootPath.TrimEnd('/') + "/";
            if (path.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
                return path.Substring(projectRoot.Length);

            return path;
        }

        public static string ToAbsolutePath(string path)
        {
            path = NormalizePath(path);
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;
            if (Path.IsPathRooted(path))
                return NormalizeFullPath(path);

            string projectRoot = ProjectRootPath;
            if (string.IsNullOrWhiteSpace(projectRoot))
                return path;

            return NormalizeFullPath(Path.Combine(projectRoot, path));
        }

        public static string NormalizePath(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? string.Empty : path.Replace('\\', '/');
        }

        private static string ResolveFrameworkRootPath()
        {
            string direct = NormalizeFullPath(Path.Combine(AssetsRootPath, FrameworkFolderName));
            if (Directory.Exists(direct))
                return direct;

            string current = NormalizeFullPath(Path.Combine(AssetsRootPath, "."));
            if (string.Equals(Path.GetFileName(current), FrameworkFolderName, StringComparison.OrdinalIgnoreCase))
                return current;

            string found = FindFrameworkRootUnderAssets();
            return string.IsNullOrWhiteSpace(found) ? direct : found;
        }

        private static string ResolveModulesRootPath()
        {
            string frameworkModules = NormalizeFullPath(Path.Combine(FrameworkRootPath, ModulesFolderName));
            if (Directory.Exists(frameworkModules))
                return frameworkModules;

            string assetModules = NormalizeFullPath(Path.Combine(AssetsRootPath, ModulesFolderName));
            return Directory.Exists(assetModules) ? assetModules : frameworkModules;
        }

        private static string FindFrameworkRootUnderAssets()
        {
            if (!Directory.Exists(AssetsRootPath))
                return string.Empty;

            try
            {
                string[] matches = Directory.GetDirectories(
                    AssetsRootPath,
                    FrameworkFolderName,
                    SearchOption.AllDirectories);

                for (int i = 0; i < matches.Length; i++)
                {
                    string modules = Path.Combine(matches[i], ModulesFolderName);
                    if (Directory.Exists(modules))
                        return NormalizeFullPath(matches[i]);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModulePath] Failed to locate framework modules: " + exception.Message);
            }

            return string.Empty;
        }

        private static string NormalizeFullPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            return NormalizePath(Path.GetFullPath(path));
        }

        private static bool IsAssetPath(string path)
        {
            return string.Equals(path, "Assets", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase);
        }

        private static bool StartsWithSegment(string path, string segment)
        {
            return string.Equals(path, segment, StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith(segment + "/", StringComparison.OrdinalIgnoreCase);
        }
    }
}
