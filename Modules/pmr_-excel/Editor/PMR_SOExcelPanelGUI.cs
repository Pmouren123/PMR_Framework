using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    internal static class PMR_SOExcelPanelGUI
    {
        private static readonly Color HeaderColor = new Color(0.18f, 0.42f, 0.62f);

        public static void DrawHeader(string title, string subtitle)
        {
            var rect = EditorGUILayout.GetControlRect(false, 54f);
            EditorGUI.DrawRect(rect, HeaderColor);

            var titleStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 15,
                normal = { textColor = Color.white }
            };
            var subtitleStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                normal = { textColor = new Color(0.82f, 0.9f, 0.96f) }
            };

            EditorGUI.LabelField(new Rect(rect.x + 12f, rect.y + 7f, rect.width - 24f, 22f), title, titleStyle);
            EditorGUI.LabelField(new Rect(rect.x + 12f, rect.y + 29f, rect.width - 24f, 18f), subtitle, subtitleStyle);
            EditorGUILayout.Space(6f);
        }

        public static ScriptableObject DrawAssetField(string label, ScriptableObject value)
        {
            return (ScriptableObject)EditorGUILayout.ObjectField(label, value, typeof(ScriptableObject), false);
        }

        public static string DrawExcelPath(string label, string path, bool saveMode, string defaultName = "Data")
        {
            EditorGUILayout.BeginHorizontal();
            path = EditorGUILayout.TextField(label, path);
            if (GUILayout.Button(EditorGUIUtility.IconContent("FolderOpened Icon"), GUILayout.Width(30f)))
            {
                string selected = saveMode
                    ? EditorUtility.SaveFilePanel("选择 Excel 文件", InitialDirectory(path), defaultName, "xlsx")
                    : EditorUtility.OpenFilePanel("选择 Excel 文件", InitialDirectory(path), "xlsx");
                if (!string.IsNullOrEmpty(selected)) path = selected;
            }
            EditorGUILayout.EndHorizontal();
            return path;
        }

        public static bool IsExcelPath(string path)
        {
            return !string.IsNullOrWhiteSpace(path) &&
                   string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase);
        }

        public static string InitialDirectory(string path)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                string directory = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory)) return directory;
            }
            return Application.dataPath;
        }

        public static string DefaultExportPath(ScriptableObject asset)
        {
            if (asset == null) return string.Empty;
            string assetPath = AssetDatabase.GetAssetPath(asset);
            string directory = string.IsNullOrEmpty(assetPath)
                ? Application.dataPath
                : Path.GetDirectoryName(Path.GetFullPath(assetPath));
            return Path.Combine(directory ?? Application.dataPath, asset.name + ".xlsx");
        }

        public static void DrawWorkbookSummary(PMR_ExcelWorkbook workbook)
        {
            if (workbook == null) return;

            EditorGUILayout.LabelField("工作簿预览", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                foreach (var sheet in workbook.Sheets)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(sheet.Name, GUILayout.MinWidth(120f));
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.LabelField(FindAssetPath(sheet), EditorStyles.miniLabel, GUILayout.MinWidth(180f));
                    EditorGUILayout.LabelField($"{sheet.RowCount} 行 x {sheet.ColumnCount} 列", EditorStyles.miniLabel,
                        GUILayout.Width(110f));
                    EditorGUILayout.EndHorizontal();
                }
            }
        }

        private static string FindAssetPath(PMR_ExcelSheet sheet)
        {
            for (int row = 0; row < sheet.RowCount; row++)
                if (sheet.GetCell(row, 0).TrimStart() == "$SO") return sheet.GetCell(row, 1);
            return "未找到 $SO";
        }
    }
}
