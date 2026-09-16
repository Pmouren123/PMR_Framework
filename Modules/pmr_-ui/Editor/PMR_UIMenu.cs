using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class PMR_UIMenu
{
    private const string PendingRegisterPrefsKey = "PMR.UI.PendingPanelRegister";
    private const string PendingRegisterRetryPrefsKey = "PMR.UI.PendingPanelRegister.Retries";

    [Serializable]
    private sealed class PendingPanelRegister
    {
        public int TargetInstanceId;
        public string TargetAssetPath;
        public string ScriptAssetPath;
        public string EditorGroup;
    }

    [InitializeOnLoadMethod]
    private static void ResumePendingPanelRegister()
    {
        EditorApplication.delayCall += TryCompletePendingPanelRegister;
    }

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
#if UNITY_6000_0_OR_NEWER
        EntityId targetId = target.GetEntityId();
#else
        int targetId = target.GetInstanceID();
#endif
        EditorApplication.delayCall += () =>
        {
#if UNITY_6000_0_OR_NEWER
            GameObject delayedTarget = EditorUtility.EntityIdToObject(targetId) as GameObject;
#else
            GameObject delayedTarget = EditorUtility.InstanceIDToObject(targetId) as GameObject;
#endif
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
        PMR_Panel database = EnsureDatabase();
        if (database == null)
        {
            Debug.LogError("[PMR_UI] 无法创建或加载 Panel Database，请检查 Assets/PMRProjectSettings/UI 文件夹和工程写入权限。");
            return;
        }

        if (!PMR_UIEditorDialog.TryAskRegisterPanel(target, database.EditorGroups, out PMR_UIRegisterDialogResult result))
            return;

        if (result.GenerateScript)
        {
            SavePendingRegister(target, result.ScriptAssetPath, result.EditorGroup);
            AssetDatabase.ImportAsset(result.ScriptAssetPath);
            AssetDatabase.Refresh();
            Debug.Log($"[PMR_UI] 已生成面板脚本 '{result.ScriptAssetPath}'，等待编译后挂载并完成注册。");
            return;
        }

        FinishRegister(target, result.EditorGroup);
    }

    private static void SavePendingRegister(GameObject target, string scriptAssetPath, string editorGroup)
    {
        var pending = new PendingPanelRegister
        {
            TargetInstanceId = target.GetInstanceID(),
            TargetAssetPath = EditorUtility.IsPersistent(target) ? AssetDatabase.GetAssetPath(target) : string.Empty,
            ScriptAssetPath = scriptAssetPath,
            EditorGroup = editorGroup ?? string.Empty,
        };
        EditorPrefs.SetString(PendingRegisterPrefsKey, JsonUtility.ToJson(pending));
    }

    private static void TryCompletePendingPanelRegister()
    {
        if (!EditorPrefs.HasKey(PendingRegisterPrefsKey))
            return;

        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += TryCompletePendingPanelRegister;
            return;
        }

        string json = EditorPrefs.GetString(PendingRegisterPrefsKey, string.Empty);
        if (string.IsNullOrEmpty(json))
        {
            EditorPrefs.DeleteKey(PendingRegisterPrefsKey);
            EditorPrefs.DeleteKey(PendingRegisterRetryPrefsKey);
            return;
        }

        PendingPanelRegister pending = JsonUtility.FromJson<PendingPanelRegister>(json);
        if (pending == null || string.IsNullOrWhiteSpace(pending.ScriptAssetPath))
        {
            EditorPrefs.DeleteKey(PendingRegisterPrefsKey);
            EditorPrefs.DeleteKey(PendingRegisterRetryPrefsKey);
            return;
        }

        MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(pending.ScriptAssetPath);
        Type panelType = script != null ? script.GetClass() : null;
        if (panelType == null || !typeof(PMR.PMR_BasePanel).IsAssignableFrom(panelType))
        {
            int retries = EditorPrefs.GetInt(PendingRegisterRetryPrefsKey, 0);
            if (script != null && panelType == null && retries < 8)
            {
                EditorPrefs.SetInt(PendingRegisterRetryPrefsKey, retries + 1);
                EditorApplication.delayCall += TryCompletePendingPanelRegister;
                return;
            }

            EditorPrefs.DeleteKey(PendingRegisterPrefsKey);
            EditorPrefs.DeleteKey(PendingRegisterRetryPrefsKey);
            Debug.LogError($"[PMR_UI] 面板脚本编译失败或未继承 PMR_BasePanel: {pending.ScriptAssetPath}");
            return;
        }

        GameObject target = FindPendingTarget(pending);
        if (target == null)
        {
            EditorPrefs.DeleteKey(PendingRegisterPrefsKey);
            EditorPrefs.DeleteKey(PendingRegisterRetryPrefsKey);
            Debug.LogError("[PMR_UI] 注册面板失败：目标对象已不存在。");
            return;
        }

        EditorPrefs.DeleteKey(PendingRegisterPrefsKey);
        EditorPrefs.DeleteKey(PendingRegisterRetryPrefsKey);
        if (!TryAttachGeneratedPanel(target, panelType))
            return;

        FinishRegister(target, pending.EditorGroup);
    }

    private static GameObject FindPendingTarget(PendingPanelRegister pending)
    {
        if (pending == null)
            return null;

        GameObject target = EditorUtility.InstanceIDToObject(pending.TargetInstanceId) as GameObject;
        if (target != null)
            return target;

        if (string.IsNullOrWhiteSpace(pending.TargetAssetPath))
            return null;

        return AssetDatabase.LoadAssetAtPath<GameObject>(pending.TargetAssetPath);
    }

    private static bool TryAttachGeneratedPanel(GameObject target, Type panelType)
    {
        GameObject editTarget = GetPanelEditTarget(target);
        if (editTarget == null)
            return false;

        CapturePanelIdentity(target, editTarget, out string panelName, out PMR.PMR_PanelCategory category, out PMR.PMR_UIFader fader);

        if (EditorUtility.IsPersistent(editTarget))
        {
            string path = AssetDatabase.GetAssetPath(editTarget);
            if (!string.IsNullOrEmpty(path) && path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                GameObject contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!AttachPanelToObject(contents, panelType, panelName, category, fader, false))
                        return false;
                    PrefabUtility.SaveAsPrefabAsset(contents, path);
                    return true;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }
        }

        return AttachPanelToObject(editTarget, panelType, panelName, category, fader, true);
    }

    private static void CapturePanelIdentity(
        GameObject target,
        GameObject editTarget,
        out string panelName,
        out PMR.PMR_PanelCategory category,
        out PMR.PMR_UIFader fader)
    {
        panelName = target != null ? target.name : editTarget.name;
        category = PMR.PMR_PanelCategory.Fullscreen;
        fader = null;

        PMR.PMR_BasePanel existing = target != null ? target.GetComponent<PMR.PMR_BasePanel>() : null;
        if (existing == null && editTarget != null)
            existing = editTarget.GetComponent<PMR.PMR_BasePanel>();
        if (existing == null)
            return;

        panelName = existing.PanelName;
        category = existing.Category;
        fader = existing.Fader;
    }

    private static bool AttachPanelToObject(
        GameObject target,
        Type panelType,
        string panelName,
        PMR.PMR_PanelCategory category,
        PMR.PMR_UIFader fader,
        bool recordUndo)
    {
        PMR.PMR_BasePanel existing = target.GetComponent<PMR.PMR_BasePanel>();
        if (existing != null)
        {
            if (existing.GetType() == panelType)
            {
                ApplyPanelIdentity(existing, panelName, category);
                AssignPanelFader(existing, fader);
                Debug.Log($"[PMR_UI] '{target.name}' 已挂载 {panelType.Name}。");
                return true;
            }

            if (recordUndo)
                Undo.DestroyObjectImmediate(existing);
            else
                UnityEngine.Object.DestroyImmediate(existing);
        }

        Component added = recordUndo
            ? Undo.AddComponent(target, panelType)
            : target.AddComponent(panelType);
        var basePanel = added as PMR.PMR_BasePanel;
        if (basePanel == null)
        {
            Debug.LogError($"[PMR_UI] 无法为 '{target.name}' 添加 {panelType.Name}。");
            return false;
        }

        ApplyPanelIdentity(basePanel, panelName, category);
        AssignPanelFader(basePanel, fader);
        EditorUtility.SetDirty(target);
        Debug.Log($"[PMR_UI] 已为 '{target.name}' 添加 {panelType.Name}。");
        return true;
    }

    private static void AssignPanelFader(PMR.PMR_BasePanel panel, PMR.PMR_UIFader fader)
    {
        if (panel == null)
            return;

        PMR.PMR_UIFader localFader = panel.GetComponent<PMR.PMR_UIFader>();
        if (localFader != null)
            panel.SetFader(localFader);
        else if (fader != null && fader.gameObject == panel.gameObject)
            panel.SetFader(fader);
    }

    private static GameObject GetPanelEditTarget(GameObject target)
    {
        if (target == null)
            return null;

        if (EditorUtility.IsPersistent(target))
            return target;

        GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(target);
        if (source != null && EditorUtility.IsPersistent(source))
            return source;

        return target;
    }

    private static void FinishRegister(GameObject target, string editorGroup)
    {
        PMR.PMR_BasePanel basePanel = target.GetComponent<PMR.PMR_BasePanel>();
        if (basePanel == null)
        {
            GameObject editTarget = GetPanelEditTarget(target);
            if (editTarget != null)
                basePanel = editTarget.GetComponent<PMR.PMR_BasePanel>();
        }

        if (basePanel == null)
        {
            Debug.LogError($"[PMR_UI] '{target.name}' 缺少继承 PMR_BasePanel 的面板脚本。");
            return;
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
