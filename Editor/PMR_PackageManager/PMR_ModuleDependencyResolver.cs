using System;
using System.Collections.Generic;

namespace PMR.Editor
{
    /// <summary>
    /// How strongly a dependency edge constrains the owning module.
    /// </summary>
    public enum PMR_ModuleDependencyState
    {
        /// <summary>The dependency edge is declared but its owner is not installed, so it is not evaluated.</summary>
        NotApplicable,

        /// <summary>A non-optional dependency is missing from the project.</summary>
        Missing,

        /// <summary>An optional dependency is missing. This is informational only.</summary>
        OptionalMissing,

        /// <summary>The dependency is installed but below the declared minimum version.</summary>
        VersionMismatch,

        /// <summary>The dependency is installed and satisfies the edge.</summary>
        Satisfied,
        UnityVersionMismatch
    }

    /// <summary>
    /// One evaluated dependency edge belonging to an owning package.
    /// </summary>
    public sealed class PMR_ModuleDependencyLink
    {
        public PMR_ModulePackageInfo Owner;
        public PMR_ModulePackageInfo Dependency;
        public string DependencyId = string.Empty;
        public string RequiredVersion = string.Empty;
        public bool Optional;
        public PMR_ModuleDependencyState State = PMR_ModuleDependencyState.NotApplicable;
        public string Detail = string.Empty;

        /// <summary>True when this edge constrains the owner: a required dependency that is missing or outdated.</summary>
        public bool IsBlocking =>
            State == PMR_ModuleDependencyState.Missing ||
            State == PMR_ModuleDependencyState.VersionMismatch ||
            State == PMR_ModuleDependencyState.UnityVersionMismatch;

        public string DependencyLabel
        {
            get
            {
                if (Dependency != null && !string.IsNullOrWhiteSpace(Dependency.DisplayName))
                    return Dependency.DisplayName;
                return string.IsNullOrWhiteSpace(DependencyId) ? "?" : DependencyId;
            }
        }
    }

    /// <summary>
    /// Full dependency assessment for one package: its outgoing edges, the transitive install set,
    /// and any cycle it participates in.
    /// </summary>
    public sealed class PMR_ModuleDependencyReport
    {
        public PMR_ModulePackageInfo Package;
        public readonly List<PMR_ModuleDependencyLink> Links = new List<PMR_ModuleDependencyLink>();

        /// <summary>Packages that must be installed for this package to work, in install order. Excludes installed ones.</summary>
        public readonly List<PMR_ModulePackageInfo> MissingClosure = new List<PMR_ModulePackageInfo>();

        /// <summary>Every package in the transitive closure, including already-installed ones, in install order.</summary>
        public readonly List<PMR_ModulePackageInfo> FullClosure = new List<PMR_ModulePackageInfo>();

        /// <summary>Dependency ids that form a cycle back to the package, if any.</summary>
        public readonly List<string> Cycles = new List<string>();

        /// <summary>Ids of required dependencies that could not be resolved to any known package.</summary>
        public readonly List<string> Unresolved = new List<string>();

        /// <summary>Ids of optional dependencies that could not be resolved. Informational only.</summary>
        public readonly List<string> OptionalUnresolved = new List<string>();

        public bool HasDeclaredDependencies => Links.Count > 0;
        public bool HasUnityCompatibilityIssue
        {
            get
            {
                if (!PMR_ModuleUnityCompatibility.CanInstall(Package?.MinUnityVersion)) return true;
                for (int i = 0; i < FullClosure.Count; i++)
                    if (!PMR_ModuleUnityCompatibility.CanInstall(FullClosure[i].MinUnityVersion)) return true;
                return false;
            }
        }
        public bool HasBlockingIssue
        {
            get
            {
                if (HasUnityCompatibilityIssue) return true;
                for (int i = 0; i < Links.Count; i++)
                {
                    if (Links[i].IsBlocking) return true;
                }

                return Unresolved.Count > 0;
            }
        }

        public bool HasCycle => Cycles.Count > 0;

        public int SatisfiedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Links.Count; i++)
                {
                    if (Links[i].State == PMR_ModuleDependencyState.Satisfied) count++;
                }

                return count;
            }
        }
    }

    /// <summary>
    /// Resolves PMR module-to-module dependencies: transitive closure, missing detection,
    /// minimum-version checks, and cycle detection across the whole package graph.
    /// </summary>
    public static class PMR_ModuleDependencyResolver
    {
        /// <summary>Evaluates one package against an explicit package universe.</summary>
        public static PMR_ModuleDependencyReport Resolve(
            PMR_ModulePackageInfo package,
            IReadOnlyList<PMR_ModulePackageInfo> universe)
        {
            var report = new PMR_ModuleDependencyReport { Package = package };
            if (package == null)
                return report;

            List<PMR_ModuleJsonDependency> declared = GetDeclaredDependencies(package);
            if (declared.Count == 0)
                return report;

            var byId = BuildIdIndex(universe);
            var closureIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ordered = new List<PMR_ModulePackageInfo>();
            var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < declared.Count; i++)
            {
                PMR_ModuleJsonDependency dependency = declared[i];
                string id = NormalizeId(dependency?.id);
                if (string.IsNullOrWhiteSpace(id))
                    continue;

                PMR_ModulePackageInfo target = FindInIndex(byId, id);
                var link = new PMR_ModuleDependencyLink
                {
                    Owner = package,
                    Dependency = target,
                    DependencyId = id,
                    RequiredVersion = dependency.version ?? string.Empty,
                    Optional = dependency.optional
                };

                EvaluateLink(link);
                report.Links.Add(link);

                if (target == null)
                {
                    // Only a missing *required* dependency blocks the owner; an optional one
                    // that no source provides is purely informational.
                    if (!dependency.optional && !report.Unresolved.Contains(id))
                        report.Unresolved.Add(id);
                    else if (dependency.optional && !report.OptionalUnresolved.Contains(id))
                        report.OptionalUnresolved.Add(id);
                    continue;
                }

                // The walk appends the target and its transitive dependencies in install order.
                CollectClosure(target, byId, closureIds, ordered, visiting, report, id);
            }

            // Record the full closure, then narrow to what still needs installing.
            report.FullClosure.AddRange(ordered);
            for (int i = 0; i < ordered.Count; i++)
            {
                if (!IsInstalled(ordered[i]))
                    report.MissingClosure.Add(ordered[i]);
            }

            return report;
        }

        /// <summary>Evaluates every installed local package and its registrations against the current project.</summary>
        public static Dictionary<string, PMR_ModuleDependencyReport> ResolveAll(IReadOnlyList<PMR_ModulePackageInfo> universe)
        {
            var result = new Dictionary<string, PMR_ModuleDependencyReport>(StringComparer.OrdinalIgnoreCase);
            if (universe == null)
                return result;

            for (int i = 0; i < universe.Count; i++)
            {
                PMR_ModulePackageInfo package = universe[i];
                if (package == null) continue;

                string key = GetPackageKey(package);
                if (string.IsNullOrWhiteSpace(key) || result.ContainsKey(key))
                    continue;

                result[key] = Resolve(package, universe);
            }

            return result;
        }

        /// <summary>Returns the declared dependencies of a package, never null.</summary>
        public static List<PMR_ModuleJsonDependency> GetDeclaredDependencies(PMR_ModulePackageInfo package)
        {
            List<PMR_ModuleJsonDependency> declared = package?.Document?.module?.dependencies;
            if (declared == null)
                return new List<PMR_ModuleJsonDependency>();

            var result = new List<PMR_ModuleJsonDependency>();
            for (int i = 0; i < declared.Count; i++)
            {
                PMR_ModuleJsonDependency dependency = declared[i];
                if (dependency != null && !string.IsNullOrWhiteSpace(dependency.id))
                    result.Add(dependency);
            }

            return result;
        }

        /// <summary>True when the package declares at least one dependency.</summary>
        public static bool HasDependencies(PMR_ModulePackageInfo package)
        {
            return GetDeclaredDependencies(package).Count > 0;
        }

        /// <summary>
        /// Recursively collects ids that depend on <paramref name="targetId"/>, used for uninstall impact warnings.
        /// </summary>
        public static List<PMR_ModulePackageInfo> FindDependents(
            string targetId,
            IReadOnlyList<PMR_ModulePackageInfo> universe)
        {
            var result = new List<PMR_ModulePackageInfo>();
            if (string.IsNullOrWhiteSpace(targetId) || universe == null)
                return result;

            string id = NormalizeId(targetId);
            for (int i = 0; i < universe.Count; i++)
            {
                PMR_ModulePackageInfo package = universe[i];
                if (package == null) continue;

                List<PMR_ModuleJsonDependency> declared = GetDeclaredDependencies(package);
                for (int j = 0; j < declared.Count; j++)
                {
                    if (string.Equals(NormalizeId(declared[j].id), id, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!result.Contains(package))
                            result.Add(package);
                        break;
                    }
                }
            }

            return result;
        }

        /// <summary>Stable dictionary key for a package: module id, then registry id, then config path.</summary>
        public static string GetPackageKey(PMR_ModulePackageInfo package)
        {
            if (package == null)
                return string.Empty;
            if (!string.IsNullOrWhiteSpace(package.ModuleId))
                return package.ModuleId.Trim();
            if (!string.IsNullOrWhiteSpace(package.RegistryId))
                return package.RegistryId.Trim();
            return package.ConfigPath ?? string.Empty;
        }

        /// <summary>True when a package represents something already present in the project.</summary>
        public static bool IsInstalled(PMR_ModulePackageInfo package)
        {
            if (package == null)
                return false;

            // Official registry rows are definitions, not installed instances.
            if (package.IsRegistryRegistration)
                return false;

            return !string.IsNullOrWhiteSpace(package.WorkspacePath) ||
                   !string.IsNullOrWhiteSpace(package.ConfigPath);
        }

        /// <summary>
        /// Resolves a candidate against a universe using identity matching, so an installed local
        /// package satisfies a dependency declared by either its module id or its registry id.
        /// </summary>
        private static void EvaluateLink(PMR_ModuleDependencyLink link)
        {
            if (link.Dependency == null)
            {
                link.State = link.Optional
                    ? PMR_ModuleDependencyState.OptionalMissing
                    : PMR_ModuleDependencyState.Missing;
                link.Detail = link.Optional ? "可选依赖未安装" : "依赖未安装";
                return;
            }

            if (!PMR_ModuleUnityCompatibility.CanInstall(link.Dependency.MinUnityVersion))
            {
                link.State = PMR_ModuleDependencyState.UnityVersionMismatch;
                link.Detail = PMR_ModuleUnityCompatibility.Describe(link.Dependency.MinUnityVersion);
                return;
            }

            if (!IsInstalled(link.Dependency))
            {
                if (link.Optional)
                {
                    link.State = PMR_ModuleDependencyState.OptionalMissing;
                    link.Detail = "可选依赖未安装";
                }
                else
                {
                    link.State = PMR_ModuleDependencyState.Missing;
                    link.Detail = "依赖未安装";
                }

                return;
            }

            if (!SatisfiesMinimumVersion(link.Dependency.Version, link.RequiredVersion))
            {
                link.State = PMR_ModuleDependencyState.VersionMismatch;
                link.Detail = "需要 " + link.RequiredVersion + "，当前 " +
                              (string.IsNullOrWhiteSpace(link.Dependency.Version)
                                  ? "未知"
                                  : link.Dependency.Version);
                return;
            }

            link.State = PMR_ModuleDependencyState.Satisfied;
            link.Detail = "已满足";
        }

        /// <summary>
        /// Compares a required minimum version against an installed one.
        /// An empty requirement, or an unparsable version, is treated as satisfied rather than failing
        /// the module on metadata the author may not maintain.
        /// </summary>
        public static bool SatisfiesMinimumVersion(string installedVersion, string requiredVersion)
        {
            if (string.IsNullOrWhiteSpace(requiredVersion))
                return true;

            if (string.IsNullOrWhiteSpace(installedVersion))
                return false;

            if (Version.TryParse(installedVersion.Trim(), out Version installed) &&
                Version.TryParse(requiredVersion.Trim(), out Version required))
                return installed >= required;

            return string.Equals(installedVersion.Trim(), requiredVersion.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Post-order walk that appends every reachable dependency to <paramref name="ordered"/>,
        /// always emitting a package after its own dependencies so the list is install-ready.
        /// Re-entering a package on the current path is reported as a cycle and skipped.
        /// </summary>
        private static void CollectClosure(
            PMR_ModulePackageInfo package,
            Dictionary<string, PMR_ModulePackageInfo> byId,
            HashSet<string> closureIds,
            List<PMR_ModulePackageInfo> ordered,
            HashSet<string> visiting,
            PMR_ModuleDependencyReport report,
            string entryId)
        {
            string key = GetPackageKey(package);
            if (string.IsNullOrWhiteSpace(key))
                return;

            if (!visiting.Add(key))
            {
                // Re-entering a package already on the current path is a cycle.
                if (!report.Cycles.Contains(entryId))
                    report.Cycles.Add(entryId);
                return;
            }

            List<PMR_ModuleJsonDependency> declared = GetDeclaredDependencies(package);
            for (int i = 0; i < declared.Count; i++)
            {
                string childId = NormalizeId(declared[i].id);
                if (string.IsNullOrWhiteSpace(childId)) continue;

                PMR_ModulePackageInfo child = FindInIndex(byId, childId);
                if (child == null || ReferenceEquals(child, package))
                    continue;

                CollectClosure(child, byId, closureIds, ordered, visiting, report, childId);
            }

            visiting.Remove(key);

            // Emit after the subtree so dependencies always precede their dependents.
            if (closureIds.Add(key))
                ordered.Add(package);
        }

        private static Dictionary<string, PMR_ModulePackageInfo> BuildIdIndex(
            IReadOnlyList<PMR_ModulePackageInfo> universe)
        {
            var index = new Dictionary<string, PMR_ModulePackageInfo>(StringComparer.OrdinalIgnoreCase);
            if (universe == null)
                return index;

            // Installed packages win over registry definitions so a dependency resolves to the
            // local instance whenever both are present.
            for (int pass = 0; pass < 2; pass++)
            {
                bool installedPass = pass == 0;
                for (int i = 0; i < universe.Count; i++)
                {
                    PMR_ModulePackageInfo package = universe[i];
                    if (package == null) continue;
                    if (IsInstalled(package) != installedPass) continue;

                    AddIndexKey(index, package.ModuleId, package);
                    AddIndexKey(index, package.RegistryId, package);
                    AddIndexKey(index, package.PackageName, package);
                }
            }

            return index;
        }

        private static void AddIndexKey(
            Dictionary<string, PMR_ModulePackageInfo> index,
            string id,
            PMR_ModulePackageInfo package)
        {
            string key = NormalizeId(id);
            if (string.IsNullOrWhiteSpace(key) || index.ContainsKey(key))
                return;

            index[key] = package;
        }

        private static PMR_ModulePackageInfo FindInIndex(
            Dictionary<string, PMR_ModulePackageInfo> index,
            string id)
        {
            string key = NormalizeId(id);
            if (string.IsNullOrWhiteSpace(key))
                return null;

            index.TryGetValue(key, out PMR_ModulePackageInfo package);
            return package;
        }

        private static string NormalizeId(string id)
        {
            return string.IsNullOrWhiteSpace(id) ? string.Empty : id.Trim();
        }
    }
}
