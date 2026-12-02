using System;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    internal sealed class CliCommandFolderWindow : EditorWindow
    {
        private string folderName = "新建文件夹", error;
        private Action<string> create;
        private bool focusName = true;

        internal static void Open(Action<string> create)
        {
            var window = CreateInstance<CliCommandFolderWindow>();
            window.titleContent = new GUIContent("新建命令文件夹");
            window.create = create;
            window.minSize = new Vector2(350, 140);
            window.maxSize = new Vector2(550, 140);
            window.ShowUtility();
        }

        private void OnGUI()
        {
            if (create == null) { Close(); return; }
            EditorGUILayout.Space(10);
            GUI.SetNextControlName("FolderName");
            folderName = EditorGUILayout.TextField("文件夹名称", folderName);
            if (focusName) { EditorGUI.FocusTextInControl("FolderName"); focusName = false; }
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Warning);
            GUILayout.FlexibleSpace();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("取消", GUILayout.Width(75))) Close();
                if (GUILayout.Button("创建", GUILayout.Width(75))) CreateFolder();
            }
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return)
            { Event.current.Use(); CreateFolder(); }
            else if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) Close();
            EditorGUILayout.Space(8);
        }

        private void CreateFolder()
        {
            try { create(folderName); Close(); }
            catch (ArgumentException exception) { error = exception.Message; }
        }
    }
}
