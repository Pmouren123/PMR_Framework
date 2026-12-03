using System;
using System.Collections.Generic;
using System.IO;
using PMR;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>Keeps the runtime CLI input component in the framework that owns CLI execution.</summary>
public sealed class PMR_CliOwnershipBuildValidator : IPreprocessBuildWithReport
{
    public int callbackOrder => -1001;

    public void OnPreprocessBuild(BuildReport report) => Validate();

    /// <summary>Throws when the CLI Helper has left its required assembly or source location.</summary>
    public static void Validate()
    {
        string report = Inspect(out bool valid);
        if (!valid)
            throw new BuildFailedException(report);
    }

    /// <summary>Returns the same ownership report without failing a build or modifying assets.</summary>
    public static string Describe() => Inspect(out _);

    private static string Inspect(out bool valid)
    {
        var failures = new List<string>();
        var coreAssembly = typeof(CLIRunTimeCore).Assembly;
        var helperAssembly = typeof(CLIRuntimeHelper).Assembly;
        if (coreAssembly.GetName().Name != "PMRFramework" || helperAssembly != coreAssembly)
        {
            failures.Add("CLIRunTimeCore and CLIRuntimeHelper must both belong to PMRFramework. " +
                         "Actual assemblies: " + coreAssembly.GetName().Name + " / " + helperAssembly.GetName().Name + ".");
        }

        string root = FindFrameworkRoot();
        if (root == null)
        {
            failures.Add("Cannot locate the CLIRunTimeCore MonoScript beside PMRFramework.asmdef.");
        }
        else
        {
            string expectedPath = root + "/CLIRunTimeCore/UI/CLIRuntimeHelper.cs";
            MonoScript helperScript = AssetDatabase.LoadAssetAtPath<MonoScript>(expectedPath);
            if (helperScript == null || helperScript.GetClass() != typeof(CLIRuntimeHelper))
                failures.Add("CLIRuntimeHelper must be defined by " + expectedPath +
                             ". It cannot move into an optional module or a separate assembly.");
        }

        valid = failures.Count == 0;
        return valid
            ? "[PMR] CLI ownership validation passed: CLIRuntimeHelper is in PMRFramework/CLIRunTimeCore."
            : "PMR CLI ownership validation failed:\n" + string.Join("\n", failures);
    }

    private static string FindFrameworkRoot()
    {
        foreach (string guid in AssetDatabase.FindAssets("CLIRunTimeCore t:MonoScript"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.Equals(Path.GetFileName(path), "CLIRunTimeCore.cs", StringComparison.Ordinal))
                continue;

            MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
            if (script == null || script.GetClass() != typeof(CLIRunTimeCore))
                continue;

            string folder = Path.GetDirectoryName(path);
            string root = folder == null ? null : Path.GetDirectoryName(folder)?.Replace('\\', '/');
            if (root != null && AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(root + "/PMRFramework.asmdef") != null)
                return root;
        }
        return null;
    }
}
