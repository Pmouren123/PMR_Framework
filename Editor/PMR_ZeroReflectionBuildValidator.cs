using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public sealed class PMR_ZeroReflectionBuildValidator : IPreprocessBuildWithReport
{
    private static readonly string[] ForbiddenTokens =
    {
        "using System.Reflection",
        "System.Reflection.",
        "using System.Linq.Expressions",
        "Activator.CreateInstance",
        "AppDomain.CurrentDomain.GetAssemblies",
        ".GetCustomAttributes",
        "BindingFlags.",
        ".MakeGenericMethod(",
        ".MakeGenericType(",
        "Expression.Compile("
    };

    public int callbackOrder => -1000;

    public void OnPreprocessBuild(BuildReport report)
    {
        Apply(Scan(), throwOnCoreFailure: true);
    }

    public static string DescribeScan()
    {
        return Apply(Scan(), throwOnCoreFailure: false);
    }

    public readonly struct ScanResult
    {
        public ScanResult(IReadOnlyList<string> coreViolations, IReadOnlyList<string> moduleViolations)
        {
            CoreViolations = coreViolations;
            ModuleViolations = moduleViolations;
        }

        public IReadOnlyList<string> CoreViolations { get; }
        public IReadOnlyList<string> ModuleViolations { get; }
    }

    public static ScanResult Scan()
    {
        string root = FindFrameworkRoot();
        var coreViolations = new List<string>();
        var moduleViolations = new List<string>();

        foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            if (IsSkipped(file, root)) continue;

            string source = File.ReadAllText(file);
            string assetPath = ToAssetPath(file);
            bool core = IsCoreRuntime(file, root);
            for (int i = 0; i < ForbiddenTokens.Length; i++)
            {
                if (source.IndexOf(ForbiddenTokens[i], StringComparison.Ordinal) < 0) continue;
                string line = assetPath + " -> " + ForbiddenTokens[i];
                if (core)
                    coreViolations.Add(line);
                else
                    moduleViolations.Add(line);
            }
        }

        return new ScanResult(coreViolations, moduleViolations);
    }

    private static string Apply(ScanResult result, bool throwOnCoreFailure)
    {
        var builder = new StringBuilder();

        if (result.ModuleViolations.Count > 0)
        {
            builder.Append("[PMR] Optional module runtime still contains reflection APIs (does not fail the player build):\n");
            builder.Append(string.Join("\n", result.ModuleViolations));
            Debug.LogWarning(builder.ToString());
        }

        if (result.CoreViolations.Count > 0)
        {
            string message = "PMR player runtime contains forbidden reflection APIs:\n" +
                             string.Join("\n", result.CoreViolations);
            if (throwOnCoreFailure)
                throw new BuildFailedException(message);

            Debug.LogError(message);
            if (builder.Length > 0)
                builder.Append('\n');
            builder.Append(message);
            return builder.ToString();
        }

        const string passed = "[PMR] Runtime zero-reflection validation passed.";
        Debug.Log(passed);
        if (builder.Length > 0)
        {
            builder.Append('\n');
            builder.Append(passed);
            return builder.ToString();
        }

        return passed;
    }

    private static string FindFrameworkRoot()
    {
        string[] guids = AssetDatabase.FindAssets("PMR_RuntimeRegistry t:MonoScript");
        if (guids.Length == 0)
            throw new BuildFailedException("Cannot locate PMR_RuntimeRegistry.cs.");

        string assetPath = AssetDatabase.GUIDToAssetPath(guids[0]);
        string absolutePath = Path.GetFullPath(assetPath);
        DirectoryInfo directory = Directory.GetParent(absolutePath);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PMRFramework.asmdef")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new BuildFailedException("Cannot locate PMRFramework.asmdef.");
    }

    private static bool IsSkipped(string file, string root)
    {
        string relative = RelativePath(file, root);
        return ContainsSegment(relative, "/Editor/") ||
               StartsWithSegment(relative, "/Editor/") ||
               ContainsSegment(relative, "/AttributeRegistration/") ||
               StartsWithSegment(relative, "/AttributeRegistration/") ||
               ContainsSegment(relative, "/Skills/") ||
               StartsWithSegment(relative, "/Skills/") ||
               ContainsSegment(relative, "/wiki/") ||
               StartsWithSegment(relative, "/wiki/") ||
               ContainsSegment(relative, "/Documentation/") ||
               ContainsSegment(relative, "/Example/") ||
               ContainsSegment(relative, "/Examples/") ||
               ContainsSegment(relative, "/Tests/") ||
               ContainsSegment(relative, "/Samples/") ||
               ContainsSegment(relative, "/.tmp-build/");
    }

    private static bool IsCoreRuntime(string file, string root)
    {
        string relative = RelativePath(file, root);
        return StartsWithSegment(relative, "/Base/") ||
               StartsWithSegment(relative, "/Core/") ||
               StartsWithSegment(relative, "/Interfaces/") ||
               StartsWithSegment(relative, "/Utilities/");
    }

    private static string RelativePath(string file, string root)
    {
        return file.Substring(root.Length).Replace('\\', '/');
    }

    private static bool StartsWithSegment(string relative, string segment)
    {
        return relative.StartsWith(segment, StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContainsSegment(string relative, string segment)
    {
        return relative.IndexOf(segment, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string ToAssetPath(string absolutePath)
    {
        return absolutePath.Replace('\\', '/').Replace(Application.dataPath.Replace('\\', '/'), "Assets");
    }
}
