using System;
using System.Collections.Generic;

namespace PMR.Editor
{
    /// <summary>
    /// A single package queued for installation, paired with the dependency edges that pulled it in.
    /// </summary>
    public sealed class PMR_ModuleInstallStep
    {
        public PMR_ModulePackageInfo Package;

        /// <summary>The package the user explicitly selected, or null when this was pulled in as a dependency.</summary>
        public PMR_ModulePackageInfo RequestedBy;

        public string GitUrl = string.Empty;
        public int Depth;

        public bool IsDependency => RequestedBy != null;

        public string Label
        {
            get
            {
                if (Package == null)
                    return string.Empty;
                return string.IsNullOrWhiteSpace(Package.DisplayName)
                    ? Package.ModuleId
                    : Package.DisplayName;
            }
        }

        /// <summary>True when the step can actually be installed (a Git URL is resolvable).</summary>
        public bool CanInstall => !string.IsNullOrWhiteSpace(GitUrl) &&
            PMR_ModuleUnityCompatibility.CanInstall(Package?.MinUnityVersion);
    }

    /// <summary>
    /// A resolvable, ordered installation plan for one or more requested packages.
    /// </summary>
    public sealed class PMR_ModuleInstallPlan
    {
        /// <summary>Steps in install order: dependencies always precede the packages that need them.</summary>
        public readonly List<PMR_ModuleInstallStep> Steps = new List<PMR_ModuleInstallStep>();

        /// <summary>Dependencies that could not be resolved to any installable package.</summary>
        public readonly List<string> Unresolved = new List<string>();

        /// <summary>Dependency ids detected as cyclic; these are installed in declaration order.</summary>
        public readonly List<string> Cycles = new List<string>();

        /// <summary>Requested packages that are already installed and were therefore skipped.</summary>
        public readonly List<string> AlreadyInstalled = new List<string>();

        public readonly List<string> UnityCompatibilityErrors = new List<string>();
        public readonly List<string> UnityCompatibilityWarnings = new List<string>();
        public bool HasBlockingUnityIssue => UnityCompatibilityErrors.Count > 0;

        public bool HasWork
        {
            get
            {
                if (HasBlockingUnityIssue) return false;
                for (int i = 0; i < Steps.Count; i++)
                {
                    if (Steps[i].CanInstall) return true;
                }

                return false;
            }
        }

        public int InstallableCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Steps.Count; i++)
                {
                    if (Steps[i].CanInstall) count++;
                }

                return count;
            }
        }

        public int DependencyCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Steps.Count; i++)
                {
                    if (Steps[i].IsDependency) count++;
                }

                return count;
            }
        }
    }

    /// <summary>
    /// Plans dependency-aware module installation: expands the transitive closure of the requested
    /// packages and emits a topologically ordered plan so dependencies install before their dependents.
    /// </summary>
    public static class PMR_ModuleInstallPlanner
    {
        public static PMR_ModuleInstallPlan BuildPlan(
            IReadOnlyList<PMR_ModulePackageInfo> requested,
            IReadOnlyList<PMR_ModulePackageInfo> universe,
            bool includeInstalled = false)
        {
            var plan = new PMR_ModuleInstallPlan();
            if (requested == null || requested.Count == 0)
                return plan;

            var byId = BuildIdIndex(universe);
            var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < requested.Count; i++)
            {
                PMR_ModulePackageInfo package = requested[i];
                if (package == null) continue;

                Visit(package, null, byId, universe, plan, emitted, visiting, 0, includeInstalled);
            }

            return plan;
        }

        /// <summary>
        /// Expands dependencies for a package for preview purposes, without ordering guarantees beyond
        /// dependency-before-dependent.
        /// </summary>
        public static PMR_ModuleInstallPlan BuildPlan(
            PMR_ModulePackageInfo requested,
            IReadOnlyList<PMR_ModulePackageInfo> universe,
            bool includeInstalled = false)
        {
            return BuildPlan(
                requested == null
                    ? Array.Empty<PMR_ModulePackageInfo>()
                    : new[] { requested },
                universe,
                includeInstalled);
        }

        private static void Visit(
            PMR_ModulePackageInfo package,
            PMR_ModulePackageInfo requestedBy,
            Dictionary<string, PMR_ModulePackageInfo> byId,
            IReadOnlyList<PMR_ModulePackageInfo> universe,
            PMR_ModuleInstallPlan plan,
            HashSet<string> emitted,
            HashSet<string> visiting,
            int depth,
            bool includeInstalled)
        {
            string key = PMR_ModuleDependencyResolver.GetPackageKey(package);
            if (string.IsNullOrWhiteSpace(key))
                return;

            bool installed = PMR_ModuleDependencyResolver.IsInstalled(package);

            // An installed package is never queued for install, but its dependencies still have
            // to be walked: an installed module may be missing a dependency added later.
            if (installed && !plan.AlreadyInstalled.Contains(key))
                plan.AlreadyInstalled.Add(key);

            if (emitted.Contains(key))
                return;

            string compatibility = package.DisplayName + ": " + PMR_ModuleUnityCompatibility.Describe(package.MinUnityVersion);
            if (!PMR_ModuleUnityCompatibility.CanInstall(package.MinUnityVersion))
            {
                if (!plan.UnityCompatibilityErrors.Contains(compatibility))
                    plan.UnityCompatibilityErrors.Add(compatibility);
            }
            else if (string.IsNullOrWhiteSpace(package.MinUnityVersion) &&
                     !plan.UnityCompatibilityWarnings.Contains(compatibility))
                plan.UnityCompatibilityWarnings.Add(compatibility);

            // Re-entering a package still on the current path means a cycle. Emit it anyway so the
            // user is not silently blocked, but report it so the UI can warn.
            if (!visiting.Add(key))
            {
                if (!plan.Cycles.Contains(key))
                    plan.Cycles.Add(key);
                return;
            }

            // Depth-first: dependencies are appended before their dependent.
            List<PMR_ModuleJsonDependency> declared =
                PMR_ModuleDependencyResolver.GetDeclaredDependencies(package);
            for (int i = 0; i < declared.Count; i++)
            {
                PMR_ModuleJsonDependency dependency = declared[i];
                if (dependency == null || string.IsNullOrWhiteSpace(dependency.id))
                    continue;

                string id = dependency.id.Trim();
                PMR_ModulePackageInfo target = FindInIndex(byId, id);

                // An optional dependency is only expanded when it is actually resolvable.
                if (target == null)
                {
                    if (!dependency.optional && !plan.Unresolved.Contains(id))
                        plan.Unresolved.Add(id);
                    continue;
                }

                Visit(target, package, byId, universe, plan, emitted, visiting, depth + 1, includeInstalled);
            }

            visiting.Remove(key);
            emitted.Add(key);

            // An installed package is recorded as already present, never queued for install.
            if (installed && !includeInstalled)
                return;

            plan.Steps.Add(new PMR_ModuleInstallStep
            {
                Package = package,
                RequestedBy = requestedBy,
                GitUrl = ResolveGitUrl(package),
                Depth = depth
            });
        }

        /// <summary>
        /// Resolves the Git URL used to install a package, mirroring the package manager's
        /// module JSON, then import origin, then registry fallback chain.
        /// </summary>
        public static string ResolveGitUrl(PMR_ModulePackageInfo package)
        {
            return package == null ? string.Empty : package.GitPath ?? string.Empty;
        }

        /// <summary>Stable lookup preserving installed-over-registry precedence.</summary>
        private static Dictionary<string, PMR_ModulePackageInfo> BuildIdIndex(
            IReadOnlyList<PMR_ModulePackageInfo> universe)
        {
            var index = new Dictionary<string, PMR_ModulePackageInfo>(StringComparer.OrdinalIgnoreCase);
            if (universe == null)
                return index;

            for (int pass = 0; pass < 2; pass++)
            {
                bool installedPass = pass == 0;
                for (int i = 0; i < universe.Count; i++)
                {
                    PMR_ModulePackageInfo package = universe[i];
                    if (package == null) continue;
                    if (PMR_ModuleDependencyResolver.IsInstalled(package) != installedPass) continue;

                    AddKey(index, package.ModuleId, package);
                    AddKey(index, package.RegistryId, package);
                    AddKey(index, package.PackageName, package);
                }
            }

            return index;
        }

        private static void AddKey(
            Dictionary<string, PMR_ModulePackageInfo> index,
            string id,
            PMR_ModulePackageInfo package)
        {
            if (string.IsNullOrWhiteSpace(id))
                return;

            string key = id.Trim();
            if (!index.ContainsKey(key))
                index[key] = package;
        }

        private static PMR_ModulePackageInfo FindInIndex(
            Dictionary<string, PMR_ModulePackageInfo> index,
            string id)
        {
            if (index == null || string.IsNullOrWhiteSpace(id))
                return null;

            index.TryGetValue(id.Trim(), out PMR_ModulePackageInfo package);
            return package;
        }
    }
}
