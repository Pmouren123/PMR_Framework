// Standalone verification of PMR dependency resolution and install planning.
// Compiled against the same sources as the Editor assembly so it exercises the real code paths.
using System;
using System.Collections.Generic;
using PMR.Editor;

internal static class DependencyHarness
{
    private static int failures;

    private static PMR_ModulePackageInfo Package(
        string id,
        string version,
        bool installed,
        params (string id, string version, bool optional)[] deps)
    {
        var module = new PMR_ModuleJsonModule
        {
            id = id,
            registryId = id,
            displayName = id,
            version = version,
            // A realistic package always publishes a clone URL; the planner needs one to install.
            gitUrl = "https://example.invalid/" + id + ".git",
            dependencies = new List<PMR_ModuleJsonDependency>()
        };

        if (deps != null)
        {
            foreach (var d in deps)
            {
                module.dependencies.Add(new PMR_ModuleJsonDependency
                {
                    id = d.id,
                    version = d.version ?? string.Empty,
                    optional = d.optional
                });
            }
        }

        return new PMR_ModulePackageInfo
        {
            Document = new PMR_ModuleJsonDocument { module = module },
            ConfigPath = installed ? "Assets/PMR/Modules/" + id + "/" + id + ".json" : string.Empty,
            WorkspacePath = installed ? "Assets/PMR/Modules/" + id : string.Empty,
            IsRegistryRegistration = !installed
        };
    }

    private static void Check(string label, bool condition)
    {
        if (condition)
        {
            Console.WriteLine("  PASS  " + label);
        }
        else
        {
            failures++;
            Console.WriteLine("  FAIL  " + label);
        }
    }

    private static void Case(string title)
    {
        Console.WriteLine();
        Console.WriteLine("== " + title + " ==");
    }

    private static int Main()
    {
        // 1. Transitive closure with a missing middle dependency.
        Case("transitive closure: A -> B -> C, only A installed");
        var a = Package("A", "1.0.0", true, ("B", "", false));
        var b = Package("B", "1.0.0", false, ("C", "", false));
        var c = Package("C", "1.0.0", false);
        var universe = new List<PMR_ModulePackageInfo> { a, b, c };

        var reportA = PMR_ModuleDependencyResolver.Resolve(a, universe);
        Check("A has one declared dependency", reportA.Links.Count == 1);
        Check("A->B is missing", reportA.Links[0].State == PMR_ModuleDependencyState.Missing);
        Check("A is blocked", reportA.HasBlockingIssue);
        Console.WriteLine("    install order = [" + string.Join(", ",
            reportA.MissingClosure.ConvertAll(p => p.ModuleId).ToArray()) + "]");
        Check("closure resolves B and C (2 entries)", reportA.MissingClosure.Count == 2);
        // B requires C, so C must be installed first: dependency-first ordering.
        Check("C precedes B in install order",
            reportA.MissingClosure.Count == 2 &&
            reportA.MissingClosure[0].ModuleId == "C" &&
            reportA.MissingClosure[1].ModuleId == "B");

        // 2. Install plan must order dependencies before dependents.
        Case("install plan: dependency-before-dependent ordering");
        var plan = PMR_ModuleInstallPlanner.BuildPlan(a, universe);
        Check("plan has 2 installable steps", plan.InstallableCount == 2);
        Check("first step is C (deepest dependency)",
            plan.Steps.Count > 0 && plan.Steps[0].ModuleIdOrDefault() == "C");
        Check("second step is B", plan.Steps.Count > 1 && plan.Steps[1].ModuleIdOrDefault() == "B");
        Check("B is marked as a pulled-in dependency", plan.Steps.Count > 1 && plan.Steps[1].IsDependency);
        Check("plan reports no cycle", plan.Cycles.Count == 0);
        Check("plan reports no unresolved", plan.Unresolved.Count == 0);

        // 3. Optional dependency must not block.
        Case("optional dependency missing does not block");
        var owner = Package("Owner", "1.0.0", true, ("Opt", "2.0.0", true));
        var optUniverse = new List<PMR_ModulePackageInfo> { owner };
        var reportOwner = PMR_ModuleDependencyResolver.Resolve(owner, optUniverse);
        Check("optional edge is OptionalMissing",
            reportOwner.Links.Count == 1 &&
            reportOwner.Links[0].State == PMR_ModuleDependencyState.OptionalMissing);
        Check("owner is not blocked", !reportOwner.HasBlockingIssue);
        Check("optional dep is recorded as OptionalUnresolved, not Unresolved",
            reportOwner.OptionalUnresolved.Count == 1 && reportOwner.Unresolved.Count == 0);

        // 4. Minimum version enforcement.
        Case("minimum version enforcement");
        var needs2 = Package("Needs2", "1.0.0", true, ("Lib", "2.0.0", false));
        var libOld = Package("Lib", "1.5.0", true);
        var oldUniverse = new List<PMR_ModulePackageInfo> { needs2, libOld };
        var reportNeeds2 = PMR_ModuleDependencyResolver.Resolve(needs2, oldUniverse);
        Check("1.5.0 does not satisfy required 2.0.0",
            reportNeeds2.Links[0].State == PMR_ModuleDependencyState.VersionMismatch);
        Check("version mismatch blocks", reportNeeds2.HasBlockingIssue);

        var libNew = Package("Lib", "2.1.0", true);
        var newUniverse = new List<PMR_ModulePackageInfo> { needs2, libNew };
        var reportSatisfied = PMR_ModuleDependencyResolver.Resolve(needs2, newUniverse);
        Check("2.1.0 satisfies required 2.0.0",
            reportSatisfied.Links[0].State == PMR_ModuleDependencyState.Satisfied);
        Check("satisfied is not blocking", !reportSatisfied.HasBlockingIssue);

        // 5. Empty required version means any installed version is fine.
        Case("empty version requirement accepts any version");
        var anyReq = Package("AnyReq", "1.0.0", true, ("Whatever", "", false));
        var whatever = Package("Whatever", "0.0.1", true);
        var anyUniverse = new List<PMR_ModulePackageInfo> { anyReq, whatever };
        Check("unversioned requirement satisfied",
            PMR_ModuleDependencyResolver.Resolve(anyReq, anyUniverse).Links[0].State ==
            PMR_ModuleDependencyState.Satisfied);

        // 6. Cycle detection must terminate and report.
        Case("cycle detection");
        var x = Package("X", "1.0.0", true, ("Y", "", false));
        var y = Package("Y", "1.0.0", false, ("X", "", false));
        var cycleUniverse = new List<PMR_ModulePackageInfo> { x, y };
        var cycleReport = PMR_ModuleDependencyResolver.Resolve(x, cycleUniverse);
        Check("cycle is detected", cycleReport.HasCycle);
        var cyclePlan = PMR_ModuleInstallPlanner.BuildPlan(x, cycleUniverse);
        Check("cyclic plan still terminates with work", cyclePlan.Steps.Count > 0);

        // 7. Installed dependency is skipped in the plan.
        Case("already-installed dependencies are skipped");
        var root = Package("Root", "1.0.0", true, ("Dep", "", false));
        var dep = Package("Dep", "1.0.0", true);
        var installedUniverse = new List<PMR_ModulePackageInfo> { root, dep };
        var installedPlan = PMR_ModuleInstallPlanner.BuildPlan(root, installedUniverse);
        Check("no work when everything is installed", !installedPlan.HasWork);
        Check("installed dep recorded as already installed",
            installedPlan.AlreadyInstalled.Contains("Dep"));

        // 8. Registry definition is satisfied by an installed local instance.
        Case("registry definition vs installed local instance");
        var registryRow = Package("Shared", "1.0.0", false);
        var localInstance = Package("Shared", "1.2.0", true);
        var needsShared = Package("Consumer", "1.0.0", true, ("Shared", "1.0.0", false));
        var mixedUniverse = new List<PMR_ModulePackageInfo>
        {
            needsShared, registryRow, localInstance
        };
        var mixedReport = PMR_ModuleDependencyResolver.Resolve(needsShared, mixedUniverse);
        Check("installed instance satisfies the edge",
            mixedReport.Links[0].State == PMR_ModuleDependencyState.Satisfied);
        Check("edge resolves to the installed instance",
            mixedReport.Links[0].Dependency != null && mixedReport.Links[0].Dependency.WorkspacePath.Length > 0);

        // 9. FindDependents powers the delete-impact warning.
        Case("FindDependents reports reverse edges");
        var dependents = PMR_ModuleDependencyResolver.FindDependents("C", universe);
        Check("C has one dependent (B)", dependents.Count == 1 && dependents[0].ModuleId == "B");

        Console.WriteLine();
        if (failures == 0)
        {
            Console.WriteLine("ALL CHECKS PASSED");
            return 0;
        }

        Console.WriteLine(failures + " CHECK(S) FAILED");
        return 1;
    }
}

internal static class HarnessExtensions
{
    public static string ModuleIdOrDefault(this PMR_ModuleInstallStep step)
    {
        return step?.Package?.ModuleId ?? "<null>";
    }
}
