using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

internal struct PMR_UIRegisterDialogResult
{
    public string EditorGroup;
    public bool GenerateScript;
    public string ScriptAssetPath;
}

internal static class PMR_UIEditorDialog
{
    public const string UngroupedLabel = "未分组";

    public static bool TryAskGroupName(IReadOnlyList<string> existingGroups, out string groupName)
    {
        return PMR_UITextPromptWindow.Show(
            "新建分组",
            "请输入分组名称：",
            string.Empty,
            existingGroups,
            out groupName);
    }

    public static bool TryAskPanelGroup(IReadOnlyList<string> existingGroups, out string groupName)
    {
        return PMR_UIGroupPickWindow.Show(existingGroups, out groupName);
    }

    public static bool TryAskRegisterPanel(
        GameObject target,
        IReadOnlyList<string> existingGroups,
        out PMR_UIRegisterDialogResult result)
    {
        return PMR_UIRegisterWindow.Show(target, existingGroups, out result);
    }

    private static Rect CenteredRect(float width, float height)
    {
        Rect main = EditorGUIUtility.GetMainWindowPosition();
        return new Rect(
            main.x + (main.width - width) * 0.5f,
            main.y + (main.height - height) * 0.5f,
            width,
            height);
    }

    private static void DrawButtons(Rect window, bool canConfirm, out bool cancel, out bool confirm)
    {
        const float buttonWidth = 72f;
        const float buttonHeight = 22f;
        const float padding = 12f;
        float y = window.height - buttonHeight - padding;
        var cancelRect = new Rect(window.width - padding - buttonWidth * 2f - 8f, y, buttonWidth, buttonHeight);
        var confirmRect = new Rect(window.width - padding - buttonWidth, y, buttonWidth, buttonHeight);
        cancel = GUI.Button(cancelRect, "取消");
        EditorGUI.BeginDisabledGroup(!canConfirm);
        confirm = GUI.Button(confirmRect, "确定");
        EditorGUI.EndDisabledGroup();
    }

    private sealed class PMR_UITextPromptWindow : EditorWindow
    {
        private string message;
        private string value;
        private IReadOnlyList<string> existingGroups;
        private string error;
        private bool confirmed;
        private bool closeRequested;
        private bool focusField = true;

        public static bool Show(
            string title,
            string message,
            string defaultValue,
            IReadOnlyList<string> existingGroups,
            out string groupName)
        {
            var window = CreateInstance<PMR_UITextPromptWindow>();
            window.titleContent = new GUIContent(title);
            window.message = message;
            window.value = defaultValue ?? string.Empty;
            window.existingGroups = existingGroups;
            window.minSize = new Vector2(380f, 140f);
            window.maxSize = new Vector2(480f, 160f);
            window.position = CenteredRect(380f, 140f);
            window.ShowModalUtility();
            groupName = window.confirmed ? window.value.Trim() : string.Empty;
            return window.confirmed;
        }

        private void OnGUI()
        {
            const float padding = 12f;
            GUI.Label(new Rect(padding, 12f, position.width - padding * 2f, 18f), message);
            var fieldRect = new Rect(padding, 36f, position.width - padding * 2f, 18f);
            GUI.SetNextControlName("GroupNameField");
            value = EditorGUI.TextField(fieldRect, value);
            if (focusField)
            {
                EditorGUI.FocusTextInControl("GroupNameField");
                focusField = false;
            }

            if (!string.IsNullOrEmpty(error))
                EditorGUI.HelpBox(new Rect(padding, 60f, position.width - padding * 2f, 36f), error, MessageType.Warning);

            bool canConfirm = !string.IsNullOrWhiteSpace(value);
            DrawButtons(position, canConfirm, out bool cancel, out bool confirm);
            if (cancel)
            {
                Finish(false);
                return;
            }

            if (confirm)
            {
                TryConfirm();
                return;
            }

            Event current = Event.current;
            if (current.type != EventType.KeyDown)
                return;

            if ((current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter) && canConfirm)
            {
                current.Use();
                TryConfirm();
            }
            else if (current.keyCode == KeyCode.Escape)
            {
                current.Use();
                Finish(false);
            }
        }

        private void TryConfirm()
        {
            string trimmed = value != null ? value.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                error = "分组名称不能为空。";
                return;
            }

            if (ContainsGroup(existingGroups, trimmed))
            {
                error = $"分组 '{trimmed}' 已经存在。";
                return;
            }

            value = trimmed;
            Finish(true);
        }

        private void Finish(bool confirm)
        {
            if (closeRequested)
                return;

            confirmed = confirm;
            closeRequested = true;
            Close();
            GUIUtility.ExitGUI();
        }
    }

    private sealed class PMR_UIGroupPickWindow : EditorWindow
    {
        private string[] options;
        private int selected;
        private bool confirmed;
        private bool closeRequested;

        public static bool Show(IReadOnlyList<string> existingGroups, out string groupName)
        {
            var options = new List<string> { UngroupedLabel };
            if (existingGroups != null)
            {
                for (int i = 0; i < existingGroups.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(existingGroups[i]))
                        options.Add(existingGroups[i]);
                }
            }

            var window = CreateInstance<PMR_UIGroupPickWindow>();
            window.titleContent = new GUIContent("选择分组");
            window.options = options.ToArray();
            window.selected = 0;
            window.minSize = new Vector2(380f, 130f);
            window.maxSize = new Vector2(480f, 150f);
            window.position = CenteredRect(380f, 130f);
            window.ShowModalUtility();

            if (!window.confirmed)
            {
                groupName = string.Empty;
                return false;
            }

            groupName = window.selected <= 0 ? string.Empty : window.options[window.selected];
            return true;
        }

        private void OnGUI()
        {
            const float padding = 12f;
            GUI.Label(new Rect(padding, 12f, position.width - padding * 2f, 18f), "请选择要加入的分组：");
            selected = EditorGUI.Popup(new Rect(padding, 36f, position.width - padding * 2f, 18f), selected, options);

            DrawButtons(position, true, out bool cancel, out bool confirm);
            if (cancel)
            {
                Finish(false);
                return;
            }

            if (confirm)
            {
                Finish(true);
                return;
            }

            Event current = Event.current;
            if (current.type != EventType.KeyDown)
                return;

            if (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter)
            {
                current.Use();
                Finish(true);
            }
            else if (current.keyCode == KeyCode.Escape)
            {
                current.Use();
                Finish(false);
            }
        }

        private void Finish(bool confirm)
        {
            if (closeRequested)
                return;

            confirmed = confirm;
            closeRequested = true;
            Close();
            GUIUtility.ExitGUI();
        }
    }

    private sealed class PMR_UIRegisterWindow : EditorWindow
    {
        private GameObject target;
        private bool hasExistingPanel;
        private string existingPanelType;
        private string[] options;
        private int selected;
        private bool generateScript;
        private string className;
        private string namespaceName = "";
        private string scriptOutputPath = "Assets/Scripts/UI";
        private List<PMR_UIKitGenerator.ComponentInfo> foundComponents = new List<PMR_UIKitGenerator.ComponentInfo>();
        private Vector2 contentScroll;
        private Vector2 previewScroll;
        private string error;
        private bool confirmed;
        private bool closeRequested;
        private PMR_UIRegisterDialogResult result;

        public static bool Show(GameObject target, IReadOnlyList<string> existingGroups, out PMR_UIRegisterDialogResult result)
        {
            result = default;
            if (target == null)
                return false;

            var options = new List<string> { UngroupedLabel };
            if (existingGroups != null)
            {
                for (int i = 0; i < existingGroups.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(existingGroups[i]))
                        options.Add(existingGroups[i]);
                }
            }

            bool hasExistingPanel = target.GetComponent<PMR.PMR_BasePanel>() != null;
            var window = CreateInstance<PMR_UIRegisterWindow>();
            window.titleContent = new GUIContent("注册面板");
            window.target = target;
            window.hasExistingPanel = hasExistingPanel;
            window.existingPanelType = hasExistingPanel ? target.GetComponent<PMR.PMR_BasePanel>().GetType().Name : string.Empty;
            window.options = options.ToArray();
            window.selected = 0;
            window.generateScript = !hasExistingPanel;
            window.className = PMR_UIKitGenerator.ToValidClassName(target.name);
            window.foundComponents = PMR_UIKitGenerator.Scan(target);
            window.minSize = new Vector2(460f, 560f);
            window.maxSize = new Vector2(720f, 920f);
            window.position = CenteredRect(480f, 640f);
            window.ShowModalUtility();

            if (!window.confirmed)
                return false;

            result = window.result;
            return true;
        }

        private void OnGUI()
        {
            contentScroll = EditorGUILayout.BeginScrollView(contentScroll);
            DrawGroupSection();
            EditorGUILayout.Space(10f);
            DrawUIKitSection();
            EditorGUILayout.EndScrollView();

            if (!string.IsNullOrEmpty(error))
                EditorGUILayout.HelpBox(error, MessageType.Warning);

            bool canConfirm = CanConfirm();
            EditorGUILayout.Space(4f);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("取消", GUILayout.Width(72f), GUILayout.Height(22f)))
            {
                Finish(false);
                return;
            }

            EditorGUI.BeginDisabledGroup(!canConfirm);
            if (GUILayout.Button("确定", GUILayout.Width(72f), GUILayout.Height(22f)))
            {
                TryConfirm();
                return;
            }
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(8f);

            Event current = Event.current;
            if (current.type != EventType.KeyDown)
                return;

            if ((current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter) && canConfirm)
            {
                current.Use();
                TryConfirm();
            }
            else if (current.keyCode == KeyCode.Escape)
            {
                current.Use();
                Finish(false);
            }
        }

        private void DrawGroupSection()
        {
            EditorGUILayout.LabelField("请选择要加入的分组：", EditorStyles.boldLabel);
            selected = EditorGUILayout.Popup(selected, options);
        }

        private void DrawUIKitSection()
        {
            EditorGUILayout.LabelField("UIKit", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("生成继承 PMR_BasePanel 的面板脚本。父类已处理的生命周期无需在子类中重写。", MessageType.Info);

            if (hasExistingPanel)
            {
                EditorGUILayout.HelpBox(
                    "已检测到面板脚本 " + existingPanelType + "。取消勾选「生成面板脚本」可跳过生成，直接注册。",
                    MessageType.None);
            }

            generateScript = EditorGUILayout.ToggleLeft("生成面板脚本", generateScript);
            if (!generateScript && !hasExistingPanel)
                EditorGUILayout.HelpBox("没有面板脚本，请勾选生成继承 PMR_BasePanel 的脚本。", MessageType.Warning);

            EditorGUI.BeginDisabledGroup(!generateScript);
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("目标", GUILayout.Width(80f));
            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.ObjectField(target, typeof(GameObject), true);
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("类名", GUILayout.Width(80f));
            className = EditorGUILayout.TextField(className);

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("命名空间(可选)", GUILayout.Width(80f));
            namespaceName = EditorGUILayout.TextField(namespaceName);

            EditorGUILayout.Space(4f);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("输出路径", GUILayout.Width(80f));
            scriptOutputPath = EditorGUILayout.TextField(scriptOutputPath);
            if (GUILayout.Button("...", GUILayout.Width(30f)))
            {
                if (PMR_UIKitGenerator.TryPickOutputFolder(scriptOutputPath, out string picked))
                    scriptOutputPath = picked;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6f);
            if (GUILayout.Button("扫描组件", GUILayout.Height(26f)))
                foundComponents = PMR_UIKitGenerator.Scan(target);

            if (foundComponents != null && foundComponents.Count > 0)
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.HelpBox("勾选要生成的 UI 字段，可直接修改字段名。", MessageType.None);
                previewScroll = EditorGUILayout.BeginScrollView(previewScroll, GUILayout.Height(180f));
                PMR_UIKitGenerator.DrawComponentRows(foundComponents);
                EditorGUILayout.EndScrollView();
            }

            EditorGUI.EndDisabledGroup();
        }

        private bool CanConfirm()
        {
            if (generateScript)
                return PMR_UIKitGenerator.IsValidClassName(className);
            return hasExistingPanel;
        }

        private void TryConfirm()
        {
            if (!CanConfirm())
            {
                error = generateScript
                    ? "请填写合法的类名。"
                    : "没有面板脚本，请勾选生成继承 PMR_BasePanel 的脚本。";
                return;
            }

            string scriptAssetPath = null;
            if (generateScript)
            {
                if (!PMR_UIKitGenerator.TryWriteScript(
                    className.Trim(),
                    namespaceName,
                    scriptOutputPath,
                    foundComponents,
                    true,
                    false,
                    out scriptAssetPath,
                    out string writeError))
                {
                    if (!string.IsNullOrEmpty(writeError))
                        error = writeError;
                    return;
                }
            }

            result = new PMR_UIRegisterDialogResult
            {
                EditorGroup = selected <= 0 ? string.Empty : options[selected],
                GenerateScript = generateScript,
                ScriptAssetPath = scriptAssetPath ?? string.Empty,
            };
            Finish(true);
        }

        private void Finish(bool confirm)
        {
            if (closeRequested)
                return;

            confirmed = confirm;
            closeRequested = true;
            Close();
            GUIUtility.ExitGUI();
        }
    }

    private static bool ContainsGroup(IReadOnlyList<string> groups, string groupName)
    {
        if (groups == null || string.IsNullOrWhiteSpace(groupName))
            return false;

        for (int i = 0; i < groups.Count; i++)
        {
            if (string.Equals(groups[i], groupName, System.StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
