using System;
using System.IO;
using PMR.Editor;
using UnityEditor;
using UnityEngine;

/// <summary>Project-window commands for turning an existing folder into a PMR module.</summary>
public static class PMR_ModuleFolderMenu
{
    private const string MenuPath = "Assets/PMR/\u5C06\u6587\u4EF6\u5939\u53D8\u4E3APMR\u6A21\u5757";

    [MenuItem(PMR_Text.ModuleConfigModifierAssetMenu, false, 998)]
    private static void EditSelectedModuleConfig()
    {
        string workspacePath;
        string configPath;
        if (!TryGetSelectedModuleLocation(out workspacePath, out configPath))
            return;

        PMR_ModuleConfigModifierWindow.OpenWorkspace(workspacePath, configPath);
    }

    [MenuItem(PMR_Text.ModuleConfigModifierAssetMenu, true)]
    private static bool ValidateEditSelectedModuleConfig()
    {
        string workspacePath;
        string configPath;
        return TryGetSelectedModuleLocation(out workspacePath, out configPath);
    }

    [MenuItem(MenuPath, false, 999)]
    private static void ConvertSelectedFolder()
    {
        string folderPath = GetSelectedFolderPath();
        if (string.IsNullOrWhiteSpace(folderPath))
            return;

        string stem = PMR_ModuleJsonGenerator.NormalizeModuleName(
            Path.GetFileName(folderPath.TrimEnd('/')));
        string configPath = folderPath.TrimEnd('/') + "/PMR." + stem + "Module.json";
        bool overwrite = PMR_ModuleJsonGenerator.AnyPlannedFileExists(folderPath, stem);
        if (overwrite && !EditorUtility.DisplayDialog(
                "\u8F6C\u6362 PMR \u6A21\u5757",
                "\u6A21\u5757\u9AA8\u67B6\u6587\u4EF6\u5DF2\u5B58\u5728\uFF0C\u662F\u5426\u8986\u76D6\uFF1F\u6587\u4EF6\u5939\u4E2D\u7684\u5176\u4ED6\u5185\u5BB9\u4E0D\u4F1A\u88AB\u4FEE\u6539\u3002",
                "\u8986\u76D6",
                "\u53D6\u6D88"))
            return;

        PMR_ModuleJsonGenerator.GenerationResult result =
            PMR_ModuleJsonGenerator.ConvertFolderToModule(folderPath, overwrite);
        if (!result.Succeeded)
        {
            EditorUtility.DisplayDialog("\u8F6C\u6362 PMR \u6A21\u5757\u5931\u8D25", result.Error ?? string.Empty, "\u786E\u5B9A");
            return;
        }

        AssetDatabase.Refresh();
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(configPath);
        Debug.Log("[PMR] \u5DF2\u5C06\u6587\u4EF6\u5939\u8F6C\u6362\u4E3A\u6A21\u5757\uFF1A" + folderPath);
    }

    [MenuItem(MenuPath, true)]
    private static bool ValidateConvertSelectedFolder()
    {
        return !string.IsNullOrWhiteSpace(GetSelectedFolderPath());
    }

    private static string GetSelectedFolderPath()
    {
        UnityEngine.Object selected = Selection.activeObject;
        if (selected == null)
            return string.Empty;

        string path = AssetDatabase.GetAssetPath(selected);
        return !string.IsNullOrWhiteSpace(path) && AssetDatabase.IsValidFolder(path)
            ? path.Replace('\\', '/')
            : string.Empty;
    }

    private static bool TryGetSelectedModuleLocation(out string workspacePath, out string configPath)
    {
        workspacePath = string.Empty;
        configPath = string.Empty;

        UnityEngine.Object selected = Selection.activeObject;
        if (selected == null)
            return false;

        string path = AssetDatabase.GetAssetPath(selected);
        if (string.IsNullOrWhiteSpace(path))
            return false;

        path = path.Replace('\\', '/');
        if (AssetDatabase.IsValidFolder(path))
        {
            workspacePath = path;
            return true;
        }

        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
            !PMR_ModuleJsonGenerator.TryLoadModuleJson(path, out _))
            return false;

        configPath = path;
        workspacePath = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(workspacePath))
            workspacePath = workspacePath.Replace('\\', '/');
        return !string.IsNullOrWhiteSpace(workspacePath);
    }
}
