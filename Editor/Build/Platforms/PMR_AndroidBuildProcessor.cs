using System;
using System.Collections.Generic;
using UnityEditor;

namespace PMR.Editor
{
    internal sealed class PMR_AndroidBuildProcessor : PMR_PlatformBuildProcessor
    {
        public override PMR_BuildPlatform Platform => PMR_BuildPlatform.Android;
        public override BuildTarget Target => BuildTarget.Android;
        public override string OutputDescription => "APK / AAB";

        public override void ValidateProfile(PMR_BuildProfile profile)
        {
            base.ValidateProfile(profile);
            var supported = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
            if (profile.AndroidArchitectures == 0 || (profile.AndroidArchitectures & ~supported) != 0)
                throw new ArgumentException("Select ARMv7 and/or ARM64 for Android.");
            if ((profile.AndroidArchitectures & AndroidArchitecture.ARM64) != 0 && profile.Backend != ScriptingImplementation.IL2CPP)
                throw new ArgumentException("Android ARM64 requires IL2CPP.");
            if (!Enum.IsDefined(typeof(PMR_AndroidPackageFormat), profile.AndroidPackage))
                throw new ArgumentException("Invalid Android package format.");
        }

        public override void Apply(PMR_BuildProfile profile)
        {
            base.Apply(profile);
            PlayerSettings.Android.targetArchitectures = profile.AndroidArchitectures;
            EditorUserBuildSettings.buildAppBundle = profile.AndroidPackage == PMR_AndroidPackageFormat.AAB;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
        }

        public override void CollectMismatches(PMR_BuildProfile profile, List<string> errors)
        {
            base.CollectMismatches(profile, errors);
            if (PlayerSettings.Android.targetArchitectures != profile.AndroidArchitectures)
                errors.Add("Android architectures differ from PMR_Setting.");
            if (EditorUserBuildSettings.buildAppBundle != (profile.AndroidPackage == PMR_AndroidPackageFormat.AAB))
                errors.Add("Android APK/AAB format differs from PMR_Setting.");
            if (EditorUserBuildSettings.exportAsGoogleAndroidProject)
                errors.Add("Android Gradle project export is enabled; this PMR profile requests an APK/AAB.");
        }
    }
}
