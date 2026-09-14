using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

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
