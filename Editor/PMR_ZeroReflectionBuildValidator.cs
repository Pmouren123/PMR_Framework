using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

internal sealed class PMR_ZeroReflectionBuildValidator : IPreprocessBuildWithReport
{
    private static readonly string[] ForbiddenTokens =
    {
        "using System.Reflection",
        "System.Reflection.",
        "using System.Linq.Expressions",
        "Activator.CreateInstance",
        "AppDomain.CurrentDomain.GetAssemblies",
        ".GetCustomAttribute",
        ".GetCustomAttributes",
        "BindingFlags.",
        ".MakeGenericMethod(",
        ".MakeGenericType(",
        ".IsAssignableFrom(",
        ".IsInstanceOfType(",
        "Expression.Compile("
    };

    public int callbackOrder => -1000;

    public void OnPreprocessBuild(BuildReport report)
    {
        Validate(true);
    }

    [MenuItem("PMR_Framework/Debug/Validate Runtime Zero Reflection")]
    private static void ValidateFromMenu()
    {
        Validate(false);
    }

    private static void Validate(bool throwOnFailure)
    {
        string root = FindFrameworkRoot();
        var violations = new List<string>();

        foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            if (IsEditorOnly(file, root)) continue;

            string source = File.ReadAllText(file);
            for (int i = 0; i < ForbiddenTokens.Length; i++)
            {
                if (source.IndexOf(ForbiddenTokens[i], StringComparison.Ordinal) < 0) continue;
                violations.Add(ToAssetPath(file) + " -> " + ForbiddenTokens[i]);
            }
        }

        if (violations.Count == 0)
        {
            Debug.Log("[PMR] Runtime zero-reflection validation passed.");
            return;
        }

        string message = "PMR player runtime contains forbidden reflection APIs:\n" +
                         string.Join("\n", violations);
        if (throwOnFailure)
            throw new BuildFailedException(message);
        Debug.LogError(message);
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

    private static bool IsEditorOnly(string file, string root)
    {
        string relative = file.Substring(root.Length).Replace('\\', '/');
        return relative.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0 ||
               relative.StartsWith("/Editor/", StringComparison.OrdinalIgnoreCase) ||
               relative.IndexOf("/Skills/", StringComparison.OrdinalIgnoreCase) >= 0 ||
               relative.StartsWith("/Skills/", StringComparison.OrdinalIgnoreCase) ||
               relative.IndexOf("/wiki/", StringComparison.OrdinalIgnoreCase) >= 0 ||
               relative.StartsWith("/wiki/", StringComparison.OrdinalIgnoreCase) ||
               relative.IndexOf("/.tmp-build/", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string ToAssetPath(string absolutePath)
    {
        return absolutePath.Replace('\\', '/').Replace(Application.dataPath.Replace('\\', '/'), "Assets");
    }
}
