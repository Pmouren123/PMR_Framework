using System;
using System.Collections.Generic;
using UnityEditor;

namespace PMR.Editor
{
    /// <summary>Editor build strategy. Platform implementations stay selectable on every Editor host.</summary>
    public abstract class PMR_PlatformBuildProcessor
    {
        public abstract PMR_BuildPlatform Platform { get; }
        public abstract BuildTarget Target { get; }
        public abstract string OutputDescription { get; }
        public virtual bool RequiresIl2Cpp => false;

        public virtual void ValidateProfile(PMR_BuildProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (profile.Backend != ScriptingImplementation.Mono2x && profile.Backend != ScriptingImplementation.IL2CPP)
                throw new ArgumentException("Only Mono and IL2CPP backends are supported.");
            if (RequiresIl2Cpp && profile.Backend != ScriptingImplementation.IL2CPP)
                throw new ArgumentException(Platform + " requires IL2CPP.");
            if (!Enum.IsDefined(typeof(ManagedStrippingLevel), profile.Stripping))
                throw new ArgumentException("Invalid managed stripping level.");
            if (profile.Backend == ScriptingImplementation.IL2CPP && profile.Stripping == ManagedStrippingLevel.Disabled)
                throw new ArgumentException("IL2CPP requires a managed stripping level other than Disabled.");
        }

        public virtual void Apply(PMR_BuildProfile profile)
        {
            ValidateProfile(profile);
            PMR_PlayerBuildSettings.SetBackend(Target, profile.Backend);
            PMR_PlayerBuildSettings.SetStripping(Target, profile.Stripping);
        }

        public virtual void CollectMismatches(PMR_BuildProfile profile, List<string> errors)
        {
            ValidateProfile(profile);
            if (PMR_PlayerBuildSettings.GetBackend(Target) != profile.Backend)
                errors.Add("Scripting Backend differs from PMR_Setting (expected " + profile.Backend + ").");
            if (PMR_PlayerBuildSettings.GetStripping(Target) != profile.Stripping)
                errors.Add("Managed Stripping Level differs from PMR_Setting (expected " + profile.Stripping + ").");
        }
    }

    // Version-specific Unity calls have one owner instead of being repeated in every platform handler.
    internal static class PMR_PlayerBuildSettings
    {
#if UNITY_2023_1_OR_NEWER
        private static UnityEditor.Build.NamedBuildTarget Group(BuildTarget target) =>
            UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(target));
#else
        private static BuildTargetGroup Group(BuildTarget target) => BuildPipeline.GetBuildTargetGroup(target);
#endif
        internal static ScriptingImplementation GetBackend(BuildTarget target) => PlayerSettings.GetScriptingBackend(Group(target));
        internal static ManagedStrippingLevel GetStripping(BuildTarget target) => PlayerSettings.GetManagedStrippingLevel(Group(target));
        internal static void SetBackend(BuildTarget target, ScriptingImplementation value) => PlayerSettings.SetScriptingBackend(Group(target), value);
        internal static void SetStripping(BuildTarget target, ManagedStrippingLevel value) => PlayerSettings.SetManagedStrippingLevel(Group(target), value);

#if UNITY_2023_1_OR_NEWER
        internal static string GetDefines(BuildTarget target) => PlayerSettings.GetScriptingDefineSymbols(Group(target));
        internal static void SetDefines(BuildTarget target, string value) => PlayerSettings.SetScriptingDefineSymbols(Group(target), value);
#else
        internal static string GetDefines(BuildTarget target) => PlayerSettings.GetScriptingDefineSymbolsForGroup(Group(target));
        internal static void SetDefines(BuildTarget target, string value) => PlayerSettings.SetScriptingDefineSymbolsForGroup(Group(target), value);
#endif
    }
}
