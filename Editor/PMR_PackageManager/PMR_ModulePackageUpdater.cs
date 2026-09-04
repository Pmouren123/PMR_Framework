using System;
using System.Collections.Generic;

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
        public static PMR_ModulePackageUpdateResult Check(PMR_ModulePackageInfo localPackage)
        {
            var result = new PMR_ModulePackageUpdateResult
            {
                LocalVersion = localPackage != null ? localPackage.Version : string.Empty
            };

            if (localPackage == null)
            {
                result.Error = "Package is empty.";
                return result;
            }

            result.GitUrl = GetGitUrl(localPackage);
            if (string.IsNullOrWhiteSpace(result.GitUrl))
            {
                result.Error = "Package has no Git source.";
                return result;
            }

            var source = new PMR_ModulePackageSourceStore.GitSource
            {
                gitUrl = result.GitUrl,
                cachePath = PMR_ModulePackageSourceStore.GetGitCachePath(result.GitUrl)
            };

            if (!PMR_ModulePackageGit.PullOrClone(source, out string output))
            {
                result.Error = "Failed to fetch the Git source.";
                result.GitOutput = output ?? string.Empty;
                return result;
            }

            result.GitOutput = output ?? string.Empty;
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
            if (package == null) return string.Empty;
            if (!string.IsNullOrWhiteSpace(package.ImportGitUrl)) return package.ImportGitUrl;
            if (package.Source != null && !string.IsNullOrWhiteSpace(package.Source.GitUrl))
                return package.Source.GitUrl;
            return package.GitPath ?? string.Empty;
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
