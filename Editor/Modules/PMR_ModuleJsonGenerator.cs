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
            public string Version;
            public string MinUnityVersion;
            public string GitUrl;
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

        public sealed class ModuleWorkspaceInfo
        {
            public string WorkspacePath;
            public string DisplayName;
            public readonly List<ModuleJsonFileInfo> JsonFiles = new List<ModuleJsonFileInfo>();
        }

        public sealed class ModuleJsonFileInfo
        {
            public string ConfigPath;
            public PMR_ModuleJsonDocument Document;
        }

        public sealed class ModuleJsonEdit
        {
            public string DisplayName;
            public string Version;
            public string MinUnityVersion;
            public string FrameworkVersion;
            public string GitUrl;
            public string Summary;
            public string Description;

            /// <summary>
            /// Replacement dependency list. Null leaves the existing dependencies untouched,
            /// so callers that only edit identity fields do not erase dependency metadata.
            /// </summary>
            public List<PMR_ModuleJsonDependency> Dependencies;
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
            builder.AppendLine("\u6A21\u5757\u540D: " + moduleName);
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
                "Editor/" + BuildModuleTypeName(moduleName) + ".cs",
                "Editor/" + BuildModuleEditorTypeName(moduleName) + ".cs",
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

            try
            {
                if (!TryWriteScaffoldFiles(
                        absoluteRoot,
                        BuildScaffoldFiles(stem, moduleRoot, options),
                        overwriteExisting,
                        result))
                    return result;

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
        /// Writes the same module scaffold as the creator into an existing Unity folder
        /// without touching unrelated files in that folder.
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

            if (!PMR_ModulePath.IsDirectModulesWorkspace(folderPath))
            {
                result.Error = "The module workspace must be a direct child of Modules.";
                return result;
            }

            string stem = NormalizeModuleName(Path.GetFileName(absoluteFolder));
            result.ModuleRootPath = folderPath;

            try
            {
                if (!TryWriteScaffoldFiles(
                        absoluteFolder,
                        BuildScaffoldFiles(stem, folderPath, CreateDefaultOptions(stem)),
                        overwriteExisting,
                        result))
                    return result;

                // Converted folders are user-owned workspaces so they appear in My Modules,
                // including folders outside the framework's built-in Modules directory.
                PMR_ModulePackageImporter.MarkCreatorWorkspace(folderPath);
                PMR_ModulePackageSourceStore.AddUserSource(folderPath);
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

        public static bool AnyPlannedFileExists(string folderAssetPath, string moduleName)
        {
            string absoluteFolder = PMR_ModulePath.ToAbsolutePath(
                NormalizeAssetPath(folderAssetPath).TrimEnd('/'));
            if (string.IsNullOrWhiteSpace(absoluteFolder))
                return false;

            List<string> plannedFiles = GetPlannedFiles(moduleName);
            for (int i = 0; i < plannedFiles.Count; i++)
            {
                if (File.Exists(PMR_ModulePath.ResolvePath(absoluteFolder, plannedFiles[i])))
                    return true;
            }

            return false;
        }

        public static string BuildModuleSource(string moduleName)
        {
            string stem = NormalizeModuleName(moduleName);
            string typeName = BuildModuleTypeName(stem);
            // Generated module scripts must compile without a module-specific asmdef.
            // BaseModule is editor-assembly code and is therefore not available from
            // Unity's predefined assembly used by a bare Modules/<name>/Editor folder.
            return "using System;\n\nnamespace PMR.Editor\n{\n" +
                   "    /// <summary>Configuration and metadata for the " + stem + " module.</summary>\n" +
                   "    [Serializable]\n    public sealed class " + typeName + "\n" +
                   "    {\n        // Add package-manager metadata fields here.\n    }\n}\n";
        }

        public static string BuildEditorSource(string moduleName)
        {
            string stem = NormalizeModuleName(moduleName);
            string editorTypeName = BuildModuleEditorTypeName(stem);
            return "#if UNITY_EDITOR\nusing UnityEditor;\nusing UnityEngine;\n\nnamespace PMR.Editor\n{\n" +
                   "    /// <summary>Starter editor surface for the " + stem + " module.</summary>\n" +
                   "    public sealed class " + editorTypeName + " : EditorWindow\n    {\n" +
                   "        [MenuItem(\"PMR_Framework/Modules/" + stem + "\", false, 10000)]\n" +
                   "        private static void Open()\n        {\n" +
                   "            GetWindow<" + editorTypeName + ">(\"" + stem + "\");\n        }\n\n" +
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
            if (!PMR_ModuleUnityCompatibility.ValidateDeclaration(options.MinUnityVersion, out string versionError))
                throw new ArgumentException(versionError, nameof(options));
            string moduleId = BuildModuleId(stem);
            PMR_ModuleJsonDocument document = PMR_ModuleJsonDocument.Create(
                moduleId,
                stem,
                options.Version,
                PMR_Framework.Version,
                BuildCodeType(stem),
                stem,
                moduleId,
                options.GitUrl,
                options.MinUnityVersion);
            document.packageManager.summary = options.Summary;
            document.packageManager.description = string.IsNullOrWhiteSpace(options.Description)
                ? "Generated PMR module scaffold."
                : options.Description;
            return JsonUtility.ToJson(document, true) + Environment.NewLine;
        }

        public static List<ModuleWorkspaceInfo> DiscoverWorkspaces()
        {
            return DiscoverWorkspaces(null);
        }

        public static List<ModuleWorkspaceInfo> DiscoverWorkspaces(IEnumerable<string> extraWorkspacePaths)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var workspaces = new List<ModuleWorkspaceInfo>();

            string modulesRoot = GetDefaultRootAssetPath();
            string absoluteModulesRoot = PMR_ModulePath.ToAbsolutePath(modulesRoot);
            if (!string.IsNullOrWhiteSpace(absoluteModulesRoot) && Directory.Exists(absoluteModulesRoot))
            {
                try
                {
                    string[] children = Directory.GetDirectories(absoluteModulesRoot);
                    for (int i = 0; i < children.Length; i++)
                        TryAddWorkspace(workspaces, seen, children[i], false);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[PMR_ModuleJsonGenerator] Failed to list module workspaces: " + exception.Message);
                }
            }

            if (extraWorkspacePaths != null)
            {
                foreach (string extraPath in extraWorkspacePaths)
                    TryAddWorkspace(workspaces, seen, extraPath, true);
            }

            for (int i = 0; i < workspaces.Count; i++)
            {
                ModuleWorkspaceInfo workspace = workspaces[i];
                workspace.JsonFiles.AddRange(FindModuleJsonFiles(workspace.WorkspacePath));
            }

            workspaces.Sort(CompareWorkspaces);
            return workspaces;
        }

        public static List<ModuleJsonFileInfo> FindModuleJsonFiles(string workspacePath)
        {
            var result = new List<ModuleJsonFileInfo>();
            string absoluteWorkspace = PMR_ModulePath.ToAbsolutePath(workspacePath);
            if (string.IsNullOrWhiteSpace(absoluteWorkspace) || !Directory.Exists(absoluteWorkspace))
                return result;

            var files = new List<string>();
            try
            {
                CollectJsonFiles(absoluteWorkspace, files);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModuleJsonGenerator] Failed to scan workspace JSON: " + exception.Message);
                return result;
            }

            for (int i = 0; i < files.Count; i++)
            {
                if (!TryLoadModuleJson(files[i], out PMR_ModuleJsonDocument document))
                    continue;

                result.Add(new ModuleJsonFileInfo
                {
                    ConfigPath = ToProjectPath(files[i]),
                    Document = document
                });
            }

            result.Sort((left, right) => CompareJsonFiles(absoluteWorkspace, left, right));
            return result;
        }

        public static bool TryLoadModuleJson(string path, out PMR_ModuleJsonDocument document)
        {
            document = null;
            string absolutePath = PMR_ModulePath.ToAbsolutePath(path);
            if (string.IsNullOrWhiteSpace(absolutePath) || !File.Exists(absolutePath))
                return false;

            string json = File.ReadAllText(absolutePath);
            if (!PMR_ModuleJsonProtocol.TryParse(json, out document) || document == null || document.module == null)
            {
                document = null;
                return false;
            }

            if (document.packageManager == null)
                document.packageManager = new PMR_ModuleJsonPackageManager();
            return true;
        }

        public static bool TryWriteModuleJson(string path, PMR_ModuleJsonDocument document, out string error,
            bool prettyPrint = true)
        {
            error = string.Empty;
            if (document == null || document.module == null)
            {
                error = "The module JSON document is missing.";
                return false;
            }

            if (!PMR_ModuleJsonProtocol.IsProtocol(document.protocol))
            {
                error = "The module JSON protocol is invalid.";
                return false;
            }

            if (!PMR_ModuleUnityCompatibility.ValidateDeclaration(document.module.minUnityVersion, out error))
                return false;
            document.protocolVersion = PMR_ModuleJsonProtocol.ProtocolVersion;

            string absolutePath = PMR_ModulePath.ToAbsolutePath(path);
            if (string.IsNullOrWhiteSpace(absolutePath))
            {
                error = "The module JSON path could not be resolved.";
                return false;
            }

            try
            {
                string directory = Path.GetDirectoryName(absolutePath);
                if (!string.IsNullOrWhiteSpace(directory))
                    Directory.CreateDirectory(directory);

                if (document.packageManager == null)
                    document.packageManager = new PMR_ModuleJsonPackageManager();

                File.WriteAllText(
                    absolutePath,
                    JsonUtility.ToJson(document, prettyPrint) + Environment.NewLine,
                    Encoding.UTF8);
                PMR_ModuleCatalogStore.SyncFromCurrentProject();
                AssetDatabase.Refresh();
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        public static bool TryApplyModuleJsonEdit(string path, ModuleJsonEdit edit, out string error)
        {
            error = string.Empty;
            if (!TryLoadModuleJson(path, out PMR_ModuleJsonDocument document))
            {
                error = "The selected file is not a PMR module JSON config.";
                return false;
            }

            ApplyModuleJsonEdit(document, edit);
            return TryWriteModuleJson(path, document, out error);
        }

        public static void ApplyModuleJsonEdit(PMR_ModuleJsonDocument document, ModuleJsonEdit edit)
        {
            if (document == null || document.module == null || edit == null)
                return;

            if (document.packageManager == null)
                document.packageManager = new PMR_ModuleJsonPackageManager();

            document.module.displayName = Trim(edit.DisplayName);
            document.module.version = Trim(edit.Version);
            document.module.frameworkVersion = Trim(edit.FrameworkVersion);
            if (edit.MinUnityVersion != null)
                document.module.minUnityVersion = Trim(edit.MinUnityVersion);
            document.module.gitUrl = Trim(edit.GitUrl);
            document.packageManager.summary = Trim(edit.Summary);
            document.packageManager.description = Trim(edit.Description);

            // A null list means "leave dependencies as authored"; only an explicit list replaces them.
            if (edit.Dependencies != null)
                document.module.dependencies = NormalizeDependencies(edit.Dependencies);
        }

        /// <summary>
        /// Cleans an authored dependency list: trims ids, drops empty rows, removes duplicates,
        /// drops self-references, and normalizes versions.
        /// </summary>
        public static List<PMR_ModuleJsonDependency> NormalizeDependencies(
            IEnumerable<PMR_ModuleJsonDependency> dependencies,
            string ownerId = null)
        {
            var result = new List<PMR_ModuleJsonDependency>();
            if (dependencies == null)
                return result;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string owner = string.IsNullOrWhiteSpace(ownerId) ? null : ownerId.Trim();

            foreach (PMR_ModuleJsonDependency dependency in dependencies)
            {
                if (dependency == null || string.IsNullOrWhiteSpace(dependency.id))
                    continue;

                string id = dependency.id.Trim();
                if (owner != null && string.Equals(id, owner, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!seen.Add(id))
                    continue;

                result.Add(new PMR_ModuleJsonDependency
                {
                    id = id,
                    version = Trim(dependency.version),
                    optional = dependency.optional
                });
            }

            return result;
        }

        public static ModuleCreationOptions CreateDefaultOptions(string moduleName)
        {
            string stem = NormalizeModuleName(moduleName);
            return new ModuleCreationOptions
            {
                Version = "0.1.0",
                MinUnityVersion = Application.unityVersion,
                Summary = stem + " PMR module"
            };
        }

        public static string BuildModuleId(string moduleName)
        {
            return "PMR." + NormalizeModuleName(moduleName);
        }

        public static string BuildModuleTypeName(string moduleName)
        {
            return "PMR_" + NormalizeModuleName(moduleName) + "Module";
        }

        public static string BuildModuleEditorTypeName(string moduleName)
        {
            return "PMR_" + NormalizeModuleName(moduleName) + "ModuleEditor";
        }

        private static string BuildCodeType(string moduleName)
        {
            return "PMR.Editor." + BuildModuleTypeName(moduleName);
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

        private static Dictionary<string, string> BuildScaffoldFiles(
            string moduleName, string moduleRootPath, ModuleCreationOptions options)
        {
            string stem = NormalizeModuleName(moduleName);
            options = NormalizeOptions(stem, options);
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Editor/" + BuildModuleTypeName(stem) + ".cs", BuildModuleSource(stem) },
                { "Editor/" + BuildModuleEditorTypeName(stem) + ".cs", BuildEditorSource(stem) },
                { "PMR." + stem + "Module.json", BuildModuleJsonWithOptions(stem, options) },
                { "README.md", BuildModuleNotice(stem, moduleRootPath, options.Description) }
            };
        }

        private static bool TryWriteScaffoldFiles(
            string absoluteRoot,
            Dictionary<string, string> files,
            bool overwriteExisting,
            GenerationResult result)
        {
            foreach (KeyValuePair<string, string> file in files)
            {
                string absolutePath = PMR_ModulePath.ResolvePath(absoluteRoot, file.Key);
                if (!overwriteExisting && File.Exists(absolutePath))
                {
                    result.Error = "A generated file already exists: " +
                                   PMR_ModulePath.ToProjectRelativePath(absolutePath);
                    return false;
                }
            }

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

            return true;
        }

        private static ModuleCreationOptions NormalizeOptions(string moduleName, ModuleCreationOptions options)
        {
            ModuleCreationOptions defaults = CreateDefaultOptions(moduleName);
            if (options == null)
                return defaults;

            return new ModuleCreationOptions
            {
                Version = ValueOrDefault(options.Version, defaults.Version),
                MinUnityVersion = options.MinUnityVersion == null ? defaults.MinUnityVersion : Trim(options.MinUnityVersion),
                GitUrl = Trim(options.GitUrl),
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

        private static void TryAddWorkspace(
            List<ModuleWorkspaceInfo> workspaces,
            HashSet<string> seen,
            string workspacePath,
            bool allowInsideExisting)
        {
            string absolutePath = NormalizeFullPath(PMR_ModulePath.ToAbsolutePath(workspacePath));
            if (string.IsNullOrWhiteSpace(absolutePath) || !Directory.Exists(absolutePath))
                return;
            if (!IsAssetFolder(absolutePath))
                return;

            string modulesRoot = NormalizeFullPath(PMR_ModulePath.ModulesRootPath).TrimEnd('/');
            if (string.Equals(absolutePath, modulesRoot, StringComparison.OrdinalIgnoreCase))
                return;

            string key = absolutePath.TrimEnd('/');
            if (!seen.Add(key))
                return;

            if (!allowInsideExisting)
            {
                for (int i = 0; i < workspaces.Count; i++)
                {
                    string existing = NormalizeFullPath(PMR_ModulePath.ToAbsolutePath(workspaces[i].WorkspacePath))
                        .TrimEnd('/');
                    if (IsPathInside(key, existing) || IsPathInside(existing, key))
                        return;
                }
            }

            workspaces.Add(new ModuleWorkspaceInfo
            {
                WorkspacePath = ToProjectPath(absolutePath),
                DisplayName = Path.GetFileName(absolutePath)
            });
        }

        private static void CollectJsonFiles(string directory, List<string> files)
        {
            string[] jsonFiles = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < jsonFiles.Length; i++)
                files.Add(jsonFiles[i]);

            string[] children = Directory.GetDirectories(directory);
            for (int i = 0; i < children.Length; i++)
            {
                string name = Path.GetFileName(children[i]);
                if (IsSkippedDirectory(name))
                    continue;
                CollectJsonFiles(children[i], files);
            }
        }

        private static bool IsSkippedDirectory(string name)
        {
            return string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Library", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Temp", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Obj", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "node_modules", StringComparison.OrdinalIgnoreCase);
        }

        private static int CompareWorkspaces(ModuleWorkspaceInfo left, ModuleWorkspaceInfo right)
        {
            string leftName = left != null ? left.DisplayName : string.Empty;
            string rightName = right != null ? right.DisplayName : string.Empty;
            int name = string.Compare(leftName, rightName, StringComparison.OrdinalIgnoreCase);
            if (name != 0)
                return name;
            return string.Compare(
                left != null ? left.WorkspacePath : string.Empty,
                right != null ? right.WorkspacePath : string.Empty,
                StringComparison.OrdinalIgnoreCase);
        }

        private static int CompareJsonFiles(string workspacePath, ModuleJsonFileInfo left, ModuleJsonFileInfo right)
        {
            string leftPath = left != null ? PMR_ModulePath.ToAbsolutePath(left.ConfigPath) : string.Empty;
            string rightPath = right != null ? PMR_ModulePath.ToAbsolutePath(right.ConfigPath) : string.Empty;
            bool leftRoot = IsDirectChildFile(workspacePath, leftPath);
            bool rightRoot = IsDirectChildFile(workspacePath, rightPath);
            if (leftRoot != rightRoot)
                return leftRoot ? -1 : 1;

            bool leftPreferred = IsPreferredModuleJsonName(leftPath);
            bool rightPreferred = IsPreferredModuleJsonName(rightPath);
            if (leftPreferred != rightPreferred)
                return leftPreferred ? -1 : 1;

            return string.Compare(
                Path.GetFileName(leftPath),
                Path.GetFileName(rightPath),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPreferredModuleJsonName(string path)
        {
            string fileName = Path.GetFileName(path);
            return !string.IsNullOrWhiteSpace(fileName) &&
                   fileName.StartsWith("PMR.", StringComparison.OrdinalIgnoreCase) &&
                   fileName.EndsWith("Module.json", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDirectChildFile(string directory, string filePath)
        {
            string parent = NormalizeFullPath(Path.GetDirectoryName(filePath)).TrimEnd('/');
            string root = NormalizeFullPath(directory).TrimEnd('/');
            return !string.IsNullOrWhiteSpace(parent) &&
                   string.Equals(parent, root, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPathInside(string candidate, string root)
        {
            string prefix = (root ?? string.Empty).TrimEnd('/') + "/";
            return !string.IsNullOrWhiteSpace(candidate) &&
                   candidate.TrimEnd('/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static string ToProjectPath(string path)
        {
            string projectRelative = PMR_ModulePath.ToProjectRelativePath(path);
            return string.IsNullOrWhiteSpace(projectRelative) ? NormalizeAssetPath(path) : projectRelative;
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
