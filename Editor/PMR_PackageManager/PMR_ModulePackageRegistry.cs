using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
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
        public string minUnityVersion;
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

    public sealed class PMR_ModulePackageRegistryFile
    {
        public string AssetPath;
        public PMR_ModulePackageRegistryDocument Document;
    }

    public static class PMR_ModulePackageRegistry
    {
        public const string Protocol = "com.pmr.framework.package-registry";
        public const string ProtocolVersion = "1.4.0";
        public const string LocalSourceType = "local";
        public const string GitSourceType = "git";
        public const string FrameworkRootToken = "${PMR_FRAMEWORK_ROOT}";

        public static List<PMR_ModulePackageSource> LoadOfficialSources()
        {
            var result = new List<PMR_ModulePackageSource>();
            List<PMR_ModulePackageRegistryFile> files = LoadRegistryFiles();
            for (int i = 0; i < files.Count; i++)
            {
                PMR_ModulePackageRegistryDocument document = files[i].Document;
                if (document == null || document.sources == null) continue;

                for (int j = 0; j < document.sources.Count; j++)
                {
                    PMR_ModulePackageSource resolved = ResolveSource(document, document.sources[j]);
                    if (resolved != null)
                        result.Add(resolved);
                }
            }

            return result;
        }

        public static List<PMR_ModulePackageInfo> LoadOfficialRegistrations()
        {
            var result = new List<PMR_ModulePackageInfo>();
            List<PMR_ModulePackageRegistryFile> files = LoadRegistryFiles();
            for (int i = 0; i < files.Count; i++)
            {
                PMR_ModulePackageRegistryFile file = files[i];
                if (file == null || file.Document == null || file.Document.sources == null) continue;

                for (int j = 0; j < file.Document.sources.Count; j++)
                {
                    PMR_ModulePackageRegistrySource entry = file.Document.sources[j];
                    PMR_ModulePackageSource source = ResolveSource(file.Document, entry);
                    if (source == null) continue;

                    PMR_ModulePackageInfo registration = CreateRegistration(file.AssetPath, source, entry);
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

        public static List<PMR_ModulePackageRegistryFile> LoadRegistryFiles()
        {
            var result = new List<PMR_ModulePackageRegistryFile>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            AddRegistryFilesFromFolder(PMR_ModulePackageConfigPaths.OfficialFolderAssetPath, result, seen);

            string[] guids = AssetDatabase.FindAssets("PMR_OfficialPackageRegistry t:TextAsset");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = PMR_ModulePackagePathUtility.NormalizePath(AssetDatabase.GUIDToAssetPath(guids[i]));
                TryAddRegistryFile(path, result, seen);
            }

            result.Sort((left, right) =>
            {
                bool leftBuiltIn = PMR_ModulePackageConfigPaths.IsBuiltInOfficialRegistry(left.AssetPath);
                bool rightBuiltIn = PMR_ModulePackageConfigPaths.IsBuiltInOfficialRegistry(right.AssetPath);
                if (leftBuiltIn != rightBuiltIn)
                    return leftBuiltIn ? -1 : 1;
                return string.Compare(GetRegistryLabel(left), GetRegistryLabel(right),
                    StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public static string GetRegistryLabel(PMR_ModulePackageRegistryFile file)
        {
            if (file == null)
                return string.Empty;
            if (file.Document != null && !string.IsNullOrWhiteSpace(file.Document.displayName))
                return file.Document.displayName;
            return Path.GetFileNameWithoutExtension(file.AssetPath);
        }

        public static PMR_ModulePackageRegistryDocument CreateEmptyDocument(string displayName)
        {
            return new PMR_ModulePackageRegistryDocument
            {
                protocol = Protocol,
                protocolVersion = ProtocolVersion,
                displayName = string.IsNullOrWhiteSpace(displayName) ? "Custom Official Registry" : displayName.Trim(),
                sources = new List<PMR_ModulePackageRegistrySource>()
            };
        }

        public static PMR_ModulePackageRegistrySource CreateSourceTemplate()
        {
            return new PMR_ModulePackageRegistrySource
            {
                id = "PMR.NewModule",
                moduleId = "PMR.NewModule",
                registryId = "PMR.NewModule",
                displayName = PMR_Text.ModuleSourceEditorNewOfficialName,
                minUnityVersion = Application.unityVersion,
                type = GitSourceType,
                path = string.Empty,
                gitUrl = string.Empty,
                summary = string.Empty,
                description = string.Empty,
                descriptionParagraphs = new List<string>(),
                enabled = true
            };
        }

        public static bool TryWrite(string assetPath, PMR_ModulePackageRegistryDocument document, out string error)
        {
            error = string.Empty;
            if (document == null)
            {
                error = "The registry document is missing.";
                return false;
            }

            document.protocol = Protocol;
            document.protocolVersion = ProtocolVersion;
            if (document.sources == null)
                document.sources = new List<PMR_ModulePackageRegistrySource>();

            foreach (PMR_ModulePackageRegistrySource source in document.sources)
            {
                if (source != null && !string.IsNullOrWhiteSpace(source.minUnityVersion) &&
                    !PMR_ModuleUnityCompatibility.ValidateDeclaration(source.minUnityVersion, out error)) return false;
            }

            string absolutePath = PMR_ModulePackagePathUtility.ToAbsolutePath(assetPath);
            if (string.IsNullOrWhiteSpace(absolutePath))
            {
                error = "The registry path could not be resolved.";
                return false;
            }

            try
            {
                string directory = Path.GetDirectoryName(absolutePath);
                if (!string.IsNullOrWhiteSpace(directory))
                    Directory.CreateDirectory(directory);

                File.WriteAllText(
                    absolutePath,
                    JsonUtility.ToJson(document, true) + Environment.NewLine,
                    Encoding.UTF8);

                string normalized = PMR_ModulePath.ToAssetPath(absolutePath);
                if (!string.IsNullOrWhiteSpace(normalized))
                    AssetDatabase.ImportAsset(normalized);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        public static bool TryCreateRegistry(string displayName, out string assetPath, out string error)
        {
            assetPath = string.Empty;
            PMR_ModulePackageConfigPaths.EnsureOfficialFolder();
            string fileName = PMR_ModulePackageConfigPaths.SanitizeFileName(displayName) + ".json";
            assetPath = UniqueAssetPath(PMR_ModulePackageConfigPaths.OfficialFolderAssetPath, fileName);
            return TryWrite(assetPath, CreateEmptyDocument(displayName), out error);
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

                for (int i = 0; i < document.sources.Count; i++)
                {
                    if (document.sources[i] != null && document.sources[i].descriptionParagraphs == null)
                        document.sources[i].descriptionParagraphs = new List<string>();
                }

                return document;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModulePackageRegistry] Failed to read package registry: " + exception.Message);
                return null;
            }
        }

        private static void AddRegistryFilesFromFolder(
            string folderAssetPath,
            List<PMR_ModulePackageRegistryFile> result,
            HashSet<string> seen)
        {
            string absolute = PMR_ModulePackagePathUtility.ToAbsolutePath(folderAssetPath);
            if (string.IsNullOrWhiteSpace(absolute) || !Directory.Exists(absolute))
                return;

            string[] jsonFiles = Directory.GetFiles(absolute, "*.json", SearchOption.TopDirectoryOnly);
            Array.Sort(jsonFiles, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < jsonFiles.Length; i++)
            {
                string assetPath = PMR_ModulePath.ToAssetPath(jsonFiles[i]);
                if (string.IsNullOrWhiteSpace(assetPath))
                    assetPath = PMR_ModulePackagePathUtility.NormalizePath(jsonFiles[i]);
                TryAddRegistryFile(assetPath, result, seen);
            }
        }

        private static void TryAddRegistryFile(
            string assetPath,
            List<PMR_ModulePackageRegistryFile> result,
            HashSet<string> seen)
        {
            assetPath = PMR_ModulePackagePathUtility.NormalizePath(assetPath);
            if (string.IsNullOrWhiteSpace(assetPath) || !seen.Add(assetPath))
                return;

            string json = ReadAssetText(assetPath);
            PMR_ModulePackageRegistryDocument document = Read(json);
            if (document == null)
            {
                seen.Remove(assetPath);
                return;
            }

            result.Add(new PMR_ModulePackageRegistryFile
            {
                AssetPath = assetPath,
                Document = document
            });
        }

        private static string ReadAssetText(string assetPath)
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
            if (asset != null)
                return asset.text;

            string absolute = PMR_ModulePackagePathUtility.ToAbsolutePath(assetPath);
            return File.Exists(absolute) ? File.ReadAllText(absolute) : string.Empty;
        }

        private static string UniqueAssetPath(string folderAssetPath, string fileName)
        {
            string path = PMR_ModulePackageConfigPaths.Combine(folderAssetPath, fileName);
            if (!File.Exists(PMR_ModulePackagePathUtility.ToAbsolutePath(path)))
                return path;

            string stem = Path.GetFileNameWithoutExtension(fileName);
            string extension = Path.GetExtension(fileName);
            for (int i = 2; i < 1000; i++)
            {
                path = PMR_ModulePackageConfigPaths.Combine(folderAssetPath, stem + "-" + i + extension);
                if (!File.Exists(PMR_ModulePackagePathUtility.ToAbsolutePath(path)))
                    return path;
            }

            return PMR_ModulePackageConfigPaths.Combine(
                folderAssetPath, stem + "-" + Guid.NewGuid().ToString("N") + extension);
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
            PMR_ModuleJsonDocument module = PMR_ModuleJsonDocument.Create(
                moduleId,
                displayName,
                entry.version,
                string.Empty,
                entry.codeType,
                entry.codeAssembly,
                registryId,
                entry.gitUrl);
            module.module.minUnityVersion = entry.minUnityVersion ?? string.Empty;
            module.packageManager.summary = entry.summary ?? string.Empty;
            module.module.dependencies = CloneDependencies(entry.dependencies);
            List<string> descriptionParagraphs = GetDescriptionParagraphs(entry);
            module.packageManager.description = string.Join(Environment.NewLine + Environment.NewLine,
                descriptionParagraphs.ToArray());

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

        private static List<PMR_ModuleJsonDependency> CloneDependencies(
            List<PMR_ModuleJsonDependency> source)
        {
            var result = new List<PMR_ModuleJsonDependency>();
            if (source == null)
                return result;

            for (int i = 0; i < source.Count; i++)
            {
                PMR_ModuleJsonDependency dependency = source[i];
                if (dependency == null || string.IsNullOrWhiteSpace(dependency.id))
                    continue;

                result.Add(new PMR_ModuleJsonDependency
                {
                    id = dependency.id.Trim(),
                    version = dependency.version ?? string.Empty,
                    optional = dependency.optional
                });
            }

            return result;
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
