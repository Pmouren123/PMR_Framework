using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;

namespace PMR.Editor
{
    /// <summary>Routes build policy to independent platform strategies; never launches a build.</summary>
    public static class PMR_BuildPolicy
    {
        private static readonly PMR_PlatformBuildProcessor[] processors =
        {
            new PMR_AndroidBuildProcessor(), new PMR_IosBuildProcessor(),
            new PMR_WindowsBuildProcessor(), new PMR_MacBuildProcessor(), new PMR_WebGlBuildProcessor()
        };

        public static PMR_PlatformBuildProcessor GetProcessor(PMR_BuildPlatform platform)
        {
            foreach (var processor in processors)
                if (processor.Platform == platform) return processor;
            throw new ArgumentOutOfRangeException(nameof(platform), platform, "Unsupported PMR build platform.");
        }

        public static bool IsAvailable(PMR_BuildPlatform platform)
        {
            var processor = GetProcessor(platform);
            return BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(processor.Target), processor.Target);
        }

        public static void SwitchSelectedTarget()
        {
            RequireIdle();
            var settings = PMR_Setting.instance;
            var processor = GetProcessor(settings.Target);
            RequireAvailable(settings.Target);
            settings.SaveSettings();
            if (EditorUserBuildSettings.activeBuildTarget == processor.Target) return;
            if (!EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildPipeline.GetBuildTargetGroup(processor.Target), processor.Target))
                throw new InvalidOperationException("Unity could not switch to " + processor.Target + ".");
        }

        public static void ApplySelected()
        {
            RequireIdle();
            var settings = PMR_Setting.instance;
            var processor = GetProcessor(settings.Target);
            RequireAvailable(settings.Target);
            if (EditorUserBuildSettings.activeBuildTarget != processor.Target)
                throw new InvalidOperationException("Switch Unity's active target to " + processor.Target + " before applying the profile.");
            var profile = settings.GetProfile(settings.Target);
            PMR_SlotLoaderRegistry.Get(settings.SlotLoaderId).Validate(processor.Target);
            processor.ValidateProfile(profile);
            processor.Apply(profile);
            PMR_SlotLoadingPolicy.Apply(settings.SlotLoaderId, processor.Target);
            settings.SaveSettings();
        }

        /// <summary>Read-only verification, also used by builds started outside the PMR settings page.</summary>
        public static List<string> Inspect(PMR_Setting settings, BuildTarget actualTarget)
        {
            var errors = new List<string>();
            var processor = GetProcessor(settings.Target);
            if (actualTarget != processor.Target)
            {
                errors.Add("Build target " + actualTarget + " differs from PMR_Setting target " + processor.Target + ".");
                return errors;
            }
            processor.CollectMismatches(settings.GetProfile(settings.Target), errors);
            PMR_SlotLoadingPolicy.CollectMismatches(settings.SlotLoaderId, actualTarget, errors);
            return errors;
        }

        public static void Validate(BuildTarget actualTarget)
        {
            List<string> errors;
            try { errors = Inspect(PMR_Setting.instance, actualTarget); }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException)
            { throw new BuildFailedException("[PMR_Setting] " + error.Message); }
            if (errors.Count > 0)
                throw new BuildFailedException("[PMR_Setting] Apply the matching profile before building:\n" + string.Join("\n", errors));
        }

        private static void RequireAvailable(PMR_BuildPlatform platform)
        {
            if (!IsAvailable(platform))
                throw new InvalidOperationException("Unity build support for " + platform + " is unavailable. Install the matching Unity platform module.");
        }

        private static void RequireIdle()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer)
                throw new InvalidOperationException("Wait until Unity is idle in Edit Mode before applying build settings.");
        }
    }
}
