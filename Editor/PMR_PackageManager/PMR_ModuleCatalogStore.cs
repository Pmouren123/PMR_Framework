using System;
using System.Collections.Generic;
using System.IO;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    [Serializable]
    public sealed class PMR_ModuleCatalogDocument
    {
        public string protocol = PMR_ModuleCatalogStore.Protocol;
        public string protocolVersion = PMR_ModuleCatalogStore.ProtocolVersion;
        public string updatedAtUtc;
        public List<PMR_ModuleCatalogEntry> modules = new List<PMR_ModuleCatalogEntry>();
    }

    [Serializable]
    public sealed class PMR_ModuleCatalogEntry
    {
        public string moduleId;
        public string registryId;
        public string packageName;
        public string displayName;
        public string packageSummary;
        public string packageDescription;
        public string version;
        public string frameworkVersion;
        public string minUnityVersion;
        public string gitUrl;
        public string codeType;
        public string codeAssembly;
        public string configPath;
        public string workspacePath;
        public string assetPath;
        public string sourceId;
        public string sourceType;
        public string sourceRoot;
        public string sourceGitUrl;
        public List<string> imageRefs = new List<string>();
        public List<PMR_ModuleJsonDependency> dependencies = new List<PMR_ModuleJsonDependency>();
        public bool enabledInConfig;
        public bool hasCode;
        public bool hasAsset;
        public string status;
    }

    public static class PMR_ModuleCatalogStore
    {
        public const string Protocol = "com.pmr.framework.module-catalog";
        public const string ProtocolVersion = "1.3.0";

        public static string CatalogPath => PMR_ModulePackagePathUtility.NormalizePath(Path.Combine(
            Directory.GetParent(Application.dataPath).FullName,
            "ProjectSettings",
            "PMRModuleCatalog.json"));

        public static PMR_ModuleCatalogDocument Load()
        {
            string path = CatalogPath;
            if (!File.Exists(path))
                return CreateEmpty();

            try
            {
                PMR_ModuleCatalogDocument document =
                    JsonUtility.FromJson<PMR_ModuleCatalogDocument>(File.ReadAllText(path));
                if (document == null ||
                    !string.Equals(document.protocol, Protocol, StringComparison.OrdinalIgnoreCase))
                {
                    return CreateEmpty();
                }

                if (document.modules == null)
                    document.modules = new List<PMR_ModuleCatalogEntry>();

                for (int i = 0; i < document.modules.Count; i++)
                {
                    PMR_ModuleCatalogEntry entry = document.modules[i];
                    if (entry == null) continue;
                    if (entry.dependencies == null)
                        entry.dependencies = new List<PMR_ModuleJsonDependency>();
                    if (entry.imageRefs == null)
                        entry.imageRefs = new List<string>();
                }

                return document;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModuleCatalogStore] Failed to load module catalog: " + exception.Message);
                return CreateEmpty();
            }
        }

        public static PMR_ModuleCatalogDocument SyncFromCurrentProject()
        {
            PMR_ModuleCatalogDocument document = CreateEmpty();
            var entries = new Dictionary<string, PMR_ModuleCatalogEntry>(StringComparer.OrdinalIgnoreCase);

            List<PMR_ModulePackageInfo> packages = PMR_ModulePackageReader.ReadLocalPackages();
            for (int i = 0; i < packages.Count; i++)
                UpsertPackage(entries, packages[i]);

            document.modules.AddRange(entries.Values);
            document.modules.Sort(CompareEntries);
            Save(document);
            return document;
        }

        public static void Save(PMR_ModuleCatalogDocument document)
        {
            if (document == null)
                document = CreateEmpty();
            if (document.modules == null)
                document.modules = new List<PMR_ModuleCatalogEntry>();

            document.protocol = Protocol;
            document.protocolVersion = ProtocolVersion;
            document.updatedAtUtc = DateTime.UtcNow.ToString("o");

            string path = CatalogPath;
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(path, JsonUtility.ToJson(document, true));
        }

        private static void UpsertPackage(Dictionary<string, PMR_ModuleCatalogEntry> entries,
            PMR_ModulePackageInfo package)
        {
            if (package == null) return;

            string key = GetEntryKey(package.ModuleId, package.RegistryId, package.ConfigPath);
            PMR_ModuleCatalogEntry entry = GetOrAdd(entries, key);
            entry.moduleId = package.ModuleId;
            entry.registryId = package.RegistryId;
            entry.packageName = package.PackageName;
            entry.displayName = package.DisplayName;
            entry.packageSummary = package.PackageSummary;
            entry.packageDescription = package.PackageDescription;
            entry.version = package.Version;
            entry.frameworkVersion = package.FrameworkVersion;
            entry.minUnityVersion = package.MinUnityVersion;
            entry.gitUrl = package.GitPath;
            entry.codeType = package.Document?.module?.codeType;
            entry.codeAssembly = package.Document?.module?.codeAssembly;
            entry.configPath = package.ConfigPath;
            entry.workspacePath = package.WorkspacePath;
            entry.assetPath = package.AssetPath;
            entry.sourceId = package.Source?.Id;
            entry.sourceType = GetSourceType(package.Source);
            entry.sourceRoot = !string.IsNullOrWhiteSpace(package.WorkspacePath)
                ? package.WorkspacePath
                : package.Source?.RootPath;
            entry.sourceGitUrl = package.Source?.GitUrl;
            entry.imageRefs = new List<string>();
            entry.dependencies = PMR_ModuleDependencyResolver.GetDeclaredDependencies(package);
            entry.enabledInConfig = package.Enabled;
            entry.hasCode = package.HasCode;
            entry.hasAsset = package.HasAsset;
            entry.status = GetStatus(entry);
        }

        private static PMR_ModuleCatalogEntry GetOrAdd(Dictionary<string, PMR_ModuleCatalogEntry> entries, string key)
        {
            if (!entries.TryGetValue(key, out PMR_ModuleCatalogEntry entry))
            {
                entry = new PMR_ModuleCatalogEntry();
                entries[key] = entry;
            }

            return entry;
        }

        private static string GetEntryKey(string moduleId, string registryId, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(moduleId)) return "module:" + moduleId;
            if (!string.IsNullOrWhiteSpace(registryId)) return "registry:" + registryId;
            return "path:" + (fallback ?? string.Empty);
        }

        private static string GetSourceType(PMR_ModulePackageSource source)
        {
            if (source == null) return string.Empty;
            if (source.IsGitSource) return "git";
            if (source.IsOfficial) return "official";
            return source.BuiltIn ? "built-in" : "local";
        }

        private static string GetStatus(PMR_ModuleCatalogEntry entry)
        {
            if (entry == null) return string.Empty;
            if (entry.hasCode && entry.hasAsset) return "Available";
            if (entry.hasCode) return "CodeOnly";
            if (!string.IsNullOrWhiteSpace(entry.configPath)) return "ConfigOnly";
            return "Missing";
        }

        private static int CompareEntries(PMR_ModuleCatalogEntry left, PMR_ModuleCatalogEntry right)
        {
            string leftName = string.IsNullOrWhiteSpace(left.displayName) ? left.moduleId : left.displayName;
            string rightName = string.IsNullOrWhiteSpace(right.displayName) ? right.moduleId : right.displayName;
            int name = string.Compare(leftName, rightName, StringComparison.OrdinalIgnoreCase);
            if (name != 0) return name;

            return string.Compare(left.moduleId, right.moduleId, StringComparison.OrdinalIgnoreCase);
        }

        private static PMR_ModuleCatalogDocument CreateEmpty()
        {
            return new PMR_ModuleCatalogDocument
            {
                protocol = Protocol,
                protocolVersion = ProtocolVersion,
                modules = new List<PMR_ModuleCatalogEntry>()
            };
        }
    }
}
