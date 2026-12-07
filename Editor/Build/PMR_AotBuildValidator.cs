using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using PMR;
using PMR_Model;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;

/// <summary>Rejects IL2CPP builds that would silently lose attributed registrations.</summary>
public sealed class PMR_AotBuildValidator : IPreprocessBuildWithReport
{
    public int callbackOrder => -1000;

    public void OnPreprocessBuild(BuildReport report)
    {
#if UNITY_2023_1_OR_NEWER
        var target = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(report.summary.platform));
#else
        var target = BuildPipeline.GetBuildTargetGroup(report.summary.platform);
#endif
        if (PlayerSettings.GetScriptingBackend(target) == ScriptingImplementation.IL2CPP) ValidateForTarget(report.summary.platform);
    }

    public static void Validate() => ValidateForTarget(EditorUserBuildSettings.activeBuildTarget);

    public static void ValidateForTarget(BuildTarget target)
    {
        var playerAssemblies = new HashSet<string>(CompilationPipeline.GetAssemblies(AssembliesType.Player).Select(a => a.name));
        var editorOnlyAssemblies = new HashSet<string>(CompilationPipeline.GetAssemblies(AssembliesType.Editor)
            .Select(a => a.name).Where(name => !playerAssemblies.Contains(name)));
        var excludedPlugins = new HashSet<string>(PluginImporter.GetAllImporters()
            .Where(p => !p.isNativePlugin && !p.GetCompatibleWithPlatform(target))
            .Select(p => Path.GetFileNameWithoutExtension(p.assetPath)));
        var failures = new List<string>();
#if UNITY_6000_6_OR_NEWER
        var loaded = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies();
#else
        var loaded = AppDomain.CurrentDomain.GetAssemblies();
#endif
        foreach (var assembly in loaded)
        {
            if (assembly.IsDynamic) continue;
            string name = assembly.GetName().Name;
            bool core = assembly == typeof(PMR_RuntimeRegistry).Assembly;
            if (!core && (editorOnlyAssemblies.Contains(name) || excludedPlugins.Contains(name))) continue;
            if (!core && !assembly.GetReferencedAssemblies().Any(a => a.Name == typeof(PMR_RuntimeRegistry).Assembly.GetName().Name)) continue;
            bool attributed = Types(assembly).Any(t => !t.IsAbstract && !t.ContainsGenericParameters &&
                (t.IsDefined(typeof(RegisterSystemAttribute), false) || t.IsDefined(typeof(RegisterModelAttribute), false) ||
                 t.IsDefined(typeof(RegisterCommandAttribute), false)) ||
                typeof(PMR_BaseModel).IsAssignableFrom(t) && t.GetFields(BindingFlags.Instance | BindingFlags.Static |
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Any(field => field.IsDefined(typeof(DigOnInitAttribute), false)));
            if (!core && (!attributed || (!playerAssemblies.Contains(name) && IsEditorAssembly(assembly)))) continue;
            var generated = assembly.GetCustomAttribute<PMR_GeneratedAssemblyAttribute>();
            if (generated == null || generated.Version != PMR_GeneratedRegistry.ProtocolVersion)
                failures.Add(name + ": missing/current PMR generated registrations. Keep Analyzers/PMR.RegistrationGenerator.dll " +
                    "and its RoslynAnalyzer .meta label, then recompile. Attributed precompiled DLLs must be rebuilt with the generator " +
                    "or migrated to explicit registration (including CLI metadata/invokers).");
        }
        if (failures.Count > 0) throw new BuildFailedException("PMR IL2CPP preflight failed:\n" + string.Join("\n", failures));
    }

    private static bool IsEditorAssembly(System.Reflection.Assembly assembly) =>
        assembly.GetReferencedAssemblies().Any(a => a.Name == "UnityEditor" || a.Name.StartsWith("UnityEditor.", StringComparison.Ordinal));

    private static IEnumerable<Type> Types(System.Reflection.Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException error) { return error.Types.Where(t => t != null); }
    }
}
