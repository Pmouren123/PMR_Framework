using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PMR;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public sealed class PMR_ModulePackageSource
    {
        public string Id;
        public string DisplayName;
        public string RootPath;
        public string GitUrl;
        public string GitCachePath;
        public bool BuiltIn;
        public bool IsGitSource;
        public bool IsOfficial;
    }

    public sealed class PMR_ModulePackageInfo
    {
        public PMR_ModulePackageSource Source;
        public string ConfigPath;
        public string WorkspacePath;
        public string AssetPath;
        public string RawJson;
        public PMR_ModuleJsonDocument Document;
        public Type CodeType;
        public PMR_ModulePackageOwnership LocalOwnership;
        public PMR_ModulePackageAcquisition LocalAcquisition;
        public string ImportGitUrl;
        public List<string> RegistryDescriptionParagraphs = new List<string>();
        public bool IsRegistryRegistration;

        public string ModuleId => Document?.module?.id ?? string.Empty;
        public string RegistryId => Document?.module?.registryId ?? string.Empty;
        public string PackageName => string.Empty;
        public string DisplayName => Document?.module?.displayName ?? ModuleId;
        public string PackageSummary => Document?.packageManager?.summary ?? string.Empty;
        public string PackageDescription => Document?.packageManager?.description ?? string.Empty;
        public string Version => Document?.module?.version ?? string.Empty;
        public string FrameworkVersion => Document?.module?.frameworkVersion ?? string.Empty;
        public string MinUnityVersion => Document?.module?.minUnityVersion ?? string.Empty;
        /// <summary>
        /// Git URL from the module JSON, then import origin, then the official/source registry.
        /// </summary>
        public string GitPath
        {
            get
            {
                string declared = Document?.module?.gitUrl;
                if (!string.IsNullOrWhiteSpace(declared))
                    return declared.Trim();
                if (!string.IsNullOrWhiteSpace(ImportGitUrl))
                    return ImportGitUrl;
                if (Source != null && !string.IsNullOrWhiteSpace(Source.GitUrl))
                    return Source.GitUrl;
                return string.Empty;
            }
        }
        public bool Enabled => true;
        public bool HasCode => CodeType != null;
        public bool HasAsset => !string.IsNullOrWhiteSpace(AssetPath);

        /// <summary>Declared module dependencies, never null.</summary>
        public List<PMR_ModuleJsonDependency> Dependencies =>
            Document?.module?.dependencies ?? EmptyDependencies;

        public bool HasDependencies => Dependencies.Count > 0;

        private static readonly List<PMR_ModuleJsonDependency> EmptyDependencies =
            new List<PMR_ModuleJsonDependency>();

        public string RegistrationId
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(ModuleId)) return ModuleId;
                return RegistryId;
            }
        }
    }

    public enum PMR_ModulePackageOwnership
    {
        Unknown,
        Official,
        User
    }

    public enum PMR_ModulePackageAcquisition
    {
        Unknown,
        BuiltIn,
        Creator,
        ExternalImport
    }

    [Serializable]
    internal sealed class PMR_ModulePackageImportOriginDocument
    {
        public List<PMR_ModulePackageImportOriginEntry> workspaces =
            new List<PMR_ModulePackageImportOriginEntry>();
    }

    [Serializable]
    internal sealed class PMR_ModulePackageImportOriginEntry
    {
        public string workspacePath;
        public string ownership;
        public string acquisition;
        public string sourceGitUrl;
    }

    internal static class PMR_ModulePackageImportOriginStore
    {
        private const string OfficialValue = "official";
        private const string UserValue = "user";
        private const string BuiltInValue = "built-in";
        private const string CreatorValue = "creator";
        private const string ExternalImportValue = "external-import";

        private static string StorePath => PMR_ModulePackagePathUtility.NormalizePath(Path.Combine(
            Directory.GetParent(Application.dataPath).FullName,
            "ProjectSettings",
            "PMRModuleImportOrigins.json"));

        public static PMR_ModulePackageOwnership Get(string workspacePath)
        {
            string normalizedPath = NormalizeWorkspacePath(workspacePath);
            if (string.IsNullOrWhiteSpace(normalizedPath))
                return PMR_ModulePackageOwnership.Unknown;

            PMR_ModulePackageImportOriginDocument document = Load();
            PMR_ModulePackageImportOriginEntry entry = FindClosestEntry(document, normalizedPath);
            if (entry == null)
                return PMR_ModulePackageOwnership.Unknown;

            if (string.Equals(entry.ownership, OfficialValue, StringComparison.OrdinalIgnoreCase))
                return PMR_ModulePackageOwnership.Official;
            if (string.Equals(entry.ownership, UserValue, StringComparison.OrdinalIgnoreCase))
                return PMR_ModulePackageOwnership.User;

            return PMR_ModulePackageOwnership.Unknown;
        }

        public static string GetGitUrl(string workspacePath)
        {
            string normalizedPath = NormalizeWorkspacePath(workspacePath);
            if (string.IsNullOrWhiteSpace(normalizedPath))
                return string.Empty;

            PMR_ModulePackageImportOriginDocument document = Load();
            PMR_ModulePackageImportOriginEntry entry = FindClosestEntry(document, normalizedPath);
            return entry != null ? entry.sourceGitUrl ?? string.Empty : string.Empty;
        }

        public static PMR_ModulePackageAcquisition GetAcquisition(string workspacePath)
        {
            string normalizedPath = NormalizeWorkspacePath(workspacePath);
            if (string.IsNullOrWhiteSpace(normalizedPath))
                return PMR_ModulePackageAcquisition.Unknown;

            PMR_ModulePackageImportOriginDocument document = Load();
            PMR_ModulePackageImportOriginEntry entry = FindClosestEntry(document, normalizedPath);
            if (entry == null)
                return PMR_ModulePackageAcquisition.Unknown;

            if (string.Equals(entry.acquisition, ExternalImportValue, StringComparison.OrdinalIgnoreCase))
                return PMR_ModulePackageAcquisition.ExternalImport;
            if (string.Equals(entry.acquisition, CreatorValue, StringComparison.OrdinalIgnoreCase))
                return PMR_ModulePackageAcquisition.Creator;
            if (string.Equals(entry.acquisition, BuiltInValue, StringComparison.OrdinalIgnoreCase))
                return PMR_ModulePackageAcquisition.BuiltIn;

            return PMR_ModulePackageAcquisition.Unknown;
        }

        public static bool Set(
            string workspacePath,
            PMR_ModulePackageOwnership ownership,
            PMR_ModulePackageAcquisition acquisition,
            string sourceGitUrl = null)
        {
            if (ownership == PMR_ModulePackageOwnership.Unknown)
                return false;

            string normalizedPath = NormalizeWorkspacePath(workspacePath);
            if (string.IsNullOrWhiteSpace(normalizedPath))
                return false;

            PMR_ModulePackageImportOriginDocument document = Load();
            PMR_ModulePackageImportOriginEntry target = null;
            for (int i = 0; i < document.workspaces.Count; i++)
            {
                PMR_ModulePackageImportOriginEntry entry = document.workspaces[i];
                if (entry != null && string.Equals(NormalizeWorkspacePath(entry.workspacePath), normalizedPath,
                        StringComparison.OrdinalIgnoreCase))
                {
                    target = entry;
                    break;
                }
            }

            if (target == null)
            {
                target = new PMR_ModulePackageImportOriginEntry();
                document.workspaces.Add(target);
            }

            target.workspacePath = PMR_ModulePackagePathUtility.ToAssetOrAbsolutePath(normalizedPath);
            target.ownership = ownership == PMR_ModulePackageOwnership.Official ? OfficialValue : UserValue;
            target.acquisition = acquisition == PMR_ModulePackageAcquisition.ExternalImport
                ? ExternalImportValue
                : (acquisition == PMR_ModulePackageAcquisition.Creator ? CreatorValue : BuiltInValue);
            target.sourceGitUrl = sourceGitUrl ?? string.Empty;
            return Save(document);
        }

        public static void Remove(string workspacePath)
        {
            string normalizedPath = NormalizeWorkspacePath(workspacePath);
            if (string.IsNullOrWhiteSpace(normalizedPath))
                return;

            PMR_ModulePackageImportOriginDocument document = Load();
            int removed = document.workspaces.RemoveAll(entry => entry != null &&
                string.Equals(NormalizeWorkspacePath(entry.workspacePath), normalizedPath,
                    StringComparison.OrdinalIgnoreCase));
            if (removed > 0)
                Save(document);
        }

        private static PMR_ModulePackageImportOriginDocument Load()
        {
            if (!File.Exists(StorePath))
                return new PMR_ModulePackageImportOriginDocument();

            try
            {
                PMR_ModulePackageImportOriginDocument document =
                    JsonUtility.FromJson<PMR_ModulePackageImportOriginDocument>(File.ReadAllText(StorePath));
                if (document == null)
                    document = new PMR_ModulePackageImportOriginDocument();
                if (document.workspaces == null)
                    document.workspaces = new List<PMR_ModulePackageImportOriginEntry>();
                return document;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModulePackageImportOriginStore] Failed to load import origins: " +
                                 exception.Message);
                return new PMR_ModulePackageImportOriginDocument();
            }
        }

        private static bool Save(PMR_ModulePackageImportOriginDocument document)
        {
            try
            {
                string directory = Path.GetDirectoryName(StorePath);
                if (!string.IsNullOrWhiteSpace(directory))
                    Directory.CreateDirectory(directory);
                File.WriteAllText(StorePath, JsonUtility.ToJson(document, true));
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModulePackageImportOriginStore] Failed to save import origins: " +
                                 exception.Message);
                return false;
            }
        }

        private static PMR_ModulePackageImportOriginEntry FindClosestEntry(
            PMR_ModulePackageImportOriginDocument document,
            string normalizedPath)
        {
            PMR_ModulePackageImportOriginEntry closest = null;
            int closestLength = -1;
            if (document == null || document.workspaces == null)
                return null;

            for (int i = 0; i < document.workspaces.Count; i++)
            {
                PMR_ModulePackageImportOriginEntry entry = document.workspaces[i];
                string entryPath = entry != null ? NormalizeWorkspacePath(entry.workspacePath) : string.Empty;
                if (string.IsNullOrWhiteSpace(entryPath))
                    continue;

                bool matches = string.Equals(entryPath, normalizedPath, StringComparison.OrdinalIgnoreCase) ||
                               normalizedPath.StartsWith(entryPath.TrimEnd('/') + "/",
                                   StringComparison.OrdinalIgnoreCase);
                if (matches && entryPath.Length > closestLength)
                {
                    closest = entry;
                    closestLength = entryPath.Length;
                }
            }

            return closest;
        }

        private static string NormalizeWorkspacePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            try
            {
                string absolutePath = PMR_ModulePackagePathUtility.ToAbsolutePath(path);
                return PMR_ModulePackagePathUtility.NormalizePath(Path.GetFullPath(absolutePath)).TrimEnd('/');
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }
    }

    public static class PMR_ModulePackageSourceStore
    {
        private const string EditorPrefsKey = "PMR.ModulePackageSources";

        public static List<string> LoadUserSources()
        {
            return Load().sources;
        }

        public static List<GitSource> LoadGitSources()
        {
            return Load().gitSources;
        }

        public static SourceList Load()
        {
            string json = EditorPrefs.GetString(EditorPrefsKey, string.Empty);
            if (string.IsNullOrWhiteSpace(json))
                return new SourceList();

            try
            {
                SourceList list = JsonUtility.FromJson<SourceList>(json);
                if (list == null)
                    return new SourceList();

                if (list.sources == null)
                    list.sources = new List<string>();
                if (list.gitSources == null)
                    list.gitSources = new List<GitSource>();

                return list;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PMR_ModulePackageSourceStore] Failed to load package sources: " + exception.Message);
                return new SourceList();
            }
        }

        public static void SaveUserSources(List<string> sources)
        {
            SourceList list = Load();
            list.sources = sources ?? new List<string>();
            Save(list);
        }

        public static void Save(SourceList list)
        {
            if (list == null)
                list = new SourceList();
            if (list.sources == null)
                list.sources = new List<string>();
            if (list.gitSources == null)
                list.gitSources = new List<GitSource>();

            EditorPrefs.SetString(EditorPrefsKey, JsonUtility.ToJson(list, true));
        }

        public static bool AddUserSource(string path)
        {
            path = PMR_ModulePackagePathUtility.NormalizePath(path);
            if (string.IsNullOrWhiteSpace(path)) return false;

            List<string> sources = LoadUserSources();
            for (int i = 0; i < sources.Count; i++)
            {
                if (string.Equals(PMR_ModulePackagePathUtility.NormalizePath(sources[i]), path,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            sources.Add(path);
            SaveUserSources(sources);
            return true;
        }

        public static bool AddGitSource(string gitUrl, out GitSource source)
        {
            source = null;
            gitUrl = NormalizeGitUrl(gitUrl);
            if (string.IsNullOrWhiteSpace(gitUrl)) return false;

            SourceList list = Load();
            for (int i = 0; i < list.gitSources.Count; i++)
            {
                GitSource existing = list.gitSources[i];
                if (existing != null && string.Equals(NormalizeGitUrl(existing.gitUrl), gitUrl,
                        StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(existing.cachePath))
                    {
                        existing.cachePath = GetGitCachePath(gitUrl);
                        Save(list);
                    }

                    source = existing;
                    return false;
                }
            }

            source = new GitSource
            {
                gitUrl = gitUrl,
                cachePath = GetGitCachePath(gitUrl)
            };
            list.gitSources.Add(source);
            Save(list);
            return true;
        }

        public static bool RemoveGitSource(string gitUrl)
        {
            gitUrl = NormalizeGitUrl(gitUrl);
            if (string.IsNullOrWhiteSpace(gitUrl)) return false;

            SourceList list = Load();
            int removed = list.gitSources.RemoveAll(source => source != null &&
                                                              string.Equals(NormalizeGitUrl(source.gitUrl), gitUrl,
                                                                  StringComparison.OrdinalIgnoreCase));
            if (removed <= 0) return false;

            Save(list);
            return true;
        }

        public static string GetGitCachePath(string gitUrl)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return PMR_ModulePackagePathUtility.NormalizePath(Path.Combine(
                projectRoot,
                "Library",
                "PMRModulePackageSources",
                GetStableSourceFolderName(gitUrl)));
        }

        private static string NormalizeGitUrl(string gitUrl)
        {
            return string.IsNullOrWhiteSpace(gitUrl) ? string.Empty : gitUrl.Trim();
        }

        private static string GetStableSourceFolderName(string gitUrl)
        {
            string name = gitUrl;
            int slash = name.LastIndexOf('/');
            if (slash >= 0 && slash < name.Length - 1)
                name = name.Substring(slash + 1);
            if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);

            var builder = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                builder.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            }

            string prefix = builder.Length > 0 ? builder.ToString() : "source";
            return prefix + "-" + GetShortHash(gitUrl);
        }

        private static string GetShortHash(string value)
        {
            using (SHA256 sha256 = SHA256.Create())
            {
                byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(value ?? string.Empty));
                var builder = new StringBuilder(12);
                for (int i = 0; i < 6 && i < hash.Length; i++)
                    builder.Append(hash[i].ToString("x2"));
                return builder.ToString();
            }
        }

        public static bool RemoveUserSource(string path)
        {
            path = PMR_ModulePackagePathUtility.NormalizePath(path);
            if (string.IsNullOrWhiteSpace(path)) return false;

            List<string> sources = LoadUserSources();
            int removed = sources.RemoveAll(source => string.Equals(
                PMR_ModulePackagePathUtility.NormalizePath(source),
                path,
                StringComparison.OrdinalIgnoreCase));

            if (removed <= 0) return false;

            SaveUserSources(sources);
            return true;
        }

        [Serializable]
        public sealed class SourceList
        {
            public List<string> sources = new List<string>();
            public List<GitSource> gitSources = new List<GitSource>();
        }

        [Serializable]
        public sealed class GitSource
        {
            public string gitUrl;
            public string cachePath;
        }
    }

    public static class PMR_ModulePackageGit
    {
        public static string GetWorkingPath(PMR_ModulePackageSourceStore.GitSource source)
        {
            if (source == null)
                return string.Empty;

            string cachePath = source.cachePath;
            if (string.IsNullOrWhiteSpace(cachePath))
                cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(source.gitUrl);

            string packagePath = GetPackagePath(source.gitUrl);
            return string.IsNullOrWhiteSpace(packagePath)
                ? cachePath
                : PMR_ModulePackagePathUtility.NormalizePath(Path.Combine(cachePath, packagePath));
        }

        public static bool PullOrClone(PMR_ModulePackageSourceStore.GitSource source, out string output)
        {
            output = string.Empty;
            if (source == null || string.IsNullOrWhiteSpace(source.gitUrl))
            {
                output = "Git source is empty.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(source.cachePath))
                source.cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(source.gitUrl);

            string cloneUrl = GetCloneUrl(source.gitUrl);
            string revision = GetRevision(source.gitUrl);
            var outputBuilder = new StringBuilder();
            string gitDirectory = Path.Combine(source.cachePath, ".git");
            if (Directory.Exists(gitDirectory))
            {
                bool fetched = RunGit("-C " + Quote(source.cachePath) + " fetch --all --tags --prune",
                    out string fetchOutput);
                outputBuilder.AppendLine(fetchOutput);
                if (!fetched)
                {
                    output = outputBuilder.ToString();
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(revision))
                {
                    bool checkedOut = RunGit("-C " + Quote(source.cachePath) + " checkout " + Quote(revision),
                        out string checkoutOutput);
                    outputBuilder.AppendLine(checkoutOutput);
                    output = outputBuilder.ToString();
                    return checkedOut;
                }

                bool pulled = RunGit("-C " + Quote(source.cachePath) + " pull --ff-only", out string pullOutput);
                outputBuilder.AppendLine(pullOutput);
                output = outputBuilder.ToString();
                return pulled;
            }

            string parentDirectory = Path.GetDirectoryName(source.cachePath);
            if (!string.IsNullOrWhiteSpace(parentDirectory))
                Directory.CreateDirectory(parentDirectory);
            bool cloned = RunGit("clone " + Quote(cloneUrl) + " " + Quote(source.cachePath), out string cloneOutput);
            outputBuilder.AppendLine(cloneOutput);
            if (cloned && !string.IsNullOrWhiteSpace(revision))
            {
                cloned = RunGit("-C " + Quote(source.cachePath) + " checkout " + Quote(revision),
                    out string checkoutOutput);
                outputBuilder.AppendLine(checkoutOutput);
            }

            output = outputBuilder.ToString();
            return cloned;
        }

        private static bool RunGit(string arguments, out string output)
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "git",
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            try
            {
                using (System.Diagnostics.Process process = System.Diagnostics.Process.Start(startInfo))
                {
                    if (process == null)
                    {
                        output = "Failed to start git.";
                        return false;
                    }

                    System.Threading.Tasks.Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
                    System.Threading.Tasks.Task<string> stderrTask = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(120000))
                    {
                        process.Kill();
                        output = "Git operation timed out after 120 seconds. Check network access and repository credentials.";
                        return false;
                    }
                    string stdout = stdoutTask.GetAwaiter().GetResult();
                    string stderr = stderrTask.GetAwaiter().GetResult();
                    output = string.IsNullOrWhiteSpace(stderr) ? stdout : stdout + Environment.NewLine + stderr;
                    return process.ExitCode == 0;
                }
            }
            catch (Exception exception)
            {
                output = exception.Message;
                return false;
            }
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\\\"") + "\"";
        }

        private static string GetCloneUrl(string gitUrl)
        {
            if (string.IsNullOrWhiteSpace(gitUrl))
                return string.Empty;

            int query = gitUrl.IndexOf('?');
            int fragment = gitUrl.IndexOf('#');
            int end = -1;
            if (query >= 0 && fragment >= 0)
                end = Math.Min(query, fragment);
            else if (query >= 0)
                end = query;
            else if (fragment >= 0)
                end = fragment;

            return end >= 0 ? gitUrl.Substring(0, end) : gitUrl;
        }

        private static string GetRevision(string gitUrl)
        {
            if (string.IsNullOrWhiteSpace(gitUrl))
                return string.Empty;

            int fragment = gitUrl.IndexOf('#');
            return fragment >= 0 && fragment < gitUrl.Length - 1 ? gitUrl.Substring(fragment + 1) : string.Empty;
        }

        private static string GetPackagePath(string gitUrl)
        {
            if (string.IsNullOrWhiteSpace(gitUrl))
                return string.Empty;

            const string marker = "path=";
            int index = gitUrl.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
                return string.Empty;

            string value = gitUrl.Substring(index + marker.Length);
            int end = value.IndexOfAny(new[] { '&', '#' });
            if (end >= 0)
                value = value.Substring(0, end);

            value = Uri.UnescapeDataString(value);
            return value.Trim().TrimStart('/', '\\');
        }
    }

    public static class PMR_ModulePackageReader
    {
        public static List<PMR_ModulePackageSource> GetSources()
        {
            var result = new List<PMR_ModulePackageSource>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            AddSource(result, seen, "default", PMR_Text.PackageManagerCategoryLocal, PMR_ModuleJsonGenerator.GetDefaultRootAssetPath(), true);

            List<string> userSources = PMR_ModulePackageSourceStore.LoadUserSources();
            for (int i = 0; i < userSources.Count; i++)
                AddSource(result, seen, "user:" + i, PMR_Text.PackageManagerCategoryMy, userSources[i], false);

            List<PMR_ModulePackageSourceStore.GitSource> gitSources = PMR_ModulePackageSourceStore.LoadGitSources();
            for (int i = 0; i < gitSources.Count; i++)
            {
                PMR_ModulePackageSourceStore.GitSource source = gitSources[i];
                if (source == null || string.IsNullOrWhiteSpace(source.gitUrl)) continue;
                if (string.IsNullOrWhiteSpace(source.cachePath))
                    source.cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(source.gitUrl);

                AddSource(
                    result,
                    seen,
                    "git:" + i,
                    PMR_Text.PackageManagerCategoryMy,
                    PMR_ModulePackageGit.GetWorkingPath(source),
                    false,
                    source.gitUrl,
                    true,
                    source.cachePath);
            }

            return result;
        }

        public static List<PMR_ModulePackageInfo> ReadAll()
        {
            List<PMR_ModulePackageSource> sources = GetSources();
            var selectedPackages = new Dictionary<string, PMR_ModulePackageInfo>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < sources.Count; i++)
            {
                List<PMR_ModulePackageInfo> packages = ReadSource(sources[i]);
                for (int j = 0; j < packages.Count; j++)
                {
                    PMR_ModulePackageInfo package = packages[j];
                    string key = NormalizeConfigKey(package?.ConfigPath);
                    if (string.IsNullOrWhiteSpace(key)) continue;

                    if (!selectedPackages.TryGetValue(key, out PMR_ModulePackageInfo existing) ||
                        GetSourcePriority(package.Source) > GetSourcePriority(existing.Source))
                    {
                        selectedPackages[key] = package;
                    }
                }
            }

            var result = new List<PMR_ModulePackageInfo>(selectedPackages.Values);
            result.Sort(ComparePackages);
            return result;
        }

        public static List<PMR_ModulePackageInfo> ReadLocalPackages()
        {
            var localSource = new PMR_ModulePackageSource
            {
                Id = "default",
                DisplayName = PMR_Text.PackageManagerCategoryLocal,
                RootPath = PMR_ModuleJsonGenerator.GetDefaultRootAssetPath(),
                BuiltIn = true
            };

            List<PMR_ModulePackageInfo> packages = ReadSource(localSource);
            HashSet<string> officialIdentityKeys = GetOfficialIdentityKeys();
            List<string> userSources = PMR_ModulePackageSourceStore.LoadUserSources();
            var selected = new Dictionary<string, PMR_ModulePackageInfo>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < packages.Count; i++)
            {
                PMR_ModulePackageInfo package = packages[i];
                if (package == null) continue;

                package.LocalOwnership = ResolveLocalOwnership(package, officialIdentityKeys, userSources);
                package.LocalAcquisition = ResolveLocalAcquisition(package, userSources);
                package.ImportGitUrl = PMR_ModulePackageImportOriginStore.GetGitUrl(package.WorkspacePath);
                string key = NormalizeConfigKey(package.ConfigPath);
                if (!string.IsNullOrWhiteSpace(key))
                    selected[key] = package;
            }

            var result = new List<PMR_ModulePackageInfo>(selected.Values);
            result.Sort(ComparePackages);
            return result;
        }

        internal static PMR_ModulePackageOwnership ResolveImportOwnership(string workspacePath, string gitUrl)
        {
            if (MatchesOfficialGitSource(gitUrl))
                return PMR_ModulePackageOwnership.Official;

            var source = new PMR_ModulePackageSource
            {
                Id = "import-candidate",
                RootPath = workspacePath
            };
            List<PMR_ModulePackageInfo> packages = ReadSource(source);
            HashSet<string> officialIdentityKeys = GetOfficialIdentityKeys();
            for (int i = 0; i < packages.Count; i++)
            {
                if (HasOfficialIdentity(packages[i], officialIdentityKeys))
                    return PMR_ModulePackageOwnership.Official;
            }

            return PMR_ModulePackageOwnership.User;
        }

        private static PMR_ModulePackageOwnership ResolveLocalOwnership(
            PMR_ModulePackageInfo package,
            HashSet<string> officialIdentityKeys,
            List<string> userSources)
        {
            if (TryGetDeclaredOwnership(package, out PMR_ModulePackageOwnership declared))
                return declared;

            PMR_ModulePackageOwnership recorded = PMR_ModulePackageImportOriginStore.Get(package.WorkspacePath);
            if (recorded == PMR_ModulePackageOwnership.Official)
                return recorded;
            if (HasOfficialIdentity(package, officialIdentityKeys))
                return PMR_ModulePackageOwnership.Official;
            if (recorded == PMR_ModulePackageOwnership.User ||
                IsWithinRegisteredUserSource(package.WorkspacePath, userSources))
            {
                return PMR_ModulePackageOwnership.User;
            }

            return PMR_ModulePackageOwnership.User;
        }

        private static PMR_ModulePackageAcquisition ResolveLocalAcquisition(
            PMR_ModulePackageInfo package,
            List<string> userSources)
        {
            PMR_ModulePackageAcquisition recorded =
                PMR_ModulePackageImportOriginStore.GetAcquisition(package.WorkspacePath);
            if (recorded != PMR_ModulePackageAcquisition.Unknown)
                return recorded;
            return IsWithinRegisteredUserSource(package.WorkspacePath, userSources)
                ? PMR_ModulePackageAcquisition.Creator
                : PMR_ModulePackageAcquisition.BuiltIn;
        }

        private static bool TryGetDeclaredOwnership(
            PMR_ModulePackageInfo package,
            out PMR_ModulePackageOwnership ownership)
        {
            ownership = PMR_ModulePackageOwnership.Unknown;
            if (package == null || string.IsNullOrWhiteSpace(package.RawJson))
                return false;

            try
            {
                PMR_ModulePackageOwnershipEnvelope envelope =
                    JsonUtility.FromJson<PMR_ModulePackageOwnershipEnvelope>(package.RawJson);
                string value = envelope?.module?.ownership;
                if (string.Equals(value, "official", StringComparison.OrdinalIgnoreCase))
                {
                    ownership = PMR_ModulePackageOwnership.Official;
                    return true;
                }

                if (string.Equals(value, "user", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(value, "personal", StringComparison.OrdinalIgnoreCase))
                {
                    ownership = PMR_ModulePackageOwnership.User;
                    return true;
                }
            }
            catch (Exception)
            {
                // The protocol reader already reports malformed module JSON.
            }

            return false;
        }

        [Serializable]
        private sealed class PMR_ModulePackageOwnershipEnvelope
        {
            public PMR_ModulePackageOwnershipModule module;
        }

        [Serializable]
        private sealed class PMR_ModulePackageOwnershipModule
        {
            public string ownership;
        }

        private static HashSet<string> GetOfficialIdentityKeys()
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<PMR_ModulePackageInfo> registrations = PMR_ModulePackageRegistry.LoadOfficialRegistrations();
            for (int i = 0; i < registrations.Count; i++)
                AddIdentityKeys(result, registrations[i]);

            return result;
        }

        private static bool HasOfficialIdentity(PMR_ModulePackageInfo package, HashSet<string> officialIdentityKeys)
        {
            if (package == null || officialIdentityKeys == null)
                return false;

            return (!string.IsNullOrWhiteSpace(package.ModuleId) &&
                    officialIdentityKeys.Contains("module:" + package.ModuleId)) ||
                   (!string.IsNullOrWhiteSpace(package.RegistryId) &&
                    officialIdentityKeys.Contains("registry:" + package.RegistryId));
        }

        private static void AddIdentityKeys(HashSet<string> keys, PMR_ModulePackageInfo package)
        {
            if (keys == null || package == null)
                return;
            if (!string.IsNullOrWhiteSpace(package.ModuleId))
                keys.Add("module:" + package.ModuleId);
            if (!string.IsNullOrWhiteSpace(package.RegistryId))
                keys.Add("registry:" + package.RegistryId);
        }

        private static bool MatchesOfficialGitSource(string gitUrl)
        {
            string candidate = NormalizeGitIdentity(gitUrl);
            if (string.IsNullOrWhiteSpace(candidate))
                return false;

            List<PMR_ModulePackageSource> sources = PMR_ModulePackageRegistry.LoadOfficialSources();
            for (int i = 0; i < sources.Count; i++)
            {
                if (string.Equals(NormalizeGitIdentity(sources[i]?.GitUrl), candidate,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string NormalizeGitIdentity(string gitUrl)
        {
            if (string.IsNullOrWhiteSpace(gitUrl))
                return string.Empty;

            string value = gitUrl.Trim();
            int query = value.IndexOf('?');
            int fragment = value.IndexOf('#');
            int end = query < 0 ? fragment : (fragment < 0 ? query : Math.Min(query, fragment));
            if (end >= 0)
                value = value.Substring(0, end);
            value = value.TrimEnd('/', '\\');
            if (value.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(0, value.Length - 4);
            return value;
        }

        private static bool IsWithinRegisteredUserSource(string workspacePath, List<string> userSources)
        {
            string workspace = NormalizeConfigKey(workspacePath);
            if (string.IsNullOrWhiteSpace(workspace) || userSources == null)
                return false;

            for (int i = 0; i < userSources.Count; i++)
            {
                string source = NormalizeConfigKey(userSources[i]);
                if (string.IsNullOrWhiteSpace(source)) continue;
                if (string.Equals(workspace, source, StringComparison.OrdinalIgnoreCase) ||
                    workspace.StartsWith(source.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static int GetSourcePriority(PMR_ModulePackageSource source)
        {
            if (source == null) return 0;
            if (source.IsOfficial) return 3;
            return source.BuiltIn ? 1 : 2;
        }

        private static string NormalizeConfigKey(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            string absolute = PMR_ModulePackagePathUtility.ToAbsolutePath(path);
            return PMR_ModulePackagePathUtility.NormalizePath(absolute).TrimEnd('/');
        }

        public static List<PMR_ModulePackageInfo> ReadSource(PMR_ModulePackageSource source)
        {
            var result = new List<PMR_ModulePackageInfo>();
            if (source == null || string.IsNullOrWhiteSpace(source.RootPath))
                return result;

            string root = PMR_ModulePackagePathUtility.ToAbsolutePath(source.RootPath);
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                return result;

            string[] files = Directory.GetFiles(root, "*.json", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                PMR_ModulePackageInfo package = ReadFile(files[i], source);
                if (package != null)
                    result.Add(package);
            }

            result.Sort(ComparePackages);
            return result;
        }

        public static PMR_ModulePackageInfo ReadFile(string path, PMR_ModulePackageSource source)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;

            string json = File.ReadAllText(path);
            if (!PMR_ModuleJsonProtocol.TryParse(json, out PMR_ModuleJsonDocument document))
                return null;

            NormalizeDocument(document);
            Type codeType = ResolveCodeType(document.module?.codeType, document.module?.codeAssembly);

            var package = new PMR_ModulePackageInfo
            {
                Source = source,
                ConfigPath = PMR_ModulePackagePathUtility.ToAssetOrAbsolutePath(path),
                WorkspacePath = PMR_ModulePackagePathUtility.ToAssetOrAbsolutePath(Path.GetDirectoryName(path)),
                AssetPath = string.Empty,
                RawJson = json,
                Document = document,
                CodeType = codeType
            };
            return package;
        }

        /// <summary>
        /// Materializes nullable collections so callers never have to null-check JSON-derived lists.
        /// </summary>
        private static void NormalizeDocument(PMR_ModuleJsonDocument document)
        {
            if (document?.module == null)
                return;

            if (document.module.dependencies == null)
                document.module.dependencies = new List<PMR_ModuleJsonDependency>();
        }

        private static void AddSource(List<PMR_ModulePackageSource> sources, HashSet<string> seen,
            string id, string displayName, string rootPath, bool builtIn,
            string gitUrl = null, bool isGitSource = false, string gitCachePath = null)
        {
            rootPath = PMR_ModulePackagePathUtility.NormalizePath(rootPath);
            string sourceKey = GetSourceKey(rootPath);
            if (string.IsNullOrWhiteSpace(sourceKey) || !seen.Add(sourceKey)) return;

            sources.Add(new PMR_ModulePackageSource
            {
                Id = id,
                DisplayName = isGitSource ? displayName + ": " + GetGitDisplayName(gitUrl) : displayName,
                RootPath = rootPath,
                GitUrl = gitUrl,
                GitCachePath = isGitSource
                    ? (string.IsNullOrWhiteSpace(gitCachePath)
                        ? PMR_ModulePackageSourceStore.GetGitCachePath(gitUrl)
                        : PMR_ModulePackagePathUtility.NormalizePath(gitCachePath))
                    : string.Empty,
                BuiltIn = builtIn,
                IsGitSource = isGitSource
            });
        }

        private static void AddSources(List<PMR_ModulePackageSource> sources, HashSet<string> seen,
            List<PMR_ModulePackageSource> incoming)
        {
            if (incoming == null) return;

            for (int i = 0; i < incoming.Count; i++)
            {
                PMR_ModulePackageSource source = incoming[i];
                if (source == null) continue;

                string rootPath = PMR_ModulePackagePathUtility.NormalizePath(source.RootPath);
                string sourceKey = GetSourceKey(rootPath);
                if (string.IsNullOrWhiteSpace(sourceKey) || !seen.Add(sourceKey)) continue;

                sources.Add(source);
            }
        }

        private static string GetSourceKey(string rootPath)
        {
            if (string.IsNullOrWhiteSpace(rootPath))
                return string.Empty;

            try
            {
                string absolutePath = PMR_ModulePackagePathUtility.ToAbsolutePath(rootPath);
                return PMR_ModulePackagePathUtility.NormalizePath(Path.GetFullPath(absolutePath)).TrimEnd('/');
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static string GetGitDisplayName(string gitUrl)
        {
            if (string.IsNullOrWhiteSpace(gitUrl))
                return "Unknown";

            string value = gitUrl.TrimEnd('/');
            int slash = value.LastIndexOf('/');
            return slash >= 0 && slash < value.Length - 1 ? value.Substring(slash + 1) : value;
        }

        private static Type ResolveCodeType(string typeName, string assemblyName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
                return null;

            if (!string.IsNullOrWhiteSpace(assemblyName))
            {
                Type qualified = Type.GetType(typeName + ", " + assemblyName);
                if (qualified != null)
                    return qualified;
            }

            foreach (System.Reflection.Assembly assembly in PMR_DebugPanelUtility.GetLoadedAssemblies())
            {
                Type type = assembly.GetType(typeName, false);
                if (type != null)
                    return type;
            }

            return null;
        }

        private static int ComparePackages(PMR_ModulePackageInfo left, PMR_ModulePackageInfo right)
        {
            int name = string.Compare(left.DisplayName, right.DisplayName, StringComparison.OrdinalIgnoreCase);
            if (name != 0) return name;

            return string.Compare(left.ConfigPath, right.ConfigPath, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static class PMR_ModulePackagePathUtility
    {
        public static string ToAbsolutePath(string path)
        {
            path = NormalizePath(path);
            if (string.IsNullOrWhiteSpace(path))
                return path;

            if (Path.IsPathRooted(path))
                return Path.GetFullPath(path);

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.GetFullPath(Path.Combine(projectRoot, path));
        }

        public static string ToAssetOrAbsolutePath(string path)
        {
            path = NormalizePath(Path.GetFullPath(path));
            string projectRoot = NormalizePath(Directory.GetParent(Application.dataPath).FullName);
            string prefix = projectRoot.TrimEnd('/') + "/";
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return path.Substring(prefix.Length);

            return path;
        }

        public static string NormalizePath(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? string.Empty : path.Replace('\\', '/');
        }
    }
}
