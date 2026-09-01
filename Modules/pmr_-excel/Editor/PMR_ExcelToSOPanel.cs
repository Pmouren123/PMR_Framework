using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public sealed class PMR_ExcelToSOPanel : EditorWindow
    {
        private const string InputPathPref = "PMR_ExcelToSO_InputPath";

        private ScriptableObject targetAsset;
        private string inputPath;
        private PMR_ExcelWorkbook preview;
        private string statusMessage;
        private MessageType statusType;

        [MenuItem("PMR_Framework/Tools/Excel/Excel 转 SO")]
        public static void Open()
        {
            var window = GetWindow<PMR_ExcelToSOPanel>("Excel 转 SO");
            window.minSize = new Vector2(460f, 340f);
            window.Show();
        }

        private void OnEnable()
        {
            inputPath = EditorPrefs.GetString(InputPathPref, string.Empty);
            if (Selection.activeObject is ScriptableObject selected)
                targetAsset = selected;
            RefreshPreview();
        }

        private void OnDisable()
        {
            EditorPrefs.SetString(InputPathPref, inputPath ?? string.Empty);
        }

        private void OnGUI()
        {
            PMR_SOExcelPanelGUI.DrawHeader("Excel 转 SO", "将 PMR 导出的 .xlsx 数据写入现有 ScriptableObject 资产");

            targetAsset = PMR_SOExcelPanelGUI.DrawAssetField("目标 SO", targetAsset);

            EditorGUI.BeginChangeCheck();
            inputPath = PMR_SOExcelPanelGUI.DrawExcelPath("Excel 文件", inputPath, false);
            if (EditorGUI.EndChangeCheck()) RefreshPreview();

            EditorGUILayout.Space(8f);
            PMR_SOExcelPanelGUI.DrawWorkbookSummary(preview);
            DrawStatus();

            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(targetAsset == null || preview == null))
            {
                if (GUILayout.Button("导入并覆盖目标 SO", GUILayout.Height(32f))) Import();
            }
        }

        private void RefreshPreview()
        {
            preview = null;
            statusMessage = null;
            if (string.IsNullOrWhiteSpace(inputPath)) return;
            if (!PMR_SOExcelPanelGUI.IsExcelPath(inputPath) || !File.Exists(inputPath))
            {
                SetStatus("请选择存在的 .xlsx 文件。", MessageType.Warning);
                return;
            }

            try
            {
                preview = PMR_ExcelFile.Read(inputPath);
                EditorPrefs.SetString(InputPathPref, inputPath);
            }
            catch (Exception exception)
            {
                SetStatus(exception.Message, MessageType.Error);
            }
        }

        private void Import()
        {
            if (!EditorUtility.DisplayDialog(
                    "Excel 转 SO",
                    $"Excel 数据将写入 '{targetAsset.name}'。该操作支持 Undo，是否继续？",
                    "导入",
                    "取消")) return;

            try
            {
                var result = PMR_SOExcelReflection.Import(targetAsset, preview);
                string message = result.Warnings.Count == 0
                    ? $"导入完成，共写入 {result.AssignedCells} 个单元格。"
                    : $"写入 {result.AssignedCells} 个单元格，产生 {result.Warnings.Count} 条警告：\n" +
                      string.Join("\n", result.Warnings);
                SetStatus(message, result.Warnings.Count == 0 ? MessageType.Info : MessageType.Warning);

                if (result.Warnings.Count == 0) Debug.Log($"[PMR Excel] {message}", targetAsset);
                else Debug.LogWarning($"[PMR Excel] {message}", targetAsset);
            }
            catch (Exception exception)
            {
                SetStatus(exception.Message, MessageType.Error);
                Debug.LogException(exception);
            }
        }

        private void SetStatus(string message, MessageType type)
        {
            statusMessage = message;
            statusType = type;
        }

        private void DrawStatus()
        {
            if (!string.IsNullOrEmpty(statusMessage)) EditorGUILayout.HelpBox(statusMessage, statusType);
            else if (targetAsset == null) EditorGUILayout.HelpBox("请选择要写入的 ScriptableObject 资产。", MessageType.Info);
            else if (preview == null) EditorGUILayout.HelpBox("请选择由 PMR SO 导出的 Excel 文件。", MessageType.Info);
            else EditorGUILayout.HelpBox("导入会修改目标资产的序列化字段和集合，可通过 Undo 撤销。", MessageType.Warning);
        }
    }
}
