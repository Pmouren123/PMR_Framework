using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    internal sealed class PMR_SettingProvider : SettingsProvider
    {
        internal const string SettingsPath = "Project/PMR/Setting";
        private static readonly string[] platformLabels = { "Android", "iOS", "Windows", "macOS", "WebGL" };
        private static readonly string[] profileNames = { "android", "ios", "windows", "macos", "webgl" };
        private SerializedObject serializedSettings;
        private string actionError;

        private PMR_SettingProvider() : base(SettingsPath, SettingsScope.Project)
        {
            label = "PMR Setting";
            keywords = new HashSet<string> { "PMR", "Build", "IL2CPP", "Android", "iOS", "Windows", "macOS", "WebGL", "打包", "裁剪" };
        }

        [SettingsProvider]
        private static SettingsProvider CreateProvider() => new PMR_SettingProvider();

        [MenuItem("PMR_Framework/Settings/PMR Setting")]
        private static void Open() => SettingsService.OpenProjectSettings(SettingsPath);

        public override void OnActivate(string searchContext, UnityEngine.UIElements.VisualElement rootElement)
        {
            serializedSettings = new SerializedObject(PMR_Setting.instance);
            Undo.undoRedoPerformed += SaveAfterUndo;
        }

        public override void OnDeactivate()
        {
            Undo.undoRedoPerformed -= SaveAfterUndo;
            serializedSettings?.Dispose();
            serializedSettings = null;
        }

        private static void SaveAfterUndo() => PMR_Setting.instance.SaveSettings();

        public override void OnGUI(string searchContext)
        {
            if (serializedSettings == null) serializedSettings = new SerializedObject(PMR_Setting.instance);
            serializedSettings.Update();
            EditorGUILayout.LabelField("PMR 构建设置", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("选择平台并配置策略，切换到对应 Unity 目标后点击应用，再使用 Unity 构建界面打包。", MessageType.Info);
            EditorGUILayout.HelpBox("所有构建必须与 PMR 配置一致：目标平台、脚本后端、裁剪级别；Android 还包括 APK/AAB 和 CPU 架构。打包前发现差异会停止并列出问题，请先应用对应配置。这项检查只验证设置一致性，仍需真机测试。", MessageType.Info);

            var targetProperty = serializedSettings.FindProperty("target");
            int selected = PMR_InspectorGUI.TabBar(Mathf.Clamp(targetProperty.intValue - 1, 0, 4), platformLabels);
            targetProperty.intValue = selected + 1;
            var platform = (PMR_BuildPlatform)targetProperty.intValue;
            var processor = PMR_BuildPolicy.GetProcessor(platform);
            var profile = serializedSettings.FindProperty(profileNames[selected]);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("输出方式", processor.OutputDescription);
            var backend = profile.FindPropertyRelative("backend");
            if (processor.RequiresIl2Cpp)
            {
                EditorGUILayout.LabelField("脚本后端", "IL2CPP（平台要求）");
                if (backend.intValue != (int)ScriptingImplementation.IL2CPP && GUILayout.Button("修正为 IL2CPP"))
                    backend.intValue = (int)ScriptingImplementation.IL2CPP;
            }
            else
                backend.intValue = EditorGUILayout.Popup("脚本后端", backend.intValue, new[] { "Mono", "IL2CPP" });
            EditorGUILayout.PropertyField(profile.FindPropertyRelative("stripping"), new GUIContent("托管代码裁剪级别"));
            if (platform == PMR_BuildPlatform.Android)
            {
                EditorGUILayout.PropertyField(profile.FindPropertyRelative("androidPackage"), new GUIContent("包格式"));
                EditorGUILayout.PropertyField(profile.FindPropertyRelative("androidArchitectures"), new GUIContent("CPU 架构"));
            }
            if (platform == PMR_BuildPlatform.Windows || platform == PMR_BuildPlatform.MacOS)
                EditorGUILayout.HelpBox("Windows / macOS 的 Unity 后端与裁剪设置共用 Standalone 组。PMR 分别保存模板，换端后请重新应用。", MessageType.Info);

            if (serializedSettings.ApplyModifiedProperties())
            {
                PMR_Setting.instance.SaveSettings();
                actionError = null;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Unity 当前目标", EditorUserBuildSettings.activeBuildTarget.ToString());
            bool available = PMR_BuildPolicy.IsAvailable(platform);
            if (!available) EditorGUILayout.HelpBox("当前 Unity 尚未提供该平台构建支持，请安装对应平台模块。", MessageType.Warning);

            bool idle = !EditorApplication.isCompiling && !EditorApplication.isUpdating &&
                !EditorApplication.isPlayingOrWillChangePlaymode && !BuildPipeline.isBuildingPlayer;
            using (new EditorGUI.DisabledScope(!idle || !available))
            {
                bool isCurrentTarget = EditorUserBuildSettings.activeBuildTarget == processor.Target;
                using (new EditorGUI.DisabledScope(isCurrentTarget))
                    if (GUILayout.Button(isCurrentTarget ? "已是当前平台：" + platformLabels[selected] : "切换 Unity 到所选平台"))
                        QueueAction(PMR_BuildPolicy.SwitchSelectedTarget);
                using (new EditorGUI.DisabledScope(!isCurrentTarget))
                    if (GUILayout.Button("应用到 Unity Project Settings")) QueueAction(PMR_BuildPolicy.ApplySelected);
            }

            DrawStatus(processor);
            if (!string.IsNullOrEmpty(actionError)) EditorGUILayout.HelpBox(actionError, MessageType.Error);
        }

        private void DrawStatus(PMR_PlatformBuildProcessor processor)
        {
            try
            {
                processor.ValidateProfile(PMR_Setting.instance.GetProfile(processor.Platform));
                var errors = PMR_BuildPolicy.Inspect(PMR_Setting.instance, EditorUserBuildSettings.activeBuildTarget);
                if (errors.Count > 0) EditorGUILayout.HelpBox(string.Join("\n", errors), MessageType.Warning);
                else EditorGUILayout.HelpBox("当前设置与构建策略一致。请从 Unity 构建界面打包。", MessageType.Info);
            }
            catch (ArgumentException error) { EditorGUILayout.HelpBox(error.Message, MessageType.Error); }
        }

        private void QueueAction(Action action)
        {
            EditorApplication.delayCall += () =>
            {
                try { action(); actionError = null; }
                catch (Exception error) { actionError = error.Message; Debug.LogError("[PMR_Setting] " + error.Message); }
                SettingsService.RepaintAllSettingsWindow();
            };
        }
    }
}
