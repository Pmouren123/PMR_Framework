using System;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    internal sealed class PMR_ModulePackageGitImportWindow : EditorWindow
    {
        private Action<string> importAction;
        private string gitUrl = string.Empty;

        public static void Open(Action<string> onImport)
        {
            PMR_ModulePackageGitImportWindow window = CreateInstance<PMR_ModulePackageGitImportWindow>();
            window.titleContent = new GUIContent(PMR_Text.PackageManagerImportGitWindowTitle);
            window.importAction = onImport;
            window.minSize = new Vector2(460f, 132f);
            window.maxSize = new Vector2(760f, 180f);
            window.ShowUtility();
            window.Focus();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField(PMR_Text.PackageManagerImportGitHelp, EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space(6f);

            GUI.SetNextControlName("PMR.ModulePackageGitUrl");
            gitUrl = EditorGUILayout.TextField(PMR_Text.PackageManagerImportGitUrl, gitUrl);

            EditorGUILayout.Space(10f);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(PMR_Text.PackageManagerCancel, GUILayout.Width(72f)))
                Close();

            EditorGUI.BeginDisabledGroup(string.IsNullOrWhiteSpace(gitUrl));
            if (GUILayout.Button(PMR_Text.PackageManagerImport, GUILayout.Width(88f)))
                Submit();
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();

            if (Event.current.type == EventType.KeyDown &&
                (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter) &&
                !string.IsNullOrWhiteSpace(gitUrl))
            {
                Event.current.Use();
                Submit();
            }
        }

        private void OnEnable()
        {
            EditorApplication.delayCall += FocusUrlField;
        }

        private void OnDisable()
        {
            EditorApplication.delayCall -= FocusUrlField;
        }

        private void FocusUrlField()
        {
            if (this != null)
                EditorGUI.FocusTextInControl("PMR.ModulePackageGitUrl");
        }

        private void Submit()
        {
            string value = gitUrl.Trim();
            Action<string> action = importAction;
            Close();
            action?.Invoke(value);
        }
    }
}
