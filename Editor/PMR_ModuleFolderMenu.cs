using System;
using System.IO;
using PMR.Editor;
using UnityEditor;
using UnityEngine;

/// <summary>Project-window commands for creating and editing PMR module workspaces under Modules.</summary>
public static class PMR_ModuleFolderMenu
{
    [MenuItem(PMR_Text.ModuleConfigModifierAssetMenu, false, 998)]
    private static void EditSelectedModuleConfig()
    {
        string workspacePath;
        string configPath;
        if (!TryGetSelectedModuleLocation(out workspacePath, out configPath))
            return;

        PMR_ModuleEditorWindow.OpenWorkspace(workspacePath, configPath);
    }

    [MenuItem(PMR_Text.ModuleConfigModifierAssetMenu, true)]
    private static bool ValidateEditSelectedModuleConfig()
    {
        string workspacePath;
        string configPath;
        return TryGetSelectedModuleLocation(out workspacePath, out configPath);
    }

    [MenuItem(PMR_Text.ModuleCreateAssetMenu, false, 999)]
    private static void CreateSelectedModule()
    {
        string folderPath = GetSelectedFolderPath();
        if (PMR_ModulePath.IsModulesRootFolder(folderPath))
        {
            PMR_ModuleCreatorWindow.OpenWindow();
            return;
        }

        if (!PMR_ModulePath.IsDirectModulesWorkspace(folderPath))
        {
            EditorUtility.DisplayDialog(
                PMR_Text.ModuleCreateConvertTitle,
                PMR_Text.ModuleCreateMustBeDirectChild,
                "确定");
            return;
        }

        string stem = PMR_ModuleJsonGenerator.NormalizeModuleName(
            Path.GetFileName(folderPath.TrimEnd('/')));
        bool overwrite = PMR_ModuleJsonGenerator.AnyPlannedFileExists(folderPath, stem);
        if (overwrite && !EditorUtility.DisplayDialog(
                PMR_Text.ModuleCreateConvertTitle,
                PMR_Text.ModuleCreateConvertOverwrite,
                "覆盖",
                "取消"))
            return;

        PMR_ModuleJsonGenerator.GenerationResult result =
            PMR_ModuleJsonGenerator.ConvertFolderToModule(folderPath, overwrite);
        if (!result.Succeeded)
        {
            EditorUtility.DisplayDialog(
                PMR_Text.ModuleCreateConvertFailed,
                result.Error ?? string.Empty,
                "确定");
            return;
        }

        AssetDatabase.Refresh();
        PMR_ModuleEditorWindow.OpenWorkspace(folderPath);
        Debug.Log("[PMR] 已创建模块：" + folderPath);
    }

    [MenuItem(PMR_Text.ModuleCreateAssetMenu, true)]
    private static bool ValidateCreateSelectedModule()
    {
        string folderPath = GetSelectedFolderPath();
        return PMR_ModulePath.IsModulesRootFolder(folderPath) ||
               PMR_ModulePath.IsDirectModulesWorkspace(folderPath);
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
            if (PMR_ModulePath.IsDirectModulesWorkspace(path))
            {
                workspacePath = path;
                return true;
            }

            return PMR_ModulePath.TryGetDirectModulesWorkspace(path, out workspacePath);
        }

        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
            !PMR_ModuleJsonGenerator.TryLoadModuleJson(path, out _))
            return false;

        if (!PMR_ModulePath.TryGetDirectModulesWorkspace(path, out workspacePath))
            return false;

        configPath = path;
        return true;
    }
}
