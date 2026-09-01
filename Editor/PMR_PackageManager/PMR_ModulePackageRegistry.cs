using System;
using System.Collections.Generic;
using System.IO;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    [Serializable]
    public sealed class PMR_ModulePackageRegistryDocument
    {
        public string protocol = PMR_ModulePackageRegistry.Protocol;
        public string protocolVersion = PMR_ModulePackageRegistry.ProtocolVersion;
        public string displayName;
        public List<PMR_ModulePackageRegistrySource> sources = new List<PMR_ModulePackageRegistrySource>();
    }

    [Serializable]
    public sealed class PMR_ModulePackageRegistrySource
    {
        public string id;
        public string moduleId;
        public string registryId;
        public string packageName;
        public string displayName;
        public string version;
        public string scope;
        public string summary;
        public string description;
        public List<string> descriptionParagraphs = new List<string>();
        public string documentationUrl;
        public string codeType;
        public string codeAssembly;
        public string type;
        public string path;
        public string gitUrl;
        public string gitPath;
        public List<PMR_ModuleJsonDependency> dependencies = new List<PMR_ModuleJsonDependency>();
        public List<string> tags = new List<string>();
        public List<PMR_ModuleJsonImageReference> images = new List<PMR_ModuleJsonImageReference>();
        public bool enabled = true;
    }

    public static class PMR_ModulePackageRegistry
    {
        public const string Protocol = "com.pmr.framework.package-registry";
        public const string ProtocolVersion = "1.2.0";
        public const string LocalSourceType = "local";
        public const string GitSourceType = "git";
        public const string FrameworkRootToken = "${PMR_FRAMEWORK_ROOT}";

        public static List<PMR_ModulePackageSource> LoadOfficialSources()
        {
            var result = new List<PMR_ModulePackageSource>();
            string[] guids = AssetDatabase.FindAssets("PMR_OfficialPackageRegistry t:TextAsset");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (asset == null) continue;

                PMR_ModulePackageRegistryDocument document = Read(asset.text);
                if (document == null || document.sources == null) continue;

                for (int j = 0; j < document.sources.Count; j++)
                {
                    PMR_ModulePackageRegistrySource source = document.sources[j];
                    PMR_ModulePackageSource resolved = ResolveSource(document, source);
                    if (resolved != null)
                        result.Add(resolved);
                }
            }

            return result;
        }

        public static List<PMR_ModulePackageInfo> LoadOfficialRegistrations()
        {
            var result = new List<PMR_ModulePackageInfo>();
            string[] guids = AssetDatabase.FindAssets("PMR_OfficialPackageRegistry t:TextAsset");

            for (int i = 0; i < guids.Length; i++)
            {
                string registryPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(registryPath);
                if (asset == null) continue;

                PMR_ModulePackageRegistryDocument document = Read(asset.text);
                if (document == null || document.sources == null) continue;

                for (int j = 0; j < document.sources.Count; j++)
                {
                    PMR_ModulePackageRegistrySource entry = document.sources[j];
                    PMR_ModulePackageSource source = ResolveSource(document, entry);
                    if (source == null) continue;

                    PMR_ModulePackageInfo registration = CreateRegistration(registryPath, source, entry);
                    if (registration != null)
                        result.Add(registration);
                }
            }

            result.Sort((left, right) => string.Compare(
                left != null ? left.DisplayName : string.Empty,
                right != null ? right.DisplayName : string.Empty,
                StringComparison.OrdinalIgnoreCase));
            return result;
        }

        public static PMR_ModulePackageRegistryDocument Read(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                PMR_ModulePackageRegistryDocument document =
                    JsonUtility.FromJson<PMR_ModulePackageRegistryDocument>(json);
                if (document == null ||
                    !string.Equals(document.protocol, Protocol, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                if (document.sources == null)
                    document.sources = new List<PMR_ModulePackageRegistrySource>();

                return document;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModulePackageRegistry] Failed to read package registry: " + exception.Message);
                return null;
            }
        }

        private static PMR_ModulePackageSource ResolveSource(PMR_ModulePackageRegistryDocument document,
            PMR_ModulePackageRegistrySource source)
        {
            if (source == null || !source.enabled)
                return null;

            string type = source.type;
            string id = string.IsNullOrWhiteSpace(source.id) ? Guid.NewGuid().ToString("N") : source.id;
            string displayName = string.IsNullOrWhiteSpace(source.displayName) ? id : source.displayName;
            string registryName = string.IsNullOrWhiteSpace(document.displayName) ? "Official Registry" : document.displayName;

            if (string.Equals(type, LocalSourceType, StringComparison.OrdinalIgnoreCase))
            {
                string path = ExpandPath(source.path);
                if (string.IsNullOrWhiteSpace(path))
                    return null;

                return new PMR_ModulePackageSource
                {
                    Id = "official:" + id,
                    DisplayName = registryName + "/" + displayName,
                    RootPath = path,
                    GitUrl = source.gitUrl ?? string.Empty,
                    BuiltIn = true,
                    IsGitSource = !string.IsNullOrWhiteSpace(source.gitUrl),
                    IsOfficial = true
                };
            }

            if (string.Equals(type, GitSourceType, StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(source.gitUrl))
                    return null;

                var gitSource = new PMR_ModulePackageSourceStore.GitSource
                {
                    gitUrl = source.gitUrl,
                    cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(source.gitUrl)
                };

                return new PMR_ModulePackageSource
                {
                    Id = "official-git:" + id,
                    DisplayName = registryName + "/" + displayName,
                    RootPath = PMR_ModulePackageGit.GetWorkingPath(gitSource),
                    GitUrl = source.gitUrl,
                    GitCachePath = gitSource.cachePath,
                    BuiltIn = true,
                    IsGitSource = true,
                    IsOfficial = true
                };
            }

            return null;
        }

        private static PMR_ModulePackageInfo CreateRegistration(string registryPath,
            PMR_ModulePackageSource source, PMR_ModulePackageRegistrySource entry)
        {
            if (source == null || entry == null)
                return null;

            string moduleId = string.IsNullOrWhiteSpace(entry.moduleId) ? entry.id : entry.moduleId;
            string registryId = string.IsNullOrWhiteSpace(entry.registryId) ? entry.id : entry.registryId;
            string displayName = string.IsNullOrWhiteSpace(entry.displayName) ? moduleId : entry.displayName;
            string gitPath = string.IsNullOrWhiteSpace(entry.gitPath) ? entry.gitUrl : entry.gitPath;
            PMR_ModuleJsonDocument module = PMR_ModuleJsonDocument.Create(
                moduleId,
                displayName,
                entry.enabled,
                entry.version,
                gitPath,
                entry.codeType,
                entry.codeAssembly,
                string.Empty,
                registryId,
                entry.packageName,
                entry.scope,
                PMR_ModuleJsonProtocol.OfficialOwnership);
            module.packageManager.summary = entry.summary ?? string.Empty;
            List<string> descriptionParagraphs = GetDescriptionParagraphs(entry);
            module.packageManager.description = string.Join(Environment.NewLine + Environment.NewLine,
                descriptionParagraphs.ToArray());
            module.packageManager.documentationUrl = entry.documentationUrl ?? string.Empty;
            module.packageManager.images = entry.images ?? new List<PMR_ModuleJsonImageReference>();
            module.dependencies = entry.dependencies ?? new List<PMR_ModuleJsonDependency>();
            module.tags = entry.tags ?? new List<string>();

            return new PMR_ModulePackageInfo
            {
                Source = source,
                ConfigPath = registryPath,
                WorkspacePath = string.Empty,
                RawJson = string.Empty,
                Document = module,
                CodeType = null,
                LocalOwnership = PMR_ModulePackageOwnership.Unknown,
                LocalAcquisition = PMR_ModulePackageAcquisition.Unknown,
                ImportGitUrl = entry.gitUrl ?? string.Empty,
                RegistryDescriptionParagraphs = descriptionParagraphs,
                IsRegistryRegistration = true
            };
        }

        private static List<string> GetDescriptionParagraphs(PMR_ModulePackageRegistrySource entry)
        {
            var result = new List<string>();
            if (entry?.descriptionParagraphs != null)
            {
                for (int i = 0; i < entry.descriptionParagraphs.Count; i++)
                {
                    string paragraph = entry.descriptionParagraphs[i];
                    if (!string.IsNullOrWhiteSpace(paragraph))
                        result.Add(paragraph.Trim());
                }
            }

            if (result.Count == 0 && !string.IsNullOrWhiteSpace(entry?.description))
                result.Add(entry.description.Trim());

            return result;
        }

        private static string ExpandPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            path = path.Replace(FrameworkRootToken, FindFrameworkRootAssetPath());
            return PMR_ModulePackagePathUtility.NormalizePath(path);
        }

        private static string FindFrameworkRootAssetPath()
        {
            string[] guids = AssetDatabase.FindAssets("PMRFramework");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = PMR_ModulePackagePathUtility.NormalizePath(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (path.EndsWith("/PMRFramework.asmdef", StringComparison.Ordinal))
                    return PMR_ModulePackagePathUtility.NormalizePath(Path.GetDirectoryName(path));
            }

            return "Assets";
        }
    }
}
