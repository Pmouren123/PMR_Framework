using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Structured editor API for AI and automation. All requests and responses are JSON.</summary>
public static class PMR_UIAI
{
    [Serializable]
    private sealed class Request
    {
        public string operation;
        public string panelName;
        public string panelId;
        public string prefabPath;
        public string category;
        public string editorGroup;
        public string keepInstanceOnHide;
    }

    [Serializable]
    private sealed class Response
    {
        public bool ok;
        public string operation;
        public string message;
        public string databasePath;
        public PanelData panel;
        public List<PanelData> panels;
        public List<string> groups;
        public List<string> issues;
    }

    [Serializable]
    private sealed class PanelData
    {
        public string panelName;
        public string prefabPath;
        public string category;
        public string editorGroup;
        public bool keepInstanceOnHide;
    }

    /// <summary>
    /// Executes status, list, get, validate, upsert, or unregister. This method never deletes assets.
    /// </summary>
    public static string Execute(string requestJson)
    {
        Request request;
        try
        {
            request = JsonUtility.FromJson<Request>(requestJson);
        }
        catch (Exception exception)
        {
            return Error(null, "Invalid JSON: " + exception.Message);
        }

        if (request == null || string.IsNullOrWhiteSpace(request.operation))
            return Error(null, "operation is required");

        string operation = request.operation.Trim().ToLowerInvariant();
        PMR_Panel database = PMR_UIEditorPaths.FindPanelDatabase();
        if (database == null)
            return Error(operation, "PMR_Panel database was not found");

        try
        {
            switch (operation)
            {
                case "status": return Status(database, operation);
                case "list": return List(database, operation);
                case "get": return Get(database, request, operation);
                case "validate": return Validate(database, operation);
                case "upsert": return Upsert(database, request, operation);
                case "unregister": return Unregister(database, request, operation);
                default: return Error(operation, "Unknown operation: " + request.operation);
            }
        }
        catch (Exception exception)
        {
            return Error(operation, exception.GetType().Name + ": " + exception.Message);
        }
    }

    private static string Status(PMR_Panel database, string operation) => Serialize(new Response
    {
        ok = true,
        operation = operation,
        message = "ready",
        databasePath = AssetDatabase.GetAssetPath(database),
        groups = CopyGroups(database),
        issues = CollectIssues(database)
    });

    private static string List(PMR_Panel database, string operation)
    {
        var result = BaseResponse(database, operation);
        result.panels = new List<PanelData>();
        foreach (PMR_PanelEntry entry in database.Panels)
            if (entry != null) result.panels.Add(ToData(entry));
        result.groups = CopyGroups(database);
        result.message = result.panels.Count + " panel(s)";
        return Serialize(result);
    }

    private static string Get(PMR_Panel database, Request request, string operation)
    {
        string panelName = ResolvePanelName(request);
        if (string.IsNullOrWhiteSpace(panelName)) return Error(operation, "panelName is required");
        if (!database.TryGetPanel(panelName, out PMR_PanelEntry entry))
            return Error(operation, "Panel was not found: " + panelName);
        var result = BaseResponse(database, operation);
        result.panel = ToData(entry);
        result.message = "found";
        return Serialize(result);
    }

    private static string Validate(PMR_Panel database, string operation)
    {
        var result = BaseResponse(database, operation);
        result.issues = CollectIssues(database);
        result.message = result.issues.Count == 0 ? "valid" : result.issues.Count + " issue(s)";
        return Serialize(result);
    }

    private static string Upsert(PMR_Panel database, Request request, string operation)
    {
        string panelName = ResolvePanelName(request);
        if (string.IsNullOrWhiteSpace(panelName)) return Error(operation, "panelName is required");
        bool exists = database.TryGetPanel(panelName, out PMR_PanelEntry existing);
        GameObject prefab = existing?.Prefab;
        if (!string.IsNullOrWhiteSpace(request.prefabPath))
        {
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(request.prefabPath);
            if (prefab == null) return Error(operation, "Prefab was not found: " + request.prefabPath);
        }
        if (!exists && prefab == null) return Error(operation, "prefabPath is required for a new panel");

        Undo.RecordObject(database, "AI Upsert PMR Panel");
        if (!exists)
        {
            PMR.PMR_PanelCategory createdCategory = PMR.PMR_PanelCategory.Fullscreen;
            if (!string.IsNullOrWhiteSpace(request.category) && !PMR.PMR_PanelCategoryUtil.TryParse(request.category, out createdCategory))
                throw new ArgumentException("Invalid category: " + request.category);
            database.RegisterOrUpdate(new PMR_PanelEntry(panelName, prefab, createdCategory));
        }

        var serialized = new SerializedObject(database);
        SerializedProperty item = FindEntry(serialized.FindProperty("panels"), panelName);
        if (item == null) return Error(operation, "Could not serialize panel: " + panelName);
        if (!string.IsNullOrWhiteSpace(request.panelName))
            SetString(item, "panelName", request.panelName);
        if (!string.IsNullOrWhiteSpace(request.prefabPath)) item.FindPropertyRelative("prefab").objectReferenceValue = prefab;
        SetCategory(item, request.category);
        SetEditorGroup(serialized, item, request.editorGroup);
        SetBool(item, "keepInstanceOnHide", request.keepInstanceOnHide);
        serialized.ApplyModifiedProperties();
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        database.TryGetPanel(panelName, out PMR_PanelEntry updated);
        var result = BaseResponse(database, operation);
        result.panel = ToData(updated);
        result.message = exists ? "updated" : "created";
        return Serialize(result);
    }

    private static string Unregister(PMR_Panel database, Request request, string operation)
    {
        string panelName = ResolvePanelName(request);
        if (string.IsNullOrWhiteSpace(panelName)) return Error(operation, "panelName is required");
        if (!database.TryGetPanel(panelName, out _)) return Error(operation, "Panel was not found: " + panelName);
        Undo.RecordObject(database, "AI Unregister PMR Panel");
        database.Remove(panelName);
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        var result = BaseResponse(database, operation);
        result.message = "unregistered; prefab was not deleted";
        return Serialize(result);
    }

    private static List<string> CollectIssues(PMR_Panel database)
    {
        var issues = new List<string>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (PMR_PanelEntry entry in database.Panels)
        {
            if (entry == null) { issues.Add("null panel entry"); continue; }
            if (string.IsNullOrWhiteSpace(entry.PanelName)) issues.Add("panel with empty name");
            else if (!names.Add(entry.PanelName)) issues.Add("duplicate panel name: " + entry.PanelName);
            if (entry.Prefab == null) issues.Add("missing prefab: " + entry.PanelName);
            else if (entry.Prefab.GetComponent<PMR.PMR_BasePanel>() == null)
                issues.Add("prefab missing PMR_BasePanel: " + entry.PanelName);
        }
        return issues;
    }

    private static string ResolvePanelName(Request request)
    {
        if (request == null)
            return null;
        if (!string.IsNullOrWhiteSpace(request.panelName))
            return request.panelName;
        return request.panelId;
    }

    private static SerializedProperty FindEntry(SerializedProperty panels, string panelName)
    {
        for (int i = 0; i < panels.arraySize; i++)
        {
            SerializedProperty item = panels.GetArrayElementAtIndex(i);
            if (item.FindPropertyRelative("panelName").stringValue == panelName) return item;
        }
        return null;
    }

    private static void SetString(SerializedProperty item, string name, string value)
    { if (value != null) item.FindPropertyRelative(name).stringValue = value; }

    private static void SetBool(SerializedProperty item, string name, string value)
    { if (!string.IsNullOrWhiteSpace(value) && bool.TryParse(value, out bool parsed)) item.FindPropertyRelative(name).boolValue = parsed; }

    private static void SetCategory(SerializedProperty item, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (!PMR.PMR_PanelCategoryUtil.TryParse(value, out PMR.PMR_PanelCategory parsed))
            throw new ArgumentException("Invalid category: " + value);
        item.FindPropertyRelative("category").enumValueIndex = (int)parsed;
    }

    private static void SetEditorGroup(SerializedObject serialized, SerializedProperty item, string editorGroup)
    {
        if (editorGroup == null)
            return;

        item.FindPropertyRelative("editorGroup").stringValue = editorGroup;
        if (string.IsNullOrWhiteSpace(editorGroup))
            return;

        SerializedProperty groups = serialized.FindProperty("editorGroups");
        if (groups == null)
            return;

        for (int i = 0; i < groups.arraySize; i++)
        {
            if (string.Equals(groups.GetArrayElementAtIndex(i).stringValue, editorGroup, StringComparison.Ordinal))
                return;
        }

        groups.arraySize++;
        groups.GetArrayElementAtIndex(groups.arraySize - 1).stringValue = editorGroup;
    }

    private static List<string> CopyGroups(PMR_Panel database)
    {
        var groups = new List<string>();
        IReadOnlyList<string> source = database.EditorGroups;
        for (int i = 0; i < source.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(source[i]))
                groups.Add(source[i]);
        }

        return groups;
    }

    private static PanelData ToData(PMR_PanelEntry entry) => new PanelData
    {
        panelName = entry.PanelName,
        prefabPath = entry.Prefab == null ? null : AssetDatabase.GetAssetPath(entry.Prefab),
        category = entry.Category.ToString(),
        editorGroup = entry.EditorGroup,
        keepInstanceOnHide = entry.KeepInstanceOnHide
    };

    private static Response BaseResponse(PMR_Panel database, string operation) => new Response
    { ok = true, operation = operation, databasePath = AssetDatabase.GetAssetPath(database) };

    private static string Error(string operation, string message) => Serialize(new Response
    { ok = false, operation = operation, message = message });

    private static string Serialize(Response response) => JsonUtility.ToJson(response, true);
}
