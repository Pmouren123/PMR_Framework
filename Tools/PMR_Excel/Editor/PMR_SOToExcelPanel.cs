using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public sealed class PMR_SOToExcelPanel : EditorWindow
    {
        private const string OutputPathPref = "PMR_SOToExcel_OutputPath";

        private readonly List<ScriptableObject> sourceAssets = new List<ScriptableObject>();
        private string outputPath;
        private bool includeHiddenFields;
        private bool includeScriptReference;
        private bool useDisplayNames;
        private PMR_ExcelWorkbook preview;
        private string statusMessage;
        private MessageType statusType;

        [MenuItem("PMR_Framework/Tools/Excel/SO 转 Excel")]
        public static void Open()
        {
            var window = GetWindow<PMR_SOToExcelPanel>("SO 转 Excel");
            window.minSize = new Vector2(460f, 360f);
            window.Show();
        }

        private void OnEnable()
        {
            outputPath = EditorPrefs.GetString(OutputPathPref, string.Empty);
            AddSelection();
        }

        private void OnDisable()
        {
            EditorPrefs.SetString(OutputPathPref, outputPath ?? string.Empty);
        }

        private void OnGUI()
        {
            PMR_SOExcelPanelGUI.DrawHeader("SO 转 Excel", "将 ScriptableObject 的序列化数据导出为 .xlsx 工作簿");

            DrawSourceAssets();

            outputPath = PMR_SOExcelPanelGUI.DrawExcelPath(
                "输出文件", outputPath, true, sourceAssets.Count == 1 ? sourceAssets[0].name : "SOData");

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("导出选项", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            includeHiddenFields = EditorGUILayout.Toggle("包含隐藏字段", includeHiddenFields);
            includeScriptReference = EditorGUILayout.Toggle("包含脚本引用", includeScriptReference);
            useDisplayNames = EditorGUILayout.Toggle("使用显示名称", useDisplayNames);
            if (EditorGUI.EndChangeCheck()) RefreshPreview();

            EditorGUILayout.Space(8f);
            PMR_SOExcelPanelGUI.DrawWorkbookSummary(preview);
            DrawStatus();

            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(sourceAssets.Count == 0 || !PMR_SOExcelPanelGUI.IsExcelPath(outputPath)))
            {
                if (GUILayout.Button("导出 Excel", GUILayout.Height(32f))) Export();
            }
        }

        private PMR_SOExcelScanOptions BuildOptions()
        {
            return new PMR_SOExcelScanOptions
            {
                IncludeHiddenFields = includeHiddenFields,
                IncludeScriptReference = includeScriptReference,
                UseDisplayNames = useDisplayNames
            };
        }

        private void DrawSourceAssets()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"源 SO（{sourceAssets.Count}）", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("添加当前选择", GUILayout.Width(100f))) AddSelection();
            using (new EditorGUI.DisabledScope(sourceAssets.Count == 0))
                if (GUILayout.Button("清空", GUILayout.Width(48f))) { sourceAssets.Clear(); RefreshPreview(); }
            EditorGUILayout.EndHorizontal();

            // Always expose an empty drag-and-drop slot so the panel is usable without preselecting assets in Project.
            EditorGUI.BeginChangeCheck();
            var droppedAsset = PMR_SOExcelPanelGUI.DrawAssetField("拖入 SO", null);
            if (EditorGUI.EndChangeCheck() && droppedAsset != null)
            {
                AddAsset(droppedAsset);
            }

            bool changed = false;
            for (int index = sourceAssets.Count - 1; index >= 0; index--)
            {
                EditorGUILayout.BeginHorizontal();
                var previous = sourceAssets[index];
                sourceAssets[index] = PMR_SOExcelPanelGUI.DrawAssetField(string.Empty, sourceAssets[index]);
                changed |= sourceAssets[index] != previous;
                if (GUILayout.Button("-", GUILayout.Width(24f))) { sourceAssets.RemoveAt(index); changed = true; }
                EditorGUILayout.EndHorizontal();
            }
            if (changed)
            {
                var unique = sourceAssets.Where(asset => asset != null).Distinct().ToArray();
                sourceAssets.Clear();
                sourceAssets.AddRange(unique);
                RefreshPreview();
            }
        }

        private void AddSelection()
        {
            bool changed = false;
            foreach (var asset in Selection.objects.OfType<ScriptableObject>())
            {
                changed |= AddAsset(asset);
            }
            sourceAssets.RemoveAll(asset => asset == null);
            if (!changed) return;
            statusMessage = null;
            if (sourceAssets.Count == 1 && string.IsNullOrWhiteSpace(outputPath))
                outputPath = PMR_SOExcelPanelGUI.DefaultExportPath(sourceAssets[0]);
            RefreshPreview();
        }

        private bool AddAsset(ScriptableObject asset)
        {
            if (asset == null || sourceAssets.Contains(asset)) return false;
            sourceAssets.Add(asset);
            statusMessage = null;
            if (sourceAssets.Count == 1 && string.IsNullOrWhiteSpace(outputPath))
                outputPath = PMR_SOExcelPanelGUI.DefaultExportPath(asset);
            RefreshPreview();
            return true;
        }

        private void RefreshPreview()
        {
            preview = null;
            sourceAssets.RemoveAll(asset => asset == null);
            if (sourceAssets.Count == 0) return;
            try
            {
                preview = PMR_SOExcelReflection.Scan(sourceAssets, BuildOptions());
            }
            catch (Exception exception)
            {
                SetStatus(exception.Message, MessageType.Error);
            }
        }

        private void Export()
        {
            try
            {
                PMR_SOExcelReflection.Export(sourceAssets, outputPath, BuildOptions());
                EditorPrefs.SetString(OutputPathPref, outputPath);
                AssetDatabase.Refresh();
                SetStatus($"已导出到 {outputPath}", MessageType.Info);
                Debug.Log($"[PMR Excel] Exported {sourceAssets.Count} ScriptableObject asset(s) to '{outputPath}'.");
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
            else if (sourceAssets.Count == 0) EditorGUILayout.HelpBox("在 Project 中选择一个或多个 ScriptableObject，然后添加当前选择。", MessageType.Info);
            else if (!PMR_SOExcelPanelGUI.IsExcelPath(outputPath)) EditorGUILayout.HelpBox("输出路径必须以 .xlsx 结尾。", MessageType.Warning);
        }
    }
}
