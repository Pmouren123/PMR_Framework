using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public static class PMR_ModuleJsonGenerator
    {
        [Serializable]
        public sealed class ModuleCreationOptions
        {
            public string ModuleId;
            public string RegistryId;
            public string DisplayName;
            public string Version;
            public string FrameworkVersion;
            public string CodeType;
            public string CodeAssembly;
            public string Summary;
            public string Description;
        }

        public sealed class GenerationResult
        {
            public bool Succeeded;
            public string ModuleRootPath;
            public string Error;
            public readonly List<string> WrittenFiles = new List<string>();
        }

        public static int WriteAllDiscoveredModuleJsons(bool prettyPrint = true)
        {
            return WriteAllDiscoveredModuleJsons(GetDefaultRootAssetPath(), prettyPrint);
        }

        public static int WriteAllDiscoveredModuleJsons(string rootDirectory, bool prettyPrint = true)
        {
            rootDirectory = NormalizeAssetPath(rootDirectory);
            if (string.IsNullOrWhiteSpace(rootDirectory))
                rootDirectory = GetDefaultRootAssetPath();

            string absoluteRoot = PMR_ModulePath.ToAbsolutePath(rootDirectory);
            if (string.IsNullOrWhiteSpace(absoluteRoot) || !Directory.Exists(absoluteRoot))
                return 0;

            int written = 0;
            string[] files = Directory.GetFiles(absoluteRoot, "*.json", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                if (RewriteDocument(files[i], prettyPrint))
                    written++;
            }

            AssetDatabase.Refresh();
            return written;
        }

        public static string GetDefaultRootAssetPath()
        {
            return PMR_ModulePath.ModulesRootPath;
        }

        public static string NormalizeModuleRootFolder(string rootFolder, string moduleName)
        {
            rootFolder = NormalizeAssetPath(rootFolder).Trim().Trim('/');
            string fallback = BuildDefaultModuleRootFolder(moduleName);
            if (string.IsNullOrWhiteSpace(rootFolder))
                return fallback;

            if (Path.IsPathRooted(rootFolder))
                return fallback;

            if (string.Equals(rootFolder, PMR_ModulePath.ModulesFolderName, StringComparison.OrdinalIgnoreCase))
                return fallback;

            if (rootFolder.StartsWith(PMR_ModulePath.ModulesFolderName + "/", StringComparison.OrdinalIgnoreCase))
                rootFolder = rootFolder.Substring(PMR_ModulePath.ModulesFolderName.Length + 1);

            string[] segments = rootFolder.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i] == "." || segments[i] == "..")
                    return fallback;
            }

            if (rootFolder.IndexOf(':') >= 0)
                return fallback;

            return string.IsNullOrWhiteSpace(rootFolder) ? fallback : rootFolder;
        }

        public static string ResolveModuleRootAssetPath(string rootFolder, string moduleName)
        {
            return CombineAssetPath(PMR_ModulePath.ModulesRootPath, NormalizeModuleRootFolder(rootFolder, moduleName));
        }

        public static string BuildModuleNotice(string moduleName, string moduleRootPath, string description)
        {
            moduleName = NormalizeModuleName(moduleName);
            moduleRootPath = NormalizeAssetPath(moduleRootPath);
            string displayRoot = PMR_ModulePath.ToProjectRelativePath(moduleRootPath);
            if (!string.IsNullOrWhiteSpace(displayRoot))
            {
                const string marker = "/" + PMR_ModulePath.ModulesFolderName + "/";
                int index = displayRoot.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (index >= 0)
                    displayRoot = displayRoot.Substring(index + 1);
            }

            if (string.IsNullOrWhiteSpace(displayRoot))
                displayRoot = moduleRootPath;

            var builder = new StringBuilder();
            builder.AppendLine("# " + moduleName);
            builder.AppendLine();
            builder.AppendLine("\u6A21\u5757\u540D / \u663E\u793A\u540D: " + moduleName);
            builder.AppendLine("\u6A21\u5757\u6839\u76EE\u5F55: " + displayRoot);
            if (!string.IsNullOrWhiteSpace(description))
            {
                builder.AppendLine();
                builder.AppendLine("\u6A21\u5757\u63CF\u8FF0: " + description.Trim());
            }

            builder.AppendLine();
            builder.AppendLine(PMR_Text.ModuleCreatorPlannedFilesTitle + ":");
            List<string> plannedFiles = GetPlannedFiles(moduleName);
            for (int i = 0; i < plannedFiles.Count; i++)
                builder.AppendLine("- " + plannedFiles[i]);

            builder.AppendLine();
            builder.AppendLine("\u8BF4\u660E: \u8FD9\u4E2A\u521B\u5EFA\u5668\u751F\u6210\u53EF\u7F16\u8F91\u7684\u6A21\u5757\u9AA8\u67B6\u3002\u8BF7\u6839\u636E\u6A21\u5757\u9700\u6C42\u8865\u5145\u7CFB\u7EDF\u3001\u670D\u52A1\u548C\u8D44\u4EA7\u3002");
            return builder.ToString();
        }

        public static List<string> GetPlannedFiles(string moduleName)
        {
            moduleName = NormalizeModuleName(moduleName);
            return new List<string>
            {
                "Editor/PMR_" + moduleName + "Module.cs",
                "Editor/PMR_" + moduleName + "ModuleEditor.cs",
                "PMR." + moduleName + "Module.json",
                "README.md"
            };
        }

        public static GenerationResult GenerateModule(string moduleName, string rootFolder,
            string description, bool overwriteExisting)
        {
            ModuleCreationOptions options = CreateDefaultOptions(moduleName);
            options.Description = description;
            return GenerateModuleWithOptions(moduleName, rootFolder, options, overwriteExisting);
        }

        public static GenerationResult GenerateModuleWithOptions(string moduleName, string rootFolder,
            ModuleCreationOptions options, bool overwriteExisting)
        {
            var result = new GenerationResult();
            string stem = NormalizeModuleName(moduleName);
            options = NormalizeOptions(stem, options);
            string normalizedRoot = NormalizeModuleRootFolder(rootFolder, stem);
            string moduleRoot = ResolveModuleRootAssetPath(normalizedRoot, stem);
            result.ModuleRootPath = moduleRoot;

            if (!IsPathInsideModulesRoot(moduleRoot))
            {
                result.Error = "The module folder must remain under the PMR Modules directory.";
                return result;
            }

            string absoluteRoot = PMR_ModulePath.ToAbsolutePath(moduleRoot);
            if (string.IsNullOrWhiteSpace(absoluteRoot))
            {
                result.Error = "The module folder could not be resolved.";
                return result;
            }

            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Editor/PMR_" + stem + "Module.cs", BuildModuleSource(stem) },
                { "Editor/PMR_" + stem + "ModuleEditor.cs", BuildEditorSource(stem) },
                { "PMR." + stem + "Module.json", BuildModuleJsonWithOptions(stem, options) },
                { "README.md", BuildModuleNotice(stem, moduleRoot, options.Description) }
            };

            foreach (KeyValuePair<string, string> file in files)
            {
                string absolutePath = PMR_ModulePath.ResolvePath(absoluteRoot, file.Key);
                if (!overwriteExisting && File.Exists(absolutePath))
                {
                    result.Error = "A generated file already exists: " + PMR_ModulePath.ToProjectRelativePath(absolutePath);
                    return result;
                }
            }

            try
            {
                Directory.CreateDirectory(absoluteRoot);
                foreach (KeyValuePair<string, string> file in files)
                {
                    string absolutePath = PMR_ModulePath.ResolvePath(absoluteRoot, file.Key);
                    string directory = Path.GetDirectoryName(absolutePath);
                    if (!string.IsNullOrWhiteSpace(directory))
                        Directory.CreateDirectory(directory);
                    File.WriteAllText(absolutePath, file.Value ?? string.Empty, Encoding.UTF8);
                    result.WrittenFiles.Add(PMR_ModulePath.ToProjectRelativePath(absolutePath));
                }

                // Creator-owned workspaces are user modules even though they live below
                // the framework's default Modules directory. Register the exact workspace
                // so the package manager places it in "My Modules".
                PMR_ModulePackageImporter.MarkCreatorWorkspace(moduleRoot);
                PMR_ModulePackageSourceStore.AddUserSource(moduleRoot);
                PMR_ModuleCatalogStore.SyncFromCurrentProject();
                result.Succeeded = true;
                AssetDatabase.Refresh();
                return result;
            }
            catch (Exception exception)
            {
                result.Error = exception.Message;
                return result;
            }
        }

        /// <summary>
        /// Adds PMR module metadata and the starter module type to an existing Unity
        /// folder without touching unrelated files in that folder.
        /// </summary>
        public static GenerationResult ConvertFolderToModule(string folderAssetPath, bool overwriteExisting)
        {
            var result = new GenerationResult();
            string folderPath = NormalizeAssetPath(folderAssetPath).TrimEnd('/');
            string absoluteFolder = PMR_ModulePath.ToAbsolutePath(folderPath);
            if (string.IsNullOrWhiteSpace(folderPath) || !IsAssetFolder(folderPath) ||
                string.IsNullOrWhiteSpace(absoluteFolder) || !Directory.Exists(absoluteFolder))
            {
                result.Error = "The selected item must be a Unity folder under Assets.";
                return result;
            }

            string stem = NormalizeModuleName(Path.GetFileName(absoluteFolder));
            ModuleCreationOptions options = CreateDefaultOptions(stem);
            string configName = "PMR." + stem + "Module.json";
            string configPath = PMR_ModulePath.ResolvePath(absoluteFolder, configName);
            string moduleSourcePath = PMR_ModulePath.ResolvePath(
                absoluteFolder, "Editor/PMR_" + stem + "Module.cs");
            result.ModuleRootPath = folderPath;

            if (!overwriteExisting && (File.Exists(configPath) || File.Exists(moduleSourcePath)))
            {
                result.Error = "A generated module file already exists in the selected folder.";
                return result;
            }

            try
            {
                string sourceDirectory = Path.GetDirectoryName(moduleSourcePath);
                if (!string.IsNullOrWhiteSpace(sourceDirectory))
                    Directory.CreateDirectory(sourceDirectory);
                File.WriteAllText(moduleSourcePath, BuildModuleSource(stem), Encoding.UTF8);
                File.WriteAllText(configPath, BuildModuleJsonWithOptions(stem, options), Encoding.UTF8);

                // Converted folders are user-owned workspaces so they appear in My Modules,
                // including folders outside the framework's built-in Modules directory.
                PMR_ModulePackageImporter.MarkCreatorWorkspace(folderPath);
                PMR_ModulePackageSourceStore.AddUserSource(folderPath);
                PMR_ModuleCatalogStore.SyncFromCurrentProject();
                result.WrittenFiles.Add(PMR_ModulePath.ToProjectRelativePath(moduleSourcePath));
                result.WrittenFiles.Add(PMR_ModulePath.ToProjectRelativePath(configPath));
                result.Succeeded = true;
                AssetDatabase.Refresh();
                return result;
            }
            catch (Exception exception)
            {
                result.Error = exception.Message;
                return result;
            }
        }

        public static string BuildModuleSource(string moduleName)
        {
            string stem = NormalizeModuleName(moduleName);
            // Generated module scripts must compile without a module-specific asmdef.
            // BaseModule is editor-assembly code and is therefore not available from
            // Unity's predefined assembly used by a bare Modules/<name>/Editor folder.
            return "using System;\n\nnamespace PMR.Editor\n{\n" +
                   "    /// <summary>Configuration and metadata for the " + stem + " module.</summary>\n" +
                   "    [Serializable]\n    public sealed class PMR_" + stem + "Module\n" +
                   "    {\n        // Add package-manager metadata fields here.\n    }\n}\n";
        }

        public static string BuildEditorSource(string moduleName)
        {
            string stem = NormalizeModuleName(moduleName);
            return "#if UNITY_EDITOR\nusing UnityEditor;\nusing UnityEngine;\n\nnamespace PMR.Editor\n{\n" +
                   "    /// <summary>Starter editor surface for the " + stem + " module.</summary>\n" +
                   "    public sealed class PMR_" + stem + "ModuleEditor : EditorWindow\n    {\n" +
                   "        [MenuItem(\"PMR_Framework/Modules/" + stem + "\")]\n" +
                   "        private static void Open()\n        {\n" +
                   "            GetWindow<PMR_" + stem + "ModuleEditor>(\"PMR " + stem + " Module\");\n        }\n\n" +
                   "        private void OnGUI()\n        {\n" +
                   "            EditorGUILayout.HelpBox(\"Add module-specific editor controls here. Module metadata is stored in the adjacent JSON file.\", MessageType.Info);\n        }\n" +
                   "    }\n}\n#endif\n";
        }

        public static string BuildModuleJson(string moduleName, string description = null)
        {
            ModuleCreationOptions options = CreateDefaultOptions(moduleName);
            options.Description = description;
            return BuildModuleJsonWithOptions(moduleName, options);
        }

        public static string BuildModuleJsonWithOptions(string moduleName, ModuleCreationOptions options)
        {
            string stem = NormalizeModuleName(moduleName);
            options = NormalizeOptions(stem, options);
            PMR_ModuleJsonDocument document = PMR_ModuleJsonDocument.Create(
                options.ModuleId,
                options.DisplayName,
                options.Version,
                options.FrameworkVersion,
                options.CodeType,
                options.CodeAssembly,
                options.RegistryId);
            document.packageManager.summary = options.Summary;
            document.packageManager.description = string.IsNullOrWhiteSpace(options.Description)
                ? "Generated PMR module scaffold."
                : options.Description;
            return JsonUtility.ToJson(document, true) + Environment.NewLine;
        }

        public static ModuleCreationOptions CreateDefaultOptions(string moduleName)
        {
            string stem = NormalizeModuleName(moduleName);
            string moduleId = "PMR." + stem;
            return new ModuleCreationOptions
            {
                ModuleId = moduleId,
                RegistryId = moduleId,
                DisplayName = stem + " Module",
                Version = "0.1.0",
                FrameworkVersion = string.Empty,
                CodeType = "PMR.Editor.PMR_" + stem + "Module",
                Summary = stem + " PMR module"
            };
        }

        public static string BuildDefaultModuleRootFolder(string moduleName)
        {
            moduleName = NormalizeModuleName(moduleName);
            return "PMR_" + moduleName;
        }

        public static string NormalizeModuleName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "Sample";

            value = value.Trim();
            if (value.StartsWith("PMR_", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(4);
            if (value.EndsWith("Module", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(0, value.Length - "Module".Length);

            var builder = new StringBuilder(value.Length);
            bool capitalize = true;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsLetterOrDigit(c))
                {
                    builder.Append(capitalize ? char.ToUpperInvariant(c) : c);
                    capitalize = false;
                }
                else
                {
                    capitalize = true;
                }
            }

            string result = builder.Length > 0 ? builder.ToString() : "Sample";
            if (!char.IsLetter(result[0]) && result[0] != '_')
                result = "M" + result;

            return result;
        }

        private static ModuleCreationOptions NormalizeOptions(string moduleName, ModuleCreationOptions options)
        {
            ModuleCreationOptions defaults = CreateDefaultOptions(moduleName);
            if (options == null)
                return defaults;

            return new ModuleCreationOptions
            {
                ModuleId = ValueOrDefault(options.ModuleId, defaults.ModuleId),
                RegistryId = ValueOrDefault(options.RegistryId, ValueOrDefault(options.ModuleId, defaults.RegistryId)),
                DisplayName = ValueOrDefault(options.DisplayName, defaults.DisplayName),
                Version = ValueOrDefault(options.Version, defaults.Version),
                FrameworkVersion = Trim(options.FrameworkVersion),
                CodeType = ValueOrDefault(options.CodeType, defaults.CodeType),
                CodeAssembly = Trim(options.CodeAssembly),
                Summary = ValueOrDefault(options.Summary, defaults.Summary),
                Description = Trim(options.Description)
            };
        }

        private static string ValueOrDefault(string value, string fallback)
        {
            value = Trim(value);
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }

        private static string Trim(string value)
        {
            return value == null ? string.Empty : value.Trim();
        }

        private static bool RewriteDocument(string path, bool prettyPrint)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            string json = File.ReadAllText(path);
            if (!PMR_ModuleJsonProtocol.TryParse(json, out PMR_ModuleJsonDocument document))
                return false;

            File.WriteAllText(path, JsonUtility.ToJson(document, prettyPrint));
            return true;
        }

        private static string CombineAssetPath(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left))
                return NormalizeAssetPath(right);
            if (string.IsNullOrWhiteSpace(right))
                return NormalizeAssetPath(left);
            return NormalizeAssetPath(Path.Combine(left, right));
        }

        private static string NormalizeAssetPath(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? string.Empty : path.Replace('\\', '/');
        }

        private static bool IsPathInsideModulesRoot(string path)
        {
            string root = NormalizeFullPath(PMR_ModulePath.ModulesRootPath).TrimEnd('/') + "/";
            string candidate = NormalizeFullPath(PMR_ModulePath.ToAbsolutePath(path)).TrimEnd('/') + "/";
            return !string.IsNullOrWhiteSpace(root) && candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAssetFolder(string path)
        {
            string assetsRoot = NormalizeFullPath(PMR_ModulePath.AssetsRootPath).TrimEnd('/') + "/";
            string candidate = NormalizeFullPath(PMR_ModulePath.ToAbsolutePath(path)).TrimEnd('/');
            return !string.IsNullOrWhiteSpace(candidate) &&
                   candidate.StartsWith(assetsRoot, StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(candidate, assetsRoot.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeFullPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;
            return NormalizeAssetPath(Path.GetFullPath(path));
        }
    }
}
