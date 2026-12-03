// Copyright (C) PMR. Licensed under MIT.

using PMR.UnityMCP.Editor.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal static class PMRUnityMCPSafetyPanel
    {
        public static void AddTo(VisualElement parent, ISettingsController settings)
        {
            if (parent == null || settings == null)
                return;

            var header = new Label("安全");
            header.style.fontSize = 12;
            header.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.style.color = new Color(0.75f, 0.75f, 0.75f);
            header.style.marginBottom = 4;
            parent.Add(header);

            var safetyToggle = new Toggle("execute_code 默认安全检查");
            safetyToggle.SetValueWithoutNotify(settings.ExecuteCodeSafetyChecksEnabled);
            safetyToggle.RegisterValueChangedCallback(evt =>
            {
                settings.ExecuteCodeSafetyChecksEnabled = evt.newValue;
            });
            safetyToggle.style.marginBottom = 2;
            parent.Add(safetyToggle);
            AddHint(parent,
                "当 execute_code 调用未指定 safety_checks 时使用此默认值。显式设置 safety_checks=false 仍可为受信任的本地调用绕过检查。");

            var strictToggle = new Toggle("严格文件系统防护");
            strictToggle.SetValueWithoutNotify(settings.ExecuteCodeStrictFilesystemSafetyEnabled);
            strictToggle.RegisterValueChangedCallback(evt =>
            {
                settings.ExecuteCodeStrictFilesystemSafetyEnabled = evt.newValue;
            });
            strictToggle.style.marginBottom = 2;
            parent.Add(strictToggle);
            AddHint(parent,
                "增加对广泛的 System.IO 文件写入、原始文件流，以及绝对路径、用户目录、系统目录和路径遍历的检查。这是防御性保护，不是完整沙箱。");

            var projectNamespacesToggle = new Toggle("自动注入项目命名空间");
            projectNamespacesToggle.SetValueWithoutNotify(settings.ExecuteCodeProjectNamespaceInjectionEnabled);
            projectNamespacesToggle.RegisterValueChangedCallback(evt =>
            {
                settings.ExecuteCodeProjectNamespaceInjectionEnabled = evt.newValue;
            });
            projectNamespacesToggle.style.marginBottom = 2;
            parent.Add(projectNamespacesToggle);
            AddHint(parent,
                "默认关闭。启用后，仅注入已加载的 Library/ScriptAssemblies 程序集中的命名空间；显式 using 指令仍是最明确的选择。");
        }

        private static void AddHint(VisualElement parent, string text)
        {
            var hint = new Label(text);
            hint.style.fontSize = 10;
            hint.style.color = new Color(0.65f, 0.65f, 0.65f);
            hint.style.marginLeft = 18;
            hint.style.marginBottom = 8;
            hint.style.whiteSpace = WhiteSpace.Normal;
            parent.Add(hint);
        }
    }
}
