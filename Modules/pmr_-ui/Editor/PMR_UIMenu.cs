using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class PMR_UIMenu
{
    private const string PanelIdPrefix = "";

    [MenuItem(PMR_UIEditorPaths.GameObjectMenuRoot + "/注册面板", false, -100)]
    private static void RegisterPanel(MenuCommand command)
    {
        GameObject target = GetTarget(command);
        if (target == null)
        {
            Debug.LogWarning("[PMR_UI] 请先选择一个面板 GameObject。");
            return;
        }

        if (target.GetComponent<PMR.PMR_BasePanel>() == null)
        {
            Debug.LogWarning("[PMR_UI] Runtime panels must inherit PMR_BasePanel.");
            return;
        }

        PMR_Panel database = EnsureDatabase();
        PMR_UIPanel marker = target.GetComponent<PMR_UIPanel>();
        if (marker == null)
        {
            marker = Undo.AddComponent<PMR_UIPanel>(target);
        }

        string panelId = marker.PanelId;
        marker.SetPanelId(panelId);
        marker.SetPanelName(target.name);
        EditorUtility.SetDirty(marker);

        GameObject prefab = ResolvePrefab(target, out string createdPrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[PMR_UI] 创建或获取 '{target.name}' 的预制体失败。");
            return;
        }

        if (TryGetRegisteredPanelIdByPrefab(database, prefab, out string registeredPanelId) && !string.IsNullOrWhiteSpace(registeredPanelId))
        {
            panelId = registeredPanelId;
        }
        else
        {
            panelId = GenerateNextPanelId(database);
        }

        marker.SetPanelId(panelId);
        marker.SetPanelName(target.name);
        EditorUtility.SetDirty(marker);

        try
        {
            PMR_UIPanel prefabMarker = prefab.GetComponent<PMR_UIPanel>();
            if (prefabMarker != null)
            {
                prefabMarker.SetPanelId(panelId);
                prefabMarker.SetPanelName(target.name);
                EditorUtility.SetDirty(prefabMarker);
            }

            WarnIfPanelNameConflict(database, target.name, prefab);

            Undo.RecordObject(database, "Register Panel");
            if (!database.RegisterOrUpdate(new PMR_PanelEntry(panelId, target.name, prefab)))
            {
                RollbackCreatedPrefab(createdPrefabPath, database, panelId);
                Debug.LogError($"[PMR_UI] Register panel failed: {target.name}");
                return;
            }

            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
        catch (Exception exception)
        {
            RollbackCreatedPrefab(createdPrefabPath, database, panelId);
            Debug.LogException(exception);
            return;
        }

        Selection.activeObject = database;
        Debug.Log($"[PMR_UI] 已注册面板 '{panelId}' -> {AssetDatabase.GetAssetPath(prefab)}");
    }

    [MenuItem(PMR_UIEditorPaths.GameObjectMenuRoot + "/注册面板", true)]
    private static bool ValidateRegisterPanel()
    {
        return Selection.activeGameObject != null;
    }

    private static GameObject GetTarget(MenuCommand command)
    {
        if (command.context is GameObject contextObject)
        {
            return contextObject;
        }

        return Selection.activeGameObject;
    }

    private static bool TryGetRegisteredPanelIdByPrefab(PMR_Panel database, GameObject prefab, out string panelId)
    {
        panelId = null;

        if (database == null || prefab == null)
        {
            return false;
        }

        for (int i = 0; i < database.Panels.Count; i++)
        {
            PMR_PanelEntry panel = database.Panels[i];
            if (panel != null && panel.Prefab == prefab)
            {
                panelId = panel.PanelId;
                return true;
            }
        }

        return false;
    }

    private static void WarnIfPanelNameConflict(PMR_Panel database, string panelName, GameObject currentPrefab)
    {
        if (database == null || string.IsNullOrWhiteSpace(panelName))
        {
            return;
        }

        string conflictPanelIds = string.Empty;

        for (int i = 0; i < database.Panels.Count; i++)
        {
            PMR_PanelEntry panel = database.Panels[i];
            if (panel == null || panel.Prefab == currentPrefab)
            {
                continue;
            }

            if (!string.Equals(panel.PanelName, panelName, StringComparison.Ordinal))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(conflictPanelIds))
            {
                conflictPanelIds += ", ";
            }

            conflictPanelIds += panel.PanelId;
        }

        if (string.IsNullOrWhiteSpace(conflictPanelIds))
        {
            return;
        }

        string message = $"面板名称 '{panelName}' 已经被注册过，冲突面板 ID：{conflictPanelIds}";
        Debug.LogWarning($"[PMR_UI] {message}");
        EditorUtility.DisplayDialog("面板名称冲突", message, "知道了");
    }

    private static string GenerateNextPanelId(PMR_Panel database)
    {
        int index = 1;
        string panelId = $"{PanelIdPrefix}{index}";

        while (database.TryGetPanel(panelId, out _))
        {
            index++;
            panelId = $"{PanelIdPrefix}{index}";
        }

        return panelId;
    }

    private static PMR_Panel EnsureDatabase()
    {
        EnsureFolder(PMR_UIEditorPaths.ProjectDataRoot);

        PMR_Panel database = PMR_UIEditorPaths.FindPanelDatabase();
        if (database != null)
        {
            return database;
        }

        database = ScriptableObject.CreateInstance<PMR_Panel>();
        AssetDatabase.CreateAsset(database, PMR_UIEditorPaths.DatabasePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return database;
    }

    private static GameObject ResolvePrefab(GameObject target, out string createdPrefabPath)
    {
        createdPrefabPath = null;

        if (EditorUtility.IsPersistent(target))
        {
            return target;
        }

        GameObject sourcePrefab = PrefabUtility.GetCorrespondingObjectFromSource(target);
        if (sourcePrefab != null && EditorUtility.IsPersistent(sourcePrefab))
        {
            return sourcePrefab;
        }

        EnsureFolder(PMR_UIEditorPaths.PrefabFolder);
        string path = AssetDatabase.GenerateUniqueAssetPath($"{PMR_UIEditorPaths.PrefabFolder}/{SanitizeFileName(target.name)}.prefab");
        GameObject prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(target, path, InteractionMode.UserAction);
        if (prefab != null)
        {
            createdPrefabPath = path;
        }

        return prefab;
    }

    private static void RollbackCreatedPrefab(string createdPrefabPath, PMR_Panel database, string panelId)
    {
        if (string.IsNullOrWhiteSpace(createdPrefabPath))
        {
            return;
        }

        if (database != null && !string.IsNullOrWhiteSpace(panelId))
        {
            database.Remove(panelId);
            EditorUtility.SetDirty(database);
        }

        AssetDatabase.DeleteAsset(createdPrefabPath);
        AssetDatabase.Refresh();
    }

    private static void EnsureFolder(string folderPath)
    {
        string[] parts = folderPath.Split('/');
        string current = parts[0];

        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }

            current = next;
        }
    }

    private static string SanitizeFileName(string fileName)
    {
        foreach (char invalidChar in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(invalidChar, '_');
        }

        return fileName;
    }
}
