using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PMR.Editor
{
    public sealed class PMR_ModulePackageUpdateResult
    {
        public bool Succeeded;
        public bool UpdateAvailable;
        public string Error = string.Empty;
        public string GitOutput = string.Empty;
        public string GitUrl = string.Empty;
        public string LocalVersion = string.Empty;
        public string RemoteVersion = string.Empty;
        public PMR_ModulePackageInfo RemotePackage;
    }

    /// <summary>Checks Git-backed packages and applies an explicitly requested update.</summary>
    public static class PMR_ModulePackageUpdater
    {
        private static readonly ConcurrentDictionary<string, object> GitCacheLocks =
            new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        public static PMR_ModulePackageUpdateResult Check(PMR_ModulePackageInfo localPackage)
        {
            if (!TryPrepareCheck(localPackage, out PMR_ModulePackageUpdateResult result, out var source))
                return result;

            GitFetchResult fetched = FetchSource(source);
            return CompleteCheck(localPackage, source, result, fetched);
        }

        /// <summary>
        /// Starts on the Unity editor thread and resumes there to read module metadata.
        /// Only the Git fetch/clone runs on a worker; no Unity or package-reader API
        /// is accessed by that worker. The synchronous Check API remains available.
        /// </summary>
        public static async Task<PMR_ModulePackageUpdateResult> CheckAsync(PMR_ModulePackageInfo localPackage)
        {
            if (SynchronizationContext.Current == null)
            {
                return new PMR_ModulePackageUpdateResult
                {
                    Error = "CheckAsync must start on the Unity editor synchronization context."
                };
            }

            // GetGitCachePath accesses Application.dataPath, so prepare before Task.Run.
            if (!TryPrepareCheck(localPackage, out PMR_ModulePackageUpdateResult result, out var source))
                return result;

            GitFetchResult fetched = await Task.Run(() => FetchSource(source)).ConfigureAwait(true);
            return CompleteCheck(localPackage, source, result, fetched);
        }

        private static bool TryPrepareCheck(
            PMR_ModulePackageInfo localPackage,
            out PMR_ModulePackageUpdateResult result,
            out PMR_ModulePackageSourceStore.GitSource source)
        {
            source = null;
            result = new PMR_ModulePackageUpdateResult
            {
                LocalVersion = localPackage != null ? localPackage.Version : string.Empty
            };

            if (localPackage == null)
            {
                result.Error = "Package is empty.";
                return false;
            }

            result.GitUrl = GetGitUrl(localPackage);
            if (string.IsNullOrWhiteSpace(result.GitUrl))
            {
                result.Error = "Package has no Git source.";
                return false;
            }

            source = new PMR_ModulePackageSourceStore.GitSource
            {
                gitUrl = result.GitUrl,
                cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(result.GitUrl)
            };
            return true;
        }

        private static object GetCacheLock(PMR_ModulePackageSourceStore.GitSource source)
        {
            string cachePath = Path.GetFullPath(source.cachePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return GitCacheLocks.GetOrAdd(cachePath, _ => new object());
        }

        private static GitFetchResult FetchSource(PMR_ModulePackageSourceStore.GitSource source)
        {
            // Shared by Check and CheckAsync, preventing concurrent Git processes
            // from changing one cache checkout or contending on .git/index.lock.
            lock (GetCacheLock(source))
            {
                bool succeeded = PMR_ModulePackageGit.PullOrClone(source, out string output);
                return new GitFetchResult { Succeeded = succeeded, Output = output ?? string.Empty };
            }
        }

        private static PMR_ModulePackageUpdateResult CompleteCheck(
            PMR_ModulePackageInfo localPackage,
            PMR_ModulePackageSourceStore.GitSource source,
            PMR_ModulePackageUpdateResult result,
            GitFetchResult fetched)
        {
            result.GitOutput = fetched.Output;

            if (!fetched.Succeeded)
            {
                result.Error = "Failed to fetch the Git source.";
                return result;
            }

            string workingPath = PMR_ModulePackageGit.GetWorkingPath(source);
            var remoteSource = new PMR_ModulePackageSource
            {
                Id = "update-remote",
                DisplayName = "Remote",
                RootPath = workingPath,
                GitUrl = result.GitUrl,
                GitCachePath = source.cachePath,
                IsGitSource = true
            };
            List<PMR_ModulePackageInfo> remotePackages = PMR_ModulePackageReader.ReadSource(remoteSource);
            result.RemotePackage = FindMatching(localPackage, remotePackages);
            if (result.RemotePackage == null)
            {
                result.Error = "The fetched source does not contain a matching PMR package.";
                return result;
            }

            result.RemoteVersion = result.RemotePackage.Version;
            result.UpdateAvailable = CompareVersions(result.RemoteVersion, result.LocalVersion) > 0;
            result.Succeeded = true;
            return result;
        }

        private struct GitFetchResult
        {
            public bool Succeeded;
            public string Output;
        }

        private static PMR_ModulePackageInfo FindMatching(
            PMR_ModulePackageInfo localPackage, List<PMR_ModulePackageInfo> remotePackages)
        {
            if (localPackage == null || remotePackages == null)
                return null;

            for (int i = 0; i < remotePackages.Count; i++)
            {
                PMR_ModulePackageInfo candidate = remotePackages[i];
                if (Same(localPackage.ModuleId, candidate?.ModuleId) ||
                    Same(localPackage.RegistryId, candidate?.RegistryId) ||
                    Same(localPackage.PackageName, candidate?.PackageName))
                    return candidate;
            }

            return null;
        }

        private static string GetGitUrl(PMR_ModulePackageInfo package)
        {
            return package?.GitPath ?? string.Empty;
        }

        private static int CompareVersions(string remote, string local)
        {
            if (string.Equals(remote ?? string.Empty, local ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                return 0;

            string remoteValue = (remote ?? string.Empty).Trim().TrimStart('v', 'V');
            string localValue = (local ?? string.Empty).Trim().TrimStart('v', 'V');
            if (Version.TryParse(remoteValue, out Version remoteVersion) &&
                Version.TryParse(localValue, out Version localVersion))
                return remoteVersion.CompareTo(localVersion);

            if (string.IsNullOrWhiteSpace(remote)) return -1;
            if (string.IsNullOrWhiteSpace(local)) return 1;
            return string.Compare(remote.Trim(), local.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static bool Same(string left, string right)
        {
            return !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right) &&
                   string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
