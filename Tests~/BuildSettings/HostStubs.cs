using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class SerializeField : Attribute { }
    public static class Debug { public static bool isDebugBuild; }
}
namespace UnityEditor
{
    public class FilePathAttribute : Attribute
    {
        public enum Location { ProjectFolder }
        public FilePathAttribute(string path, Location location) { }
    }
    public class ScriptableSingleton<T> where T : new()
    {
        public static T instance { get; } = new T();
        public int Saves;
        protected void Save(bool text) { Saves++; }
    }
    public enum ScriptingImplementation { Mono2x, IL2CPP }
    public enum ManagedStrippingLevel { Disabled, Low, Medium, High, Minimal }
    [Flags] public enum AndroidArchitecture { ARMv7 = 1, ARM64 = 2 }
    public enum BuildTarget { Android, iOS, StandaloneWindows64, StandaloneOSX, WebGL, StandaloneLinux64 }
    public enum BuildTargetGroup { Android, iOS, Standalone, WebGL }
    public static class BuildPipeline
    {
        public static bool isBuildingPlayer;
        public static bool Supported = true;
        public static bool IsBuildTargetSupported(BuildTargetGroup group, BuildTarget target) => Supported;
        public static BuildTargetGroup GetBuildTargetGroup(BuildTarget target) => target switch
        {
            BuildTarget.Android => BuildTargetGroup.Android,
            BuildTarget.iOS => BuildTargetGroup.iOS,
            BuildTarget.WebGL => BuildTargetGroup.WebGL,
            _ => BuildTargetGroup.Standalone
        };
    }
    public static class EditorApplication
    {
        public static bool isCompiling, isUpdating, isPlayingOrWillChangePlaymode;
    }
    public static class EditorUserBuildSettings
    {
        public static bool buildAppBundle, exportAsGoogleAndroidProject;
        public static BuildTarget activeBuildTarget = BuildTarget.StandaloneWindows64;
        public static int Switches;
        public static bool SwitchActiveBuildTargetAsync(BuildTargetGroup group, BuildTarget target)
        { Switches++; activeBuildTarget = target; return true; }
    }
    public static class PlayerSettings
    {
        public static int Writes;
        private static readonly Dictionary<BuildTargetGroup, ScriptingImplementation> backends = new();
        private static readonly Dictionary<BuildTargetGroup, ManagedStrippingLevel> stripping = new();
        private static readonly Dictionary<BuildTargetGroup, string> defines = new();
        public static string GetScriptingDefineSymbolsForGroup(BuildTargetGroup target) => defines.GetValueOrDefault(target) ?? string.Empty;
        public static void SetScriptingDefineSymbolsForGroup(BuildTargetGroup target, string value) { Writes++; defines[target] = value; }
        public static string GetScriptingDefineSymbols(Build.NamedBuildTarget target) => GetScriptingDefineSymbolsForGroup(target.Group);
        public static void SetScriptingDefineSymbols(Build.NamedBuildTarget target, string value) => SetScriptingDefineSymbolsForGroup(target.Group, value);
        public static ScriptingImplementation GetScriptingBackend(BuildTargetGroup target) => backends.GetValueOrDefault(target);
        public static ManagedStrippingLevel GetManagedStrippingLevel(BuildTargetGroup target) => stripping.GetValueOrDefault(target);
        public static void SetScriptingBackend(BuildTargetGroup target, ScriptingImplementation value) { Writes++; backends[target] = value; }
        public static void SetManagedStrippingLevel(BuildTargetGroup target, ManagedStrippingLevel value) { Writes++; stripping[target] = value; }
        public static ScriptingImplementation GetScriptingBackend(Build.NamedBuildTarget target) => GetScriptingBackend(target.Group);
        public static ManagedStrippingLevel GetManagedStrippingLevel(Build.NamedBuildTarget target) => GetManagedStrippingLevel(target.Group);
        public static void SetScriptingBackend(Build.NamedBuildTarget target, ScriptingImplementation value) => SetScriptingBackend(target.Group, value);
        public static void SetManagedStrippingLevel(Build.NamedBuildTarget target, ManagedStrippingLevel value) => SetManagedStrippingLevel(target.Group, value);
        public static class Android { public static AndroidArchitecture targetArchitectures; }
    }
}
namespace UnityEditor.Build
{
    public struct NamedBuildTarget
    {
        public UnityEditor.BuildTargetGroup Group;
        public static NamedBuildTarget FromBuildTargetGroup(UnityEditor.BuildTargetGroup group) => new NamedBuildTarget { Group = group };
    }
    public class BuildFailedException : Exception { public BuildFailedException(string message) : base(message) { } }
}
