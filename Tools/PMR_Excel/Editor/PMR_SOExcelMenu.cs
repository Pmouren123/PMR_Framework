using System.IO;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    internal static class PMR_SOExcelMenu
    {
        [MenuItem("Assets/PMR Excel/Export ScriptableObject", false, 2000)]
        private static void ExportSelected()
        {
            var asset = Selection.activeObject as ScriptableObject;
            string assetPath = AssetDatabase.GetAssetPath(asset);
            string initialDirectory = string.IsNullOrEmpty(assetPath) ? Application.dataPath : Path.GetDirectoryName(Path.GetFullPath(assetPath));
            string filePath = EditorUtility.SaveFilePanel("Export ScriptableObject to Excel", initialDirectory, asset.name, "xlsx");
            if (string.IsNullOrEmpty(filePath)) return;

            PMR_SOExcelReflection.Export(asset, filePath);
            AssetDatabase.Refresh();
            Debug.Log($"[PMR Excel] Exported '{asset.name}' to '{filePath}'.", asset);
        }

        [MenuItem("Assets/PMR Excel/Export ScriptableObject", true)]
        private static bool CanExportSelected()
        {
            return Selection.activeObject is ScriptableObject && !(Selection.activeObject is MonoScript);
        }

        [MenuItem("Assets/PMR Excel/Import Excel into ScriptableObject", false, 2001)]
        private static void ImportSelected()
        {
            var asset = Selection.activeObject as ScriptableObject;
            string filePath = EditorUtility.OpenFilePanel("Import Excel into ScriptableObject", Application.dataPath, "xlsx");
            if (string.IsNullOrEmpty(filePath)) return;

            var result = PMR_SOExcelReflection.Import(asset, filePath);
            if (result.Warnings.Count == 0)
                Debug.Log($"[PMR Excel] Imported {result.AssignedCells} cells into '{asset.name}'.", asset);
            else
                Debug.LogWarning($"[PMR Excel] Imported {result.AssignedCells} cells into '{asset.name}' with {result.Warnings.Count} warning(s):\n" + string.Join("\n", result.Warnings), asset);
        }

        [MenuItem("Assets/PMR Excel/Import Excel into ScriptableObject", true)]
        private static bool CanImportSelected()
        {
            return CanExportSelected();
        }
    }
}
