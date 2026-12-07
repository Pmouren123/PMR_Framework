using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PMR_Model;

namespace PMR.Editor
{
    internal sealed class PMR_SettingProvider : SettingsProvider
    {
        internal const string SettingsPath = "Project/PMR/Setting";
        internal const string ResourceSettingsPath = SettingsPath + "/资源";
        internal const string PlatformSettingsPath = SettingsPath + "/发布平台";
        private enum Page { Overview, Resources, Platforms }
        private readonly Page page;
        private static readonly string[] platformLabels = { "Android", "iOS", "Windows", "macOS", "WebGL" };
        private static readonly string[] profileNames = { "android", "ios", "windows", "macos", "webgl" };
        private SerializedObject serializedSettings;
        private string actionError;

        private PMR_SettingProvider(string path = SettingsPath, Page page = Page.Overview) : base(path, SettingsScope.Project)
        {
            this.page = page;
            label = page == Page.Resources ? "资源" : page == Page.Platforms ? "发布平台" : "PMR Setting";
            keywords = new HashSet<string> { "PMR", "Build", "IL2CPP", "Android", "iOS", "Windows", "macOS", "WebGL", "Slot", "Addressables", "资源", "打包", "裁剪" };
        }

        [SettingsProvider]
        private static SettingsProvider CreateProvider() => new PMR_SettingProvider();

        [SettingsProviderGroup]
        private static SettingsProvider[] CreateChildProviders() => new SettingsProvider[]
        {
            new PMR_SettingProvider(ResourceSettingsPath, Page.Resources),
            new PMR_SettingProvider(PlatformSettingsPath, Page.Platforms)
        };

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
            if (page == Page.Resources) DrawResources();
            else if (page == Page.Platforms) DrawPlatforms();
            else
            {
                EditorGUILayout.LabelField("PMR 项目设置", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("从左侧子项选择需要配置的功能。", MessageType.Info);
                if (GUILayout.Button("资源")) SettingsService.OpenProjectSettings(ResourceSettingsPath);
                if (GUILayout.Button("发布平台")) SettingsService.OpenProjectSettings(PlatformSettingsPath);
            }
            if (!string.IsNullOrEmpty(actionError)) EditorGUILayout.HelpBox(actionError, MessageType.Error);
        }

        private void DrawResources()
        {
            EditorGUILayout.LabelField("资源", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Slot 资源加载", EditorStyles.boldLabel);
            try
            {
                string id = PMR_Setting.instance.SlotLoaderId;
                var configs = PMR_SlotLoaderRegistry.Configurations;
                var ids = configs.Select(config => config.Id).ToList();
                var names = configs.Select(config => config.DisplayName).ToList();
                int current = ids.IndexOf(id);
                if (current < 0) { current = ids.Count; ids.Add(id); names.Add("未安装：" + id); }
                int selected = EditorGUILayout.Popup("默认加载器", current, names.ToArray());
                if (selected != current)
                {
                    var config = PMR_SlotLoaderRegistry.Get(ids[selected]);
                    serializedSettings.FindProperty("slotLoaderId").stringValue = config.Id;
                    serializedSettings.FindProperty("slotAssetBackend").intValue = (int)config.Backend;
                    SaveChanges();
                    id = config.Id;
                }
                var target = EditorUserBuildSettings.activeBuildTarget;
                string applied = PMR_SlotLoadingPolicy.GetAppliedLoaderId(target);
                EditorGUILayout.LabelField("当前应用的加载器", PMR_SlotLoaderRegistry.Get(applied).DisplayName);
                EditorGUILayout.LabelField("Unity 当前目标", target.ToString());
                bool available = PMR_SlotLoaderRegistry.TryGet(id, out var selectedConfig);
                if (available)
                {
                    using (new EditorGUI.DisabledScope(!IsIdle)) selectedConfig.DrawSettings();
                    // Extension controls own their serialized settings; do not overwrite their changes with a stale snapshot.
                    serializedSettings.Update();
                }
                else EditorGUILayout.HelpBox("所选加载器未安装。请安装对应模块，或选择其他加载器。", MessageType.Error);
                EditorGUILayout.HelpBox("修改后应用到当前目标，等待重编译后生效。Slot 加载与 Model 就绪互不等待。", MessageType.Info);
                using (new EditorGUI.DisabledScope(!IsIdle || !available))
                    if (GUILayout.Button("应用资源加载设置")) QueueAction(PMR_SlotLoadingPolicy.ApplySelected);
                if (available && !PMR_SlotLoadingPolicy.IsApplied(id, target))
                    EditorGUILayout.HelpBox("当前目标尚未应用所选资源加载器。", MessageType.Warning);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                EditorGUILayout.HelpBox(exception.Message, MessageType.Error);
                // Applying rebuilds all owned switches and can repair conflicting legacy defines.
                using (new EditorGUI.DisabledScope(!IsIdle))
                    if (GUILayout.Button("重新应用资源加载设置")) QueueAction(PMR_SlotLoadingPolicy.ApplySelected);
            }
        }

        private void DrawPlatforms()
        {
            EditorGUILayout.LabelField("发布平台", EditorStyles.boldLabel);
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

            SaveChanges();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Unity 当前目标", EditorUserBuildSettings.activeBuildTarget.ToString());
            bool available = PMR_BuildPolicy.IsAvailable(platform);
            if (!available) EditorGUILayout.HelpBox("当前 Unity 尚未提供该平台构建支持，请安装对应平台模块。", MessageType.Warning);

            using (new EditorGUI.DisabledScope(!IsIdle || !available))
            {
                bool isCurrentTarget = EditorUserBuildSettings.activeBuildTarget == processor.Target;
                using (new EditorGUI.DisabledScope(isCurrentTarget))
                    if (GUILayout.Button(isCurrentTarget ? "已是当前平台：" + platformLabels[selected] : "切换 Unity 到所选平台"))
                        QueueAction(PMR_BuildPolicy.SwitchSelectedTarget);
                using (new EditorGUI.DisabledScope(!isCurrentTarget))
                    if (GUILayout.Button("应用到 Unity Project Settings")) QueueAction(PMR_BuildPolicy.ApplySelected);
            }

            DrawStatus(processor);
        }

        private static bool IsIdle => !EditorApplication.isCompiling && !EditorApplication.isUpdating &&
            !EditorApplication.isPlayingOrWillChangePlaymode && !BuildPipeline.isBuildingPlayer;

        private void SaveChanges()
        {
            if (!serializedSettings.ApplyModifiedProperties()) return;
            PMR_Setting.instance.SaveSettings();
            actionError = null;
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
