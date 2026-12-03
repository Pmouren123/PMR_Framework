using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PMR;
using UnityEditor.Compilation;

/// <summary>Execute through the Unity MCP C# runner, or compile into a temporary Editor assembly.</summary>
public static class AssemblyOwnershipChecks
{
    public static string Run()
    {
        var editor = CompilationPipeline.GetAssemblies(AssembliesType.Editor);
        var player = CompilationPipeline.GetAssemblies(AssembliesType.Player);
        var byName = editor.ToDictionary(a => a.name);
        var moduleOwners = new Dictionary<string, string>
        {
            ["pmr_-audio"] = "PMR.Audio",
            ["pmr_-ui"] = "PMR.UI",
            ["pmr_-storage"] = "PMR.Storage",
            ["pmr_-room-net"] = "PMR.RoomNet",
            ["pmr_-steam_-net"] = "PMR.SteamNet",
            ["unity-project-matrix"] = "PMR.ProjectMatrix"
        };
        foreach (var owner in moduleOwners)
        {
            Require(byName.ContainsKey(owner.Value), "Missing runtime assembly: " + owner.Value);
            Require(player.Any(a => a.name == owner.Value), "Missing player assembly: " + owner.Value);
            Require(byName[owner.Value].sourceFiles.All(p => Normalize(p).Contains("/Modules/" + owner.Key + "/Runtime/")),
                "Runtime assembly contains another owner's sources: " + owner.Value);
        }

        foreach (var assembly in editor.Where(a => a.sourceFiles.Any(p => Normalize(p).Contains("/pmr_-framework/"))))
        {
            string definition = Normalize(CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.name));
            foreach (string file in assembly.sourceFiles)
            {
                string path = Normalize(file);
                int modules = path.IndexOf("/pmr_-framework/Modules/", StringComparison.Ordinal);
                if (modules < 0) continue;
                string relative = path.Substring(modules + "/pmr_-framework/Modules/".Length);
                string owner = relative.Substring(0, relative.IndexOf('/'));
                Require(definition.Contains("/Modules/" + owner + "/"),
                    file + " leaked into " + assembly.name);
            }
        }

        foreach (string coreName in new[] { "PMRFramework", "PMRFrameworkEditor" })
        {
            var core = byName[coreName];
            Require(core.sourceFiles.All(p => !Normalize(p).Contains("/pmr_-framework/Modules/")), coreName + " contains module sources.");
            Require(core.assemblyReferences.All(a => !Normalize(
                CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(a.name)).Contains("/pmr_-framework/Modules/")),
                coreName + " references an optional module.");
        }
        Require(typeof(CLIRunTimeCore).Assembly == typeof(CLIRuntimeHelper).Assembly &&
            typeof(CLIRuntimeHelper).Assembly.GetName().Name == "PMRFramework", "CLI ownership changed.");
        Require(byName["PMRFramework"].sourceFiles.Any(p => Normalize(p).EndsWith("/CLIRunTimeCore/UI/CLIRuntimeHelper.cs")),
            "CLI Helper left the core directory.");
        Require(byName["PMR.SteamNet"].assemblyReferences.Any(a => a.name == "PMR.RoomNet"), "SteamNet must reference RoomNet.");
        Require(!byName["PMR.RoomNet"].assemblyReferences.Any(a => a.name.StartsWith("PMR.SteamNet", StringComparison.Ordinal)),
            "RoomNet must not reference SteamNet.");

        foreach (var assembly in player.Where(a => a.sourceFiles.Any(p => Normalize(p).Contains("/pmr_-framework/"))))
        {
            Require((assembly.flags & AssemblyFlags.EditorAssembly) == 0, "Editor assembly in player: " + assembly.name);
            Require(!assembly.sourceFiles.Any(p => Normalize(p).Split('/').Contains("Editor")),
                "Editor source in player: " + assembly.name);
            Require(assembly.assemblyReferences.All(a => (a.flags & AssemblyFlags.EditorAssembly) == 0),
                "Runtime-to-Editor dependency: " + assembly.name);
        }
        Require(player.All(a => a.compiledAssemblyReferences.All(p => Path.GetFileName(p) != "EPPlus.dll")),
            "EPPlus is referenced by player scripts.");
        foreach (var assembly in editor)
            if (assembly.compiledAssemblyReferences.Any(p => Path.GetFileName(p) == "EPPlus.dll"))
                Require(assembly.name == "PMRExcelEditor", "EPPlus leaked into " + assembly.name);
        Require(byName["PMRExcelEditor"].compiledAssemblyReferences.Any(p => Path.GetFileName(p) == "EPPlus.dll"),
            "Excel lost its explicit EPPlus reference.");

        var active = new HashSet<string>();
        var visited = new HashSet<string>();
        foreach (var assembly in editor) Visit(assembly, active, visited);
        return "PASS: module source ownership, core isolation, CLI ownership, SteamNet dependency, " +
            "Editor/player boundaries, explicit EPPlus reference and acyclic compilation graph. Core scripts=" +
            byName["PMRFramework"].sourceFiles.Length;
    }

    private static void Visit(UnityEditor.Compilation.Assembly assembly, HashSet<string> active, HashSet<string> visited)
    {
        if (visited.Contains(assembly.name)) return;
        Require(active.Add(assembly.name), "Assembly dependency cycle: " + assembly.name);
        foreach (var dependency in assembly.assemblyReferences) Visit(dependency, active, visited);
        active.Remove(assembly.name);
        visited.Add(assembly.name);
    }

    private static string Normalize(string path) => (path ?? "").Replace('\\', '/');
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
