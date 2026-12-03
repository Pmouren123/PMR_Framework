#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using PMR.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.UIElements;

namespace PMR.Tests
{
    /// <summary>Run only in an isolated project; it intentionally changes that project's Player Settings.</summary>
    public static class BuildSettingsUnityChecks
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("PMR_Setting native check failed: " + message);
        }

        public static void Write()
        {
            var settings = PMR_Setting.instance;
            settings.Target = PMR_BuildPlatform.Windows;
            settings.GetProfile(PMR_BuildPlatform.Windows).Backend = ScriptingImplementation.Mono2x;
            settings.GetProfile(PMR_BuildPlatform.Windows).Stripping = ManagedStrippingLevel.High;
            settings.GetProfile(PMR_BuildPlatform.Android).AndroidPackage = PMR_AndroidPackageFormat.AAB;
            settings.SaveSettings();
            Check(EditorUserBuildSettings.activeBuildTarget == BuildTarget.StandaloneWindows64, "Use a Windows x64 verification project");
            PMR_BuildPolicy.ApplySelected();
            Check(PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Standalone) == ManagedStrippingLevel.High,
                "Applying policy did not change native PlayerSettings");
            PMR_BuildPolicy.Validate(BuildTarget.StandaloneWindows64);
            Check(File.Exists("ProjectSettings/PMR_Setting.asset"), "Policy file was not saved");

            // Use the actual settings-provider lifecycle so Undo also persists to disk.
            Type providerType = typeof(PMR_Setting).Assembly.GetType("PMR.Editor.PMR_SettingProvider", true);
            var provider = (SettingsProvider)providerType.GetMethod("CreateProvider", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            provider.OnActivate("", new VisualElement());
            try
            {
                using (var serialized = new SerializedObject(settings))
                {
                    serialized.FindProperty("windows").FindPropertyRelative("stripping").intValue = (int)ManagedStrippingLevel.Medium;
                    serialized.ApplyModifiedProperties();
                    settings.SaveSettings();
                }
                Check(PMR_BuildPolicy.Inspect(settings, BuildTarget.StandaloneWindows64).Count > 0, "Edited policy did not affect validation");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Check(settings.GetProfile(PMR_BuildPlatform.Windows).Stripping == ManagedStrippingLevel.High, "Policy Undo failed");
            }
            finally { provider.OnDeactivate(); }

            settings.SaveSettings();
            PMR_BuildPolicy.Validate(BuildTarget.StandaloneWindows64);
            bool wrongTargetRejected = false;
            try { PMR_BuildPolicy.Validate(BuildTarget.Android); }
            catch (BuildFailedException) { wrongTargetRejected = true; }
            Check(wrongTargetRejected, "Build target mismatch was accepted");
            Check(PMR_Environment.IsEditor && !PMR_Environment.IsIl2Cpp, "Editor environment isolation failed");
            Debug.Log("PMR_SETTING_NATIVE_WRITE_PASS");
        }

        public static void Read()
        {
            var settings = PMR_Setting.instance;
            Check(settings.Target == PMR_BuildPlatform.Windows, "Project policy did not survive restart");
            Check(settings.GetProfile(PMR_BuildPlatform.Windows).Stripping == ManagedStrippingLevel.High, "Undone policy was not persisted");
            Check(settings.GetProfile(PMR_BuildPlatform.Android).AndroidPackage == PMR_AndroidPackageFormat.AAB, "Independent Android profile was not persisted");
            PMR_BuildPolicy.Validate(BuildTarget.StandaloneWindows64);
            Debug.Log("PMR_SETTING_NATIVE_READ_PASS");
        }
    }
}
#endif
