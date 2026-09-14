using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class PMR_UIMenu
{
    [MenuItem(PMR_UIEditorPaths.GameObjectMenuRoot + "/注册面板", false, -100)]
    private static void RegisterPanel(MenuCommand command)
    {
        GameObject target = GetTarget(command);
        if (target == null)
        {
            Debug.LogWarning("[PMR_UI] 请先选择一个面板 GameObject。");
            return;
        }

        // GameObject/ menus in Unity 6 rename the last created entity after the callback.
        // Defer AddComponent so Hierarchy does not cast a MonoBehaviour to GameObject.
        Selection.activeGameObject = target;
        EntityId targetEntityId = target.GetEntityId();
        EditorApplication.delayCall += () =>
        {
            GameObject delayedTarget = EditorUtility.EntityIdToObject(targetEntityId) as GameObject;
            if (delayedTarget == null)
            {
                Debug.LogWarning("[PMR_UI] 注册面板失败：目标对象已不存在。");
                return;
            }

            RegisterSelectedPanel(delayedTarget);
        };
    }

    private static void RegisterSelectedPanel(GameObject target)
    {
        PMR.PMR_BasePanel basePanel = target.GetComponent<PMR.PMR_BasePanel>();
        if (basePanel == null)
        {
            basePanel = Undo.AddComponent<PMR.PMR_BasePanel>(target);
            if (basePanel == null)
            {
                Debug.LogError($"[PMR_UI] 无法为 '{target.name}' 添加 PMR_BasePanel。");
                return;
            }

            Debug.Log($"[PMR_UI] 已为 '{target.name}' 添加 PMR_BasePanel。");
        }

        PMR_Panel database = EnsureDatabase();
        if (database == null)
        {
            Debug.LogError("[PMR_UI] 无法创建或加载 Panel Database，请检查 Assets/PMRProjectSettings/UI 文件夹和工程写入权限。");
            return;
        }

        string panelName = string.IsNullOrWhiteSpace(basePanel.PanelName) ? target.name : basePanel.PanelName;
        ApplyPanelIdentity(basePanel, panelName, basePanel.Category);

        GameObject prefab = ResolvePrefab(target, out string createdPrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[PMR_UI] 创建或获取 '{target.name}' 的预制体失败。");
            return;
        }

        if (TryGetRegisteredPanelByPrefab(database, prefab, out PMR_PanelEntry existing) && existing != null)
        {
            panelName = existing.PanelName;
        }
        else
        {
            panelName = target.name;
        }

        ApplyPanelIdentity(basePanel, panelName, basePanel.Category);

        try
        {
            ApplyPanelIdentity(prefab.GetComponent<PMR.PMR_BasePanel>(), panelName, basePanel.Category);

            if (!WarnIfPanelNameConflict(database, panelName, prefab))
            {
                RollbackCreatedPrefab(createdPrefabPath, database, panelName);
                return;
            }

            if (!PMR_UIEditorDialog.TryAskPanelGroup(database.EditorGroups, out string editorGroup))
            {
                RollbackCreatedPrefab(createdPrefabPath, database, panelName);
                return;
            }

            Undo.RecordObject(database, "Register Panel");
            if (!database.RegisterOrUpdate(new PMR_PanelEntry(panelName, prefab, basePanel.Category)))
            {
                RollbackCreatedPrefab(createdPrefabPath, database, panelName);
                Debug.LogError($"[PMR_UI] Register panel failed: {target.name}");
                return;
            }

            if (database.TryGetPanel(panelName, out PMR_PanelEntry registered))
                registered.SetEditorGroup(editorGroup);
            database.EnsureEditorGroup(editorGroup);

            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
        catch (Exception exception)
        {
            RollbackCreatedPrefab(createdPrefabPath, database, panelName);
            Debug.LogException(exception);
            return;
        }

        Selection.activeGameObject = target;
        EditorGUIUtility.PingObject(database);
        Debug.Log($"[PMR_UI] 已注册面板 '{panelName}' -> {AssetDatabase.GetAssetPath(prefab)}");
    }

    [MenuItem(PMR_UIEditorPaths.GameObjectMenuRoot + "/注册面板", true)]
    private static bool ValidateRegisterPanel()
    {
        return Selection.activeGameObject != null;
    }

    private static void ApplyPanelIdentity(PMR.PMR_BasePanel panel, string panelName, PMR.PMR_PanelCategory category)
    {
        if (panel == null)
        {
            return;
        }

        panel.SetPanelName(panelName);
        panel.SetCategory(category);
        EditorUtility.SetDirty(panel);
    }

    private static GameObject GetTarget(MenuCommand command)
    {
        if (command.context is GameObject contextObject)
        {
            return contextObject;
        }

        return Selection.activeGameObject;
    }

    private static bool TryGetRegisteredPanelByPrefab(PMR_Panel database, GameObject prefab, out PMR_PanelEntry panel)
    {
        panel = null;

        if (database == null || prefab == null)
        {
            return false;
        }

        for (int i = 0; i < database.Panels.Count; i++)
        {
            PMR_PanelEntry entry = database.Panels[i];
            if (entry != null && entry.Prefab == prefab)
            {
                panel = entry;
                return true;
            }
        }

        return false;
    }

    private static bool WarnIfPanelNameConflict(PMR_Panel database, string panelName, GameObject currentPrefab)
    {
        if (database == null || string.IsNullOrWhiteSpace(panelName))
        {
            return true;
        }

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

            string message = $"面板名称 '{panelName}' 已经被其他 Prefab 注册，不能重复使用。";
            Debug.LogWarning($"[PMR_UI] {message}");
            EditorUtility.DisplayDialog("面板名称冲突", message, "知道了");
            return false;
        }

        return true;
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

    private static void RollbackCreatedPrefab(string createdPrefabPath, PMR_Panel database, string panelName)
    {
        if (string.IsNullOrWhiteSpace(createdPrefabPath))
        {
            return;
        }

        if (database != null && !string.IsNullOrWhiteSpace(panelName))
        {
            database.Remove(panelName);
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
