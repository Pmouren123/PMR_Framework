using System;
using System.Collections.Generic;
using PMR;
using PMR.Editor;
using UnityEditor;
using UnityEditor.Build;
using PMR_Model;

internal static class Program
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { checks++; return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    public static void Main()
    {
        var settings = PMR_Setting.instance;
        Check(settings.SlotAssetBackend == PMR_SlotAssetBackend.Addressables, "Slot loader must default to Addressables");
        var profiles = new HashSet<PMR_BuildProfile>();
        foreach (var platform in new[] { PMR_BuildPlatform.Android, PMR_BuildPlatform.IOS, PMR_BuildPlatform.Windows, PMR_BuildPlatform.MacOS, PMR_BuildPlatform.WebGL })
        {
            var profile = settings.GetProfile(platform);
            Check(profiles.Add(profile), "Platforms share profile data");
            var processor = PMR_BuildPolicy.GetProcessor(platform);
            processor.ValidateProfile(profile);
            Check(processor.Platform == platform && !string.IsNullOrEmpty(processor.OutputDescription), "Platform processor missing");
            settings.Target = platform;
            EditorUserBuildSettings.activeBuildTarget = processor.Target;
            PMR_BuildPolicy.ApplySelected();
            int writes = PlayerSettings.Writes;
            Check(PMR_BuildPolicy.Inspect(settings, processor.Target).Count == 0, "Apply did not reach actual Unity settings: " + platform);
            PMR_BuildPolicy.Validate(processor.Target);
            Check(writes == PlayerSettings.Writes, "Validation mutated Unity settings");
        }
        Throws<ArgumentOutOfRangeException>(() => settings.GetProfile(PMR_BuildPlatform.Unknown));
        Throws<ArgumentOutOfRangeException>(() => PMR_BuildPolicy.GetProcessor(PMR_BuildPlatform.Unknown));

        foreach (var platform in new[] { PMR_BuildPlatform.IOS, PMR_BuildPlatform.WebGL })
        {
            var profile = settings.GetProfile(platform);
            profile.Backend = ScriptingImplementation.Mono2x;
            Throws<ArgumentException>(() => PMR_BuildPolicy.GetProcessor(platform).Apply(profile));
            profile.Backend = ScriptingImplementation.IL2CPP;
        }
        settings.Target = PMR_BuildPlatform.Android;
        var android = settings.GetProfile(settings.Target);
        var handler = PMR_BuildPolicy.GetProcessor(settings.Target);
        android.Backend = ScriptingImplementation.Mono2x;
        Throws<ArgumentException>(() => handler.ValidateProfile(android));
        android.AndroidArchitectures = AndroidArchitecture.ARMv7;
        handler.ValidateProfile(android);
        android.Backend = ScriptingImplementation.IL2CPP;
        android.AndroidArchitectures = 0;
        Throws<ArgumentException>(() => handler.ValidateProfile(android));
        android.AndroidArchitectures = AndroidArchitecture.ARM64;
        android.Stripping = ManagedStrippingLevel.Disabled;
        Throws<ArgumentException>(() => handler.ValidateProfile(android));
        android.Stripping = ManagedStrippingLevel.High;
        android.AndroidPackage = PMR_AndroidPackageFormat.AAB;
        EditorUserBuildSettings.activeBuildTarget = BuildTarget.Android;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
        PMR_BuildPolicy.ApplySelected();
        Check(EditorUserBuildSettings.buildAppBundle && !EditorUserBuildSettings.exportAsGoogleAndroidProject &&
            PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64, "Android package policy not applied");

        int beforeValidation = PlayerSettings.Writes;
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.Mono2x);
        Check(PMR_BuildPolicy.Inspect(settings, BuildTarget.Android).Count > 0, "Backend drift was not detected");
        Throws<BuildFailedException>(() => PMR_BuildPolicy.Validate(BuildTarget.Android));
        Check(PlayerSettings.Writes == beforeValidation + 1, "Prebuild validation silently fixed settings");
        PMR_BuildPolicy.ApplySelected();
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Low);
        EditorUserBuildSettings.buildAppBundle = false;
        Check(PMR_BuildPolicy.Inspect(settings, BuildTarget.Android).Count == 2, "Package/stripping drift not detected");
        Check(PMR_BuildPolicy.Inspect(settings, BuildTarget.StandaloneWindows64).Count > 0, "Wrong build target accepted");
        Check(PMR_BuildPolicy.Inspect(settings, BuildTarget.StandaloneLinux64).Count > 0, "Unsupported target bypassed mandatory policy");
        Throws<BuildFailedException>(() => PMR_BuildPolicy.Validate(BuildTarget.StandaloneLinux64));

        int beforeFailure = PlayerSettings.Writes;
        EditorUserBuildSettings.activeBuildTarget = BuildTarget.StandaloneWindows64;
        Throws<InvalidOperationException>(PMR_BuildPolicy.ApplySelected);
        BuildPipeline.Supported = false;
        Throws<InvalidOperationException>(PMR_BuildPolicy.SwitchSelectedTarget);
        Check(PlayerSettings.Writes == beforeFailure, "Rejected operation changed Project Settings");
        BuildPipeline.Supported = true;
        EditorApplication.isCompiling = true;
        Throws<InvalidOperationException>(PMR_BuildPolicy.ApplySelected);
        EditorApplication.isCompiling = false;
        PMR_BuildPolicy.SwitchSelectedTarget();
        Check(EditorUserBuildSettings.Switches == 1 && EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android,
            "Target switching did not route to selected platform");
        Check(settings.GetProfile(PMR_BuildPlatform.Windows).Backend == ScriptingImplementation.Mono2x,
            "Android edits modified another platform profile");

        // Unity shares the Standalone settings group; switching desktop policy must apply the selected template again.
        settings.Target = PMR_BuildPlatform.Windows;
        EditorUserBuildSettings.activeBuildTarget = BuildTarget.StandaloneWindows64;
        settings.GetProfile(settings.Target).Backend = ScriptingImplementation.IL2CPP;
        PMR_BuildPolicy.ApplySelected();
        settings.Target = PMR_BuildPlatform.MacOS;
        EditorUserBuildSettings.activeBuildTarget = BuildTarget.StandaloneOSX;
        PMR_BuildPolicy.ApplySelected();
        Check(PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone) == ScriptingImplementation.Mono2x &&
            settings.GetProfile(PMR_BuildPlatform.Windows).Backend == ScriptingImplementation.IL2CPP,
            "Desktop group sharing corrupted platform templates");
        // Slot selection is compiled per target group and must preserve unrelated project symbols.
        PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone, "OTHER_FEATURE");
        string androidDefines = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Android);
        settings.SlotAssetBackend = PMR_SlotAssetBackend.Custom;
        int beforeSlotValidation = PlayerSettings.Writes;
        Check(PMR_BuildPolicy.Inspect(settings, BuildTarget.StandaloneOSX).Count == 1, "Unapplied Slot loader was not detected");
        Throws<BuildFailedException>(() => PMR_BuildPolicy.Validate(BuildTarget.StandaloneOSX));
        Check(PlayerSettings.Writes == beforeSlotValidation, "Slot validation must not change compile symbols");
        PMR_BuildPolicy.ApplySelected();
        Check(PMR_SlotLoadingPolicy.GetAppliedBackend(BuildTarget.StandaloneOSX) == PMR_SlotAssetBackend.Custom &&
            PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone) == "OTHER_FEATURE;PMR_SLOT_CUSTOM_LOADER",
            "Custom Slot selection was not applied or overwrote unrelated symbols");
        Check(PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Android) == androidDefines,
            "Slot selection changed another target group");
        settings.SlotAssetBackend = PMR_SlotAssetBackend.Addressables;
        PMR_BuildPolicy.ApplySelected();
        Check(PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone) == "OTHER_FEATURE" &&
            PMR_SlotLoadingPolicy.GetAppliedBackend(BuildTarget.StandaloneOSX) == PMR_SlotAssetBackend.Addressables,
            "Restoring Addressables must remove only the Slot-specific define");
        var beforeResourcesBackend = PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone);
        var beforeResourcesStripping = PlayerSettings.GetManagedStrippingLevel(BuildTargetGroup.Standalone);
        settings.Target = PMR_BuildPlatform.Android;
        settings.SlotAssetBackend = PMR_SlotAssetBackend.Custom;
        int beforeResourcesApply = PlayerSettings.Writes;
        PMR_SlotLoadingPolicy.ApplySelected();
        Check(PlayerSettings.Writes == beforeResourcesApply + 1 &&
            PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone) == beforeResourcesBackend &&
            PlayerSettings.GetManagedStrippingLevel(BuildTargetGroup.Standalone) == beforeResourcesStripping &&
            settings.Target == PMR_BuildPlatform.Android,
            "Resource child settings must not apply or change publishing profiles");
        Check(PMR_SlotLoadingPolicy.GetAppliedBackend(BuildTarget.StandaloneOSX) == PMR_SlotAssetBackend.Custom &&
            PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Android) == androidDefines,
            "Resource child settings must apply only to the active Unity target");
        settings.SlotAssetBackend = PMR_SlotAssetBackend.Addressables;
        PMR_SlotLoadingPolicy.ApplySelected();
        settings.Target = PMR_BuildPlatform.MacOS;
        settings.SlotAssetBackend = (PMR_SlotAssetBackend)99;
        int beforeInvalidSlot = PlayerSettings.Writes;
        Throws<ArgumentOutOfRangeException>(PMR_BuildPolicy.ApplySelected);
        Check(PlayerSettings.Writes == beforeInvalidSlot, "Invalid Slot loader changed native build settings");
        Console.WriteLine("Build settings checks passed: " + checks);
    }
}
