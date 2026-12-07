using System;
using System.Collections.Generic;
using System.IO;

namespace PMR.Editor
{
    public sealed class PMR_ModulePackageImportResult
    {
        public bool Succeeded;
        public bool RequiresOverwrite;
        public bool UnityCompatibilityBlocked;
        public string Error = string.Empty;
        public string GitOutput = string.Empty;
        public readonly List<string> ImportedWorkspacePaths = new List<string>();
        public readonly List<string> ConflictingWorkspacePaths = new List<string>();
    }

    /// <summary>Imports module workspaces into the current project's Modules directory.</summary>
    public static class PMR_ModulePackageImporter
    {
        private const string GitDirectoryName = ".git";
        private const string StagingPrefix = ".pmr-import-";

        public static PMR_ModulePackageImportResult ImportFromDisk(string sourcePath, bool overwriteExisting)
        {
            return ImportPreparedSource(sourcePath, string.Empty, string.Empty, overwriteExisting);
        }

        public static PMR_ModulePackageImportResult ImportFromBundle(string bundlePath, bool overwriteExisting)
        {
            var result = new PMR_ModulePackageImportResult();
            if (!PMR_ModuleBundleStore.TryLoad(bundlePath, out PMR_ModuleBundleDocument document, out string error))
            {
                result.Error = string.IsNullOrWhiteSpace(error)
                    ? PMR_Text.PackageManagerImportBundleInvalid
                    : error;
                return result;
            }

            List<PMR_ModuleBundleModule> modules = PMR_ModuleBundleStore.GetImportableModules(document);
            if (modules.Count == 0)
            {
                result.Error = PMR_Text.PackageManagerImportBundleEmpty;
                return result;
            }

            for (int i = 0; i < modules.Count; i++)
            {
                PMR_ModulePackageImportResult one = ImportFromGit(modules[i].gitUrl, overwriteExisting);
                if (!string.IsNullOrWhiteSpace(one.GitOutput))
                {
                    if (result.GitOutput.Length > 0)
                        result.GitOutput += Environment.NewLine;
                    result.GitOutput += one.GitOutput;
                }

                if (one.RequiresOverwrite)
                {
                    result.RequiresOverwrite = true;
                    for (int j = 0; j < one.ConflictingWorkspacePaths.Count; j++)
                    {
                        string conflict = one.ConflictingWorkspacePaths[j];
                        if (!result.ConflictingWorkspacePaths.Contains(conflict))
                            result.ConflictingWorkspacePaths.Add(conflict);
                    }

                    continue;
                }

                if (!one.Succeeded)
                {
                    result.UnityCompatibilityBlocked = one.UnityCompatibilityBlocked;
                    result.Error = string.IsNullOrWhiteSpace(one.Error)
                        ? PMR_Text.PackageManagerImportFailedPrefix +
                          (string.IsNullOrWhiteSpace(modules[i].displayName)
                              ? modules[i].gitUrl
                              : modules[i].displayName)
                        : one.Error;
                    return result;
                }

                for (int j = 0; j < one.ImportedWorkspacePaths.Count; j++)
                    result.ImportedWorkspacePaths.Add(one.ImportedWorkspacePaths[j]);
            }

            if (result.RequiresOverwrite && !overwriteExisting)
                return result;

            result.Succeeded = true;
            return result;
        }

        public static PMR_ModulePackageImportResult RecloneFromGit(string gitUrl)
        {
            gitUrl = NormalizeGitInput(gitUrl);
            if (string.IsNullOrWhiteSpace(gitUrl))
                return new PMR_ModulePackageImportResult { Error = PMR_Text.PackageManagerImportGitUrlEmpty };

            string cacheRoot = Path.GetDirectoryName(PMR_ModulePackageSourceStore.GetGitCachePath(gitUrl));
            string stagingPath = Path.GetFullPath(Path.Combine(cacheRoot, "pmr-update-" + Guid.NewGuid().ToString("N")));
            var source = new PMR_ModulePackageSourceStore.GitSource
            {
                gitUrl = gitUrl,
                cachePath = stagingPath
            };
            try
            {
                if (!PMR_ModulePackageGit.PullOrClone(source, out string output))
                    return new PMR_ModulePackageImportResult
                    {
                        Error = PMR_Text.PackageManagerImportGitCloneFailed,
                        GitOutput = output ?? string.Empty
                    };

                string workingPath = NormalizeFullPath(PMR_ModulePackageGit.GetWorkingPath(source));
                string preferredName = string.Equals(workingPath, NormalizeFullPath(stagingPath),
                    StringComparison.OrdinalIgnoreCase) ? GetGitRepositoryName(gitUrl) : string.Empty;
                PMR_ModulePackageImportResult result = ImportPreparedSource(workingPath, preferredName, gitUrl, true);
                result.GitOutput = output ?? string.Empty;
                return result;
            }
            catch (Exception exception)
            {
                return new PMR_ModulePackageImportResult { Error = exception.Message };
            }
            finally
            {
                try
                {
                    if (IsDirectChild(stagingPath, NormalizeFullPath(cacheRoot)) && Directory.Exists(stagingPath))
                        Directory.Delete(stagingPath, true);
                }
                catch (Exception exception)
                {
                    UnityEngine.Debug.LogWarning("更新缓存清理失败：" + exception.Message);
                }
            }
        }

        public static PMR_ModulePackageImportResult ImportFromGit(string gitUrl, bool overwriteExisting)
        {
            var result = new PMR_ModulePackageImportResult();
            gitUrl = NormalizeGitInput(gitUrl);
            if (string.IsNullOrWhiteSpace(gitUrl))
            {
                result.Error = PMR_Text.PackageManagerImportGitUrlEmpty;
                return result;
            }

            var source = new PMR_ModulePackageSourceStore.GitSource
            {
                gitUrl = gitUrl,
                cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(gitUrl)
            };

            if (!PMR_ModulePackageGit.PullOrClone(source, out string gitOutput))
            {
                result.Error = PMR_Text.PackageManagerImportGitCloneFailed;
                result.GitOutput = gitOutput ?? string.Empty;
                return result;
            }

            string workingPath = NormalizeFullPath(PMR_ModulePackageGit.GetWorkingPath(source));
            string cachePath = NormalizeFullPath(source.cachePath);
            string preferredRootName = string.Equals(workingPath, cachePath, StringComparison.OrdinalIgnoreCase)
                ? GetGitRepositoryName(gitUrl)
                : string.Empty;
            result = ImportPreparedSource(workingPath, preferredRootName, gitUrl, overwriteExisting);
            result.GitOutput = gitOutput ?? string.Empty;
            return result;
        }

        public static PMR_ModulePackageImportResult ImportFrameworkFromGit(string gitUrl, bool overwriteExisting)
        {
            var result = new PMR_ModulePackageImportResult();
            gitUrl = NormalizeGitInput(gitUrl);
            if (string.IsNullOrWhiteSpace(gitUrl))
            {
                result.Error = PMR_Text.PackageManagerImportGitUrlEmpty;
                return result;
            }

            var source = new PMR_ModulePackageSourceStore.GitSource
            {
                gitUrl = gitUrl,
                cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(gitUrl)
            };

            if (!PMR_ModulePackageGit.PullOrClone(source, out string gitOutput))
            {
                result.Error = PMR_Text.PackageManagerImportGitCloneFailed;
                result.GitOutput = gitOutput ?? string.Empty;
                return result;
            }

            result = ReplaceFrameworkFromPreparedSource(
                PMR_ModulePackageGit.GetWorkingPath(source), overwriteExisting);
            result.GitOutput = gitOutput ?? string.Empty;
            return result;
        }

        private static PMR_ModulePackageImportResult ImportPreparedSource(
            string sourcePath,
            string preferredRootName,
            string sourceGitUrl,
            bool overwriteExisting)
        {
            var result = new PMR_ModulePackageImportResult();

            try
            {
                string sourceRoot = NormalizeFullPath(sourcePath);
                if (string.IsNullOrWhiteSpace(sourceRoot) || !Directory.Exists(sourceRoot))
                {
                    result.Error = PMR_Text.PackageManagerImportSourceMissing;
                    return result;
                }

                string modulesRoot = NormalizeFullPath(PMR_ModulePath.ModulesRootPath);
                if (string.IsNullOrWhiteSpace(modulesRoot))
                {
                    result.Error = PMR_Text.PackageManagerImportModulesRootMissing;
                    return result;
                }

                List<string> workspaceRoots = FindWorkspaceRoots(sourceRoot);
                if (workspaceRoots.Count == 0)
                {
                    result.Error = PMR_Text.PackageManagerImportNoModules;
                    return result;
                }

                if (!ValidateSourceUnityVersions(sourceRoot, out string compatibilityError))
                {
                    result.UnityCompatibilityBlocked = true;
                    result.Error = compatibilityError;
                    return result;
                }

                Directory.CreateDirectory(modulesRoot);
                if (!TryBuildPlans(sourceRoot, preferredRootName, sourceGitUrl, modulesRoot, workspaceRoots,
                        out List<WorkspaceImportPlan> plans, out string planError))
                {
                    result.Error = planError;
                    return result;
                }

                for (int i = 0; i < plans.Count; i++)
                {
                    WorkspaceImportPlan plan = plans[i];
                    if (!plan.AlreadyLocal && Directory.Exists(plan.DestinationPath))
                        result.ConflictingWorkspacePaths.Add(PMR_ModulePath.ToAssetPath(plan.DestinationPath));
                }

                if (result.ConflictingWorkspacePaths.Count > 0 && !overwriteExisting)
                {
                    result.RequiresOverwrite = true;
                    return result;
                }

                return ExecutePlans(plans, modulesRoot, overwriteExisting);
            }
            catch (Exception exception)
            {
                result.Error = exception.Message;
                return result;
            }
        }

        // Validate the downloaded documents before staging or replacing any workspace.
        private static bool ValidateSourceUnityVersions(string sourceRoot, out string error)
        {
            var requested = new List<PMR_ModulePackageInfo>();
            var pending = new Stack<string>();
            pending.Push(sourceRoot);
            while (pending.Count > 0)
            {
                string directory = pending.Pop();
                foreach (string path in Directory.GetFiles(directory, "*.json"))
                {
                    if (!PMR_ModuleJsonProtocol.TryParse(File.ReadAllText(path), out PMR_ModuleJsonDocument document) ||
                        document.module == null) continue;
                    requested.Add(new PMR_ModulePackageInfo
                    {
                        Document = document,
                        ConfigPath = path,
                        WorkspacePath = directory
                    });
                }
                foreach (string child in Directory.GetDirectories(directory))
                    if (!ShouldSkipDirectory(new DirectoryInfo(child))) pending.Push(child);
            }
            // Source documents take precedence over the installed version being replaced.
            var universe = new List<PMR_ModulePackageInfo>(requested);
            universe.AddRange(PMR_ModulePackageReader.ReadLocalPackages());
            universe.AddRange(PMR_ModulePackageRegistry.LoadOfficialRegistrations());
            PMR_ModuleInstallPlan plan = PMR_ModuleInstallPlanner.BuildPlan(requested, universe);
            error = string.Join(Environment.NewLine, plan.UnityCompatibilityErrors);
            foreach (string warning in plan.UnityCompatibilityWarnings)
                UnityEngine.Debug.LogWarning("[PMR Package] " + warning);
            return !plan.HasBlockingUnityIssue;
        }

        private static bool TryBuildPlans(
            string selectedRoot,
            string preferredRootName,
            string sourceGitUrl,
            string modulesRoot,
            List<string> workspaceRoots,
            out List<WorkspaceImportPlan> plans,
            out string error)
        {
            plans = new List<WorkspaceImportPlan>();
            error = string.Empty;
            var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < workspaceRoots.Count; i++)
            {
                string workspaceRoot = workspaceRoots[i];
                string workspaceName = string.Equals(workspaceRoot, selectedRoot, StringComparison.OrdinalIgnoreCase) &&
                                       !string.IsNullOrWhiteSpace(preferredRootName)
                    ? preferredRootName
                    : Path.GetFileName(workspaceRoot.TrimEnd('/', '\\'));
                workspaceName = SanitizeWorkspaceName(workspaceName);
                if (string.IsNullOrWhiteSpace(workspaceName))
                {
                    error = PMR_Text.PackageManagerImportInvalidWorkspaceName;
                    return false;
                }

                string destination = NormalizeFullPath(Path.Combine(modulesRoot, workspaceName));
                if (!IsDirectChild(destination, modulesRoot))
                {
                    error = PMR_Text.PackageManagerImportUnsafeDestination;
                    return false;
                }

                if (!destinations.Add(destination))
                {
                    error = PMR_Text.PackageManagerImportDuplicateWorkspacePrefix + workspaceName;
                    return false;
                }

                plans.Add(new WorkspaceImportPlan
                {
                    SourcePath = workspaceRoot,
                    DestinationPath = destination,
                    AlreadyLocal = string.Equals(workspaceRoot, destination, StringComparison.OrdinalIgnoreCase),
                    Ownership = PMR_ModulePackageReader.ResolveImportOwnership(workspaceRoot, sourceGitUrl),
                    SourceGitUrl = sourceGitUrl ?? string.Empty
                });
            }

            return true;
        }

        private static PMR_ModulePackageImportResult ExecutePlans(
            List<WorkspaceImportPlan> plans,
            string modulesRoot,
            bool overwriteExisting)
        {
            var result = new PMR_ModulePackageImportResult();
            var stagedPlans = new List<WorkspaceImportPlan>();

            try
            {
                for (int i = 0; i < plans.Count; i++)
                {
                    WorkspaceImportPlan plan = plans[i];
                    if (plan.AlreadyLocal)
                        continue;

                    plan.StagingPath = NormalizeFullPath(Path.Combine(
                        modulesRoot,
                        StagingPrefix + Guid.NewGuid().ToString("N")));
                    CopyDirectory(plan.SourcePath, plan.StagingPath);
                    stagedPlans.Add(plan);
                }

                for (int i = 0; i < plans.Count; i++)
                {
                    WorkspaceImportPlan plan = plans[i];
                    if (!plan.AlreadyLocal)
                    {
                        if (Directory.Exists(plan.DestinationPath))
                        {
                            if (!overwriteExisting)
                                throw new InvalidOperationException(PMR_Text.PackageManagerImportOverwriteRequired);

                            EnsureSafeDestination(plan.DestinationPath, modulesRoot);
                            Directory.Delete(plan.DestinationPath, true);
                        }

                        Directory.Move(plan.StagingPath, plan.DestinationPath);
                        plan.StagingPath = string.Empty;
                    }

                    string assetPath = PMR_ModulePath.ToAssetPath(plan.DestinationPath);
                    PMR_ModulePackageSourceStore.RemoveUserSource(plan.DestinationPath);
                    if (!string.IsNullOrWhiteSpace(assetPath))
                        PMR_ModulePackageSourceStore.RemoveUserSource(assetPath);
                    if (!PMR_ModulePackageImportOriginStore.Set(
                            plan.DestinationPath,
                            plan.Ownership,
                            PMR_ModulePackageAcquisition.ExternalImport,
                            plan.SourceGitUrl))
                    {
                        throw new IOException("Failed to record the imported module source: " + assetPath);
                    }
                    result.ImportedWorkspacePaths.Add(assetPath);
                }

                result.Succeeded = true;
                return result;
            }
            catch (Exception exception)
            {
                result.Error = exception.Message;
                return result;
            }
            finally
            {
                for (int i = 0; i < stagedPlans.Count; i++)
                {
                    string stagingPath = stagedPlans[i].StagingPath;
                    if (!string.IsNullOrWhiteSpace(stagingPath) && Directory.Exists(stagingPath))
                    {
                        try
                        {
                            Directory.Delete(stagingPath, true);
                        }
                        catch (IOException)
                        {
                            // The import result is more useful than a secondary staging cleanup failure.
                        }
                        catch (UnauthorizedAccessException)
                        {
                            // The import result is more useful than a secondary staging cleanup failure.
                        }
                    }
                }
            }
        }

        private static PMR_ModulePackageImportResult ReplaceFrameworkFromPreparedSource(
            string sourcePath, bool overwriteExisting)
        {
            var result = new PMR_ModulePackageImportResult();
            try
            {
                string sourceRoot = NormalizeFullPath(sourcePath);
                if (string.IsNullOrWhiteSpace(sourceRoot) || !Directory.Exists(sourceRoot))
                {
                    result.Error = PMR_Text.PackageManagerImportSourceMissing;
                    return result;
                }

                string destination = NormalizeFullPath(PMR_ModulePath.FrameworkRootPath);
                if (string.IsNullOrWhiteSpace(destination))
                {
                    result.Error = PMR_Text.PackageManagerImportModulesRootMissing;
                    return result;
                }

                string assetPath = PMR_ModulePath.ToAssetPath(destination);
                if (string.IsNullOrWhiteSpace(assetPath))
                    assetPath = destination;

                if (Directory.Exists(destination) && !overwriteExisting)
                {
                    result.RequiresOverwrite = true;
                    result.ConflictingWorkspacePaths.Add(assetPath);
                    return result;
                }

                Directory.CreateDirectory(destination);
                ReplaceDirectoryContents(sourceRoot, destination, IsPreservedFrameworkEntry);
                result.ImportedWorkspacePaths.Add(assetPath);
                result.Succeeded = true;
                return result;
            }
            catch (Exception exception)
            {
                result.Error = exception.Message;
                return result;
            }
        }

        private static void ReplaceDirectoryContents(
            string sourceRoot, string destination, Func<string, bool> preserveDestinationEntry)
        {
            string[] sourceEntries = Directory.GetFileSystemEntries(sourceRoot);
            string[] destinationEntries = Directory.GetFileSystemEntries(destination);
            for (int i = 0; i < destinationEntries.Length; i++)
            {
                string name = Path.GetFileName(destinationEntries[i]);
                if (preserveDestinationEntry(name))
                    continue;
                DeleteFileOrDirectory(destinationEntries[i]);
            }

            for (int i = 0; i < sourceEntries.Length; i++)
            {
                string name = Path.GetFileName(sourceEntries[i]);
                if (preserveDestinationEntry(name) || ShouldSkipFrameworkSourceName(name))
                    continue;

                string target = Path.Combine(destination, name);
                if (Directory.Exists(sourceEntries[i]))
                    CopyDirectory(sourceEntries[i], target);
                else
                    File.Copy(sourceEntries[i], target, true);
            }
        }

        private static bool IsPreservedFrameworkEntry(string name)
        {
            return string.Equals(name, GitDirectoryName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, PMR_ModulePath.ModulesFolderName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, PMR_ModulePath.ModulesFolderName + ".meta", StringComparison.OrdinalIgnoreCase);
        }

        private static bool ShouldSkipFrameworkSourceName(string name)
        {
            return string.Equals(name, GitDirectoryName, StringComparison.OrdinalIgnoreCase);
        }

        private static void DeleteFileOrDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
                return;
            }

            if (File.Exists(path))
                File.Delete(path);
        }

        private static List<string> FindWorkspaceRoots(string sourceRoot)
        {
            var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<string>();
            pending.Push(sourceRoot);

            while (pending.Count > 0)
            {
                string directory = pending.Pop();
                bool hasModuleConfig = false;
                string[] jsonFiles = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < jsonFiles.Length; i++)
                {
                    if (!IsModuleConfig(jsonFiles[i])) continue;
                    hasModuleConfig = true;
                    break;
                }

                if (hasModuleConfig)
                    candidates.Add(NormalizeFullPath(directory));

                string[] children = Directory.GetDirectories(directory, "*", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < children.Length; i++)
                {
                    var info = new DirectoryInfo(children[i]);
                    if (ShouldSkipDirectory(info)) continue;
                    pending.Push(NormalizeFullPath(info.FullName));
                }
            }

            var ordered = new List<string>(candidates);
            ordered.Sort((left, right) =>
            {
                int length = left.Length.CompareTo(right.Length);
                return length != 0 ? length : string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
            });

            var roots = new List<string>();
            for (int i = 0; i < ordered.Count; i++)
            {
                bool nested = false;
                for (int j = 0; j < roots.Count; j++)
                {
                    if (!IsWithin(ordered[i], roots[j])) continue;
                    nested = true;
                    break;
                }

                if (!nested)
                    roots.Add(ordered[i]);
            }

            return roots;
        }

        private static bool IsModuleConfig(string path)
        {
            try
            {
                return PMR_ModuleJsonProtocol.TryParse(File.ReadAllText(path), out PMR_ModuleJsonDocument document) &&
                       document != null &&
                       document.module != null;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void CopyDirectory(string sourcePath, string destinationPath)
        {
            Directory.CreateDirectory(destinationPath);

            string[] files = Directory.GetFiles(sourcePath, "*", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < files.Length; i++)
            {
                var fileInfo = new FileInfo(files[i]);
                if ((fileInfo.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                File.Copy(fileInfo.FullName, Path.Combine(destinationPath, fileInfo.Name), true);
            }

            string[] directories = Directory.GetDirectories(sourcePath, "*", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < directories.Length; i++)
            {
                var directoryInfo = new DirectoryInfo(directories[i]);
                if (ShouldSkipDirectory(directoryInfo)) continue;
                CopyDirectory(directoryInfo.FullName, Path.Combine(destinationPath, directoryInfo.Name));
            }
        }

        private static bool ShouldSkipDirectory(DirectoryInfo directory)
        {
            return directory == null ||
                   string.Equals(directory.Name, GitDirectoryName, StringComparison.OrdinalIgnoreCase) ||
                   (directory.Attributes & FileAttributes.ReparsePoint) != 0;
        }

        private static string GetGitRepositoryName(string gitUrl)
        {
            string value = gitUrl ?? string.Empty;
            int query = value.IndexOf('?');
            int fragment = value.IndexOf('#');
            int end = -1;
            if (query >= 0 && fragment >= 0)
                end = Math.Min(query, fragment);
            else if (query >= 0)
                end = query;
            else if (fragment >= 0)
                end = fragment;
            if (end >= 0)
                value = value.Substring(0, end);

            value = value.TrimEnd('/', '\\');
            int slash = Math.Max(value.LastIndexOf('/'), value.LastIndexOf('\\'));
            if (slash >= 0 && slash < value.Length - 1)
                value = value.Substring(slash + 1);
            if (value.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(0, value.Length - 4);
            return SanitizeWorkspaceName(value);
        }

        private static string NormalizeGitInput(string value)
        {
            value = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
            const string clonePrefix = "git clone";
            if (!value.StartsWith(clonePrefix, StringComparison.OrdinalIgnoreCase))
                return value;

            string arguments = value.Substring(clonePrefix.Length).Trim();
            List<string> tokens = TokenizeCommandLine(arguments);
            for (int i = 0; i < tokens.Count; i++)
            {
                string token = tokens[i];
                if (token.IndexOf("://", StringComparison.Ordinal) >= 0 ||
                    token.StartsWith("git@", StringComparison.OrdinalIgnoreCase) ||
                    token.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                {
                    return token;
                }
            }

            return tokens.Count > 0 ? tokens[0] : string.Empty;
        }

        private static List<string> TokenizeCommandLine(string value)
        {
            var tokens = new List<string>();
            if (string.IsNullOrWhiteSpace(value))
                return tokens;

            var current = new System.Text.StringBuilder();
            char quote = '\0';
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (quote != '\0')
                {
                    if (c == quote)
                        quote = '\0';
                    else
                        current.Append(c);
                    continue;
                }

                if (c == '\'' || c == '"')
                {
                    quote = c;
                    continue;
                }

                if (char.IsWhiteSpace(c))
                {
                    if (current.Length == 0) continue;
                    tokens.Add(current.ToString());
                    current.Length = 0;
                    continue;
                }

                current.Append(c);
            }

            if (current.Length > 0)
                tokens.Add(current.ToString());
            return tokens;
        }

        private static string SanitizeWorkspaceName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            char[] invalid = Path.GetInvalidFileNameChars();
            var chars = value.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0)
                    chars[i] = '_';
            }

            return new string(chars).Trim().Trim('.', ' ');
        }

        private static void EnsureSafeDestination(string destination, string modulesRoot)
        {
            if (!IsDirectChild(destination, modulesRoot))
                throw new InvalidOperationException(PMR_Text.PackageManagerImportUnsafeDestination);
        }

        private static bool IsDirectChild(string path, string parent)
        {
            path = NormalizeFullPath(path);
            parent = NormalizeFullPath(parent);
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(parent))
                return false;

            string directory = NormalizeFullPath(Path.GetDirectoryName(path));
            return string.Equals(directory, parent, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsWithin(string path, string parent)
        {
            path = NormalizeFullPath(path);
            parent = NormalizeFullPath(parent);
            if (string.Equals(path, parent, StringComparison.OrdinalIgnoreCase))
                return true;

            return path.StartsWith(parent.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeFullPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;
            return PMR_ModulePath.NormalizePath(Path.GetFullPath(path)).TrimEnd('/');
        }

        private sealed class WorkspaceImportPlan
        {
            public string SourcePath;
            public string DestinationPath;
            public string StagingPath;
            public bool AlreadyLocal;
            public PMR_ModulePackageOwnership Ownership;
            public string SourceGitUrl;
        }

        public static void MarkCreatorWorkspace(string workspacePath)
        {
            PMR_ModulePackageAcquisition acquisition =
                PMR_ModulePackageImportOriginStore.GetAcquisition(workspacePath);
            string gitUrl = PMR_ModulePackageImportOriginStore.GetGitUrl(workspacePath);
            if (acquisition != PMR_ModulePackageAcquisition.ExternalImport)
            {
                acquisition = PMR_ModulePackageAcquisition.Creator;
                gitUrl = string.Empty;
            }

            PMR_ModulePackageImportOriginStore.Set(
                workspacePath,
                PMR_ModulePackageOwnership.User,
                acquisition,
                gitUrl);
        }
    }
}
