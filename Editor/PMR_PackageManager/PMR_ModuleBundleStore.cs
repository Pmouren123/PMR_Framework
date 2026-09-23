using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    [Serializable]
    public sealed class PMR_ModuleBundleDocument
    {
        public string protocol = PMR_ModuleBundleStore.Protocol;
        public string protocolVersion = PMR_ModuleBundleStore.ProtocolVersion;
        public string id;
        public string packageName;
        public List<PMR_ModuleBundleModule> modules = new List<PMR_ModuleBundleModule>();
    }

    [Serializable]
    public sealed class PMR_ModuleBundleModule
    {
        public string displayName;
        public string gitUrl;

        /// <summary>
        /// Module ids this bundle entry needs. Bundle import orders installs so these are
        /// imported before the entry that requires them.
        /// </summary>
        public List<string> dependencies = new List<string>();
    }

    public sealed class PMR_ModuleBundleFile
    {
        public string AssetPath;
        public PMR_ModuleBundleDocument Document;
    }

    /// <summary>Reads and writes module integration-pack JSON under Config/Bundles.</summary>
    public static class PMR_ModuleBundleStore
    {
        public const string Protocol = "com.pmr.framework.module-bundle";
        public const string ProtocolVersion = "1.0.0";

        public static List<PMR_ModuleBundleFile> LoadAll()
        {
            var result = new List<PMR_ModuleBundleFile>();

            string absolute = PMR_ModulePackagePathUtility.ToAbsolutePath(
                PMR_ModulePackageConfigPaths.BundlesFolderAssetPath);
            if (string.IsNullOrWhiteSpace(absolute) || !Directory.Exists(absolute))
                return result;

            string[] jsonFiles = Directory.GetFiles(absolute, "*.json", SearchOption.TopDirectoryOnly);
            Array.Sort(jsonFiles, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < jsonFiles.Length; i++)
            {
                string assetPath = PMR_ModulePath.ToAssetPath(jsonFiles[i]);
                if (!TryLoad(assetPath, out PMR_ModuleBundleDocument document, out _))
                    continue;

                result.Add(new PMR_ModuleBundleFile
                {
                    AssetPath = PMR_ModulePackagePathUtility.NormalizePath(assetPath),
                    Document = document
                });
            }

            result.Sort((left, right) => string.Compare(
                GetPackageName(left), GetPackageName(right), StringComparison.OrdinalIgnoreCase));
            return result;
        }

        public static string GetPackageName(PMR_ModuleBundleFile file)
        {
            if (file == null)
                return string.Empty;
            if (file.Document != null && !string.IsNullOrWhiteSpace(file.Document.packageName))
                return file.Document.packageName;
            return Path.GetFileNameWithoutExtension(file.AssetPath);
        }

        public static bool TryLoad(string path, out PMR_ModuleBundleDocument document, out string error)
        {
            document = null;
            error = string.Empty;
            string json = ReadText(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "The module bundle JSON could not be read.";
                return false;
            }

            document = Read(json);
            if (document == null)
            {
                error = PMR_Text.PackageManagerImportBundleInvalid;
                return false;
            }

            return true;
        }

        public static PMR_ModuleBundleDocument Read(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                PMR_ModuleBundleDocument document = JsonUtility.FromJson<PMR_ModuleBundleDocument>(json);
                if (document == null ||
                    !string.Equals(document.protocol, Protocol, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                if (document.modules == null)
                    document.modules = new List<PMR_ModuleBundleModule>();
                for (int i = 0; i < document.modules.Count; i++)
                {
                    PMR_ModuleBundleModule module = document.modules[i];
                    if (module != null && module.dependencies == null)
                        module.dependencies = new List<string>();
                }

                if (string.IsNullOrWhiteSpace(document.protocolVersion))
                    document.protocolVersion = ProtocolVersion;
                return document;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModuleBundleStore] Failed to read module bundle: " + exception.Message);
                return null;
            }
        }

        public static PMR_ModuleBundleDocument CreateDocument(string packageName)
        {
            packageName = string.IsNullOrWhiteSpace(packageName)
                ? PMR_Text.ModuleSourceEditorNewBundleName
                : packageName.Trim();
            return new PMR_ModuleBundleDocument
            {
                protocol = Protocol,
                protocolVersion = ProtocolVersion,
                id = PMR_ModulePackageConfigPaths.SanitizeFileName(packageName).ToLowerInvariant(),
                packageName = packageName,
                modules = new List<PMR_ModuleBundleModule>()
            };
        }

        public static bool TryWrite(string assetPath, PMR_ModuleBundleDocument document, out string error)
        {
            error = string.Empty;
            if (document == null)
            {
                error = "The module bundle document is missing.";
                return false;
            }

            document.protocol = Protocol;
            if (string.IsNullOrWhiteSpace(document.protocolVersion))
                document.protocolVersion = ProtocolVersion;
            if (document.modules == null)
                document.modules = new List<PMR_ModuleBundleModule>();
            if (string.IsNullOrWhiteSpace(document.id))
                document.id = PMR_ModulePackageConfigPaths.SanitizeFileName(document.packageName).ToLowerInvariant();

            string absolutePath = PMR_ModulePackagePathUtility.ToAbsolutePath(assetPath);
            if (string.IsNullOrWhiteSpace(absolutePath))
            {
                error = "The module bundle path could not be resolved.";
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

        public static bool TryCreate(string packageName, out string assetPath, out string error)
        {
            PMR_ModulePackageConfigPaths.EnsureBundlesFolder();
            string fileName = PMR_ModulePackageConfigPaths.SanitizeFileName(packageName) + ".json";
            assetPath = UniqueAssetPath(fileName);
            return TryWrite(assetPath, CreateDocument(packageName), out error);
        }

        public static bool TryDelete(string assetPath, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(assetPath))
            {
                error = "The module bundle path is empty.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(PMR_ModulePath.ToAssetPath(assetPath)) &&
                AssetDatabase.DeleteAsset(assetPath))
            {
                return true;
            }

            string absolute = PMR_ModulePackagePathUtility.ToAbsolutePath(assetPath);
            if (!File.Exists(absolute))
            {
                error = "The module bundle JSON does not exist.";
                return false;
            }

            try
            {
                File.Delete(absolute);
                string metaPath = absolute + ".meta";
                if (File.Exists(metaPath))
                    File.Delete(metaPath);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        public static List<PMR_ModuleBundleModule> GetImportableModules(PMR_ModuleBundleDocument document)
        {
            var result = new List<PMR_ModuleBundleModule>();
            if (document == null || document.modules == null)
                return result;

            var importable = new List<PMR_ModuleBundleModule>();
            for (int i = 0; i < document.modules.Count; i++)
            {
                PMR_ModuleBundleModule module = document.modules[i];
                if (module == null || string.IsNullOrWhiteSpace(module.gitUrl))
                    continue;

                if (module.dependencies == null)
                    module.dependencies = new List<string>();
                importable.Add(module);
            }

            // Order so an entry installs after the pack entries it declares as dependencies.
            SortByDeclaredOrder(importable);
            result.AddRange(importable);
            return result;
        }

        /// <summary>
        /// Stable topological ordering by declared dependency ids. Entries whose dependencies are
        /// absent from the pack, or that participate in a cycle, keep their authored relative order.
        /// </summary>
        private static void SortByDeclaredOrder(List<PMR_ModuleBundleModule> modules)
        {
            if (modules == null || modules.Count < 2)
                return;

            var indexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < modules.Count; i++)
            {
                string name = GetIdentity(modules[i]);
                if (!string.IsNullOrWhiteSpace(name) && !indexByName.ContainsKey(name))
                    indexByName[name] = i;
            }

            var ordered = new List<PMR_ModuleBundleModule>(modules.Count);
            var state = new int[modules.Count]; // 0 = unvisited, 1 = visiting, 2 = done

            for (int i = 0; i < modules.Count; i++)
                VisitBundleModule(i, modules, indexByName, state, ordered);

            modules.Clear();
            modules.AddRange(ordered);
        }

        private static void VisitBundleModule(
            int index,
            List<PMR_ModuleBundleModule> modules,
            Dictionary<string, int> indexByName,
            int[] state,
            List<PMR_ModuleBundleModule> ordered)
        {
            if (index < 0 || index >= modules.Count || state[index] == 2)
                return;

            // A cycle falls back to authored order rather than dropping entries.
            if (state[index] == 1)
                return;

            state[index] = 1;
            PMR_ModuleBundleModule module = modules[index];
            List<string> dependencies = module != null ? module.dependencies : null;

            if (dependencies != null)
            {
                for (int i = 0; i < dependencies.Count; i++)
                {
                    string id = dependencies[i];
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    if (!indexByName.TryGetValue(id.Trim(), out int dependencyIndex))
                        continue;

                    VisitBundleModule(dependencyIndex, modules, indexByName, state, ordered);
                }
            }

            state[index] = 2;
            ordered.Add(module);
        }

        /// <summary>
        /// Identity used to match a declared dependency to a pack entry: the module id when the
        /// display name carries one, otherwise the display name itself.
        /// </summary>
        private static string GetIdentity(PMR_ModuleBundleModule module)
        {
            if (module == null)
                return string.Empty;

            return string.IsNullOrWhiteSpace(module.displayName)
                ? string.Empty
                : module.displayName.Trim();
        }

        private static string ReadText(string path)
        {
            string assetPath = PMR_ModulePath.ToAssetPath(path);
            if (!string.IsNullOrWhiteSpace(assetPath))
            {
                TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
                if (asset != null)
                    return asset.text;
            }

            string absolute = PMR_ModulePackagePathUtility.ToAbsolutePath(path);
            return File.Exists(absolute) ? File.ReadAllText(absolute) : string.Empty;
        }

        private static string UniqueAssetPath(string fileName)
        {
            string folder = PMR_ModulePackageConfigPaths.BundlesFolderAssetPath;
            string path = PMR_ModulePackageConfigPaths.Combine(folder, fileName);
            if (!File.Exists(PMR_ModulePackagePathUtility.ToAbsolutePath(path)))
                return path;

            string stem = Path.GetFileNameWithoutExtension(fileName);
            string extension = Path.GetExtension(fileName);
            for (int i = 2; i < 1000; i++)
            {
                path = PMR_ModulePackageConfigPaths.Combine(folder, stem + "-" + i + extension);
                if (!File.Exists(PMR_ModulePackagePathUtility.ToAbsolutePath(path)))
                    return path;
            }

            return PMR_ModulePackageConfigPaths.Combine(
                folder, stem + "-" + Guid.NewGuid().ToString("N") + extension);
        }
    }
}
