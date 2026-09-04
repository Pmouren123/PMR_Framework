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
        public string panelId;
        public string panelName;
        public string prefabPath;
        public string layer;
        public string keepInstanceOnHide;
        public string isModal;
        public string stretchToFit;
        public string siblingIndex;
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
        public List<string> issues;
    }

    [Serializable]
    private sealed class PanelData
    {
        public string panelId;
        public string panelName;
        public string prefabPath;
        public string layer;
        public bool keepInstanceOnHide;
        public bool isModal;
        public bool stretchToFit;
        public int siblingIndex;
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
        issues = CollectIssues(database)
    });

    private static string List(PMR_Panel database, string operation)
    {
        var result = BaseResponse(database, operation);
        result.panels = new List<PanelData>();
        foreach (PMR_PanelEntry entry in database.Panels)
            if (entry != null) result.panels.Add(ToData(entry));
        result.message = result.panels.Count + " panel(s)";
        return Serialize(result);
    }

    private static string Get(PMR_Panel database, Request request, string operation)
    {
        if (string.IsNullOrWhiteSpace(request.panelId)) return Error(operation, "panelId is required");
        if (!database.TryGetPanel(request.panelId, out PMR_PanelEntry entry))
            return Error(operation, "Panel was not found: " + request.panelId);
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
        if (string.IsNullOrWhiteSpace(request.panelId)) return Error(operation, "panelId is required");
        bool exists = database.TryGetPanel(request.panelId, out PMR_PanelEntry existing);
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
            string name = string.IsNullOrWhiteSpace(request.panelName) ? prefab.name : request.panelName;
            database.RegisterOrUpdate(new PMR_PanelEntry(request.panelId, name, prefab));
        }

        var serialized = new SerializedObject(database);
        SerializedProperty item = FindEntry(serialized.FindProperty("panels"), request.panelId);
        if (item == null) return Error(operation, "Could not serialize panel: " + request.panelId);
        SetString(item, "panelName", request.panelName);
        if (!string.IsNullOrWhiteSpace(request.prefabPath)) item.FindPropertyRelative("prefab").objectReferenceValue = prefab;
        SetEnum(item, "layer", request.layer);
        SetBool(item, "keepInstanceOnHide", request.keepInstanceOnHide);
        SetBool(item, "isModal", request.isModal);
        SetBool(item, "stretchToFit", request.stretchToFit);
        SetInt(item, "siblingIndex", request.siblingIndex);
        serialized.ApplyModifiedProperties();
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        database.TryGetPanel(request.panelId, out PMR_PanelEntry updated);
        var result = BaseResponse(database, operation);
        result.panel = ToData(updated);
        result.message = exists ? "updated" : "created";
        return Serialize(result);
    }

    private static string Unregister(PMR_Panel database, Request request, string operation)
    {
        if (string.IsNullOrWhiteSpace(request.panelId)) return Error(operation, "panelId is required");
        if (!database.TryGetPanel(request.panelId, out _)) return Error(operation, "Panel was not found: " + request.panelId);
        Undo.RecordObject(database, "AI Unregister PMR Panel");
        database.Remove(request.panelId);
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        var result = BaseResponse(database, operation);
        result.message = "unregistered; prefab was not deleted";
        return Serialize(result);
    }

    private static List<string> CollectIssues(PMR_Panel database)
    {
        var issues = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (PMR_PanelEntry entry in database.Panels)
        {
            if (entry == null) { issues.Add("null panel entry"); continue; }
            if (string.IsNullOrWhiteSpace(entry.PanelId)) issues.Add("panel with empty ID");
            else if (!ids.Add(entry.PanelId)) issues.Add("duplicate panel ID: " + entry.PanelId);
            if (entry.Prefab == null) issues.Add("missing prefab: " + entry.PanelId);
            else if (entry.Prefab.GetComponent<PMR.PMR_BasePanel>() == null)
                issues.Add("prefab missing PMR_BasePanel: " + entry.PanelId);
        }
        return issues;
    }

    private static SerializedProperty FindEntry(SerializedProperty panels, string id)
    {
        for (int i = 0; i < panels.arraySize; i++)
        {
            SerializedProperty item = panels.GetArrayElementAtIndex(i);
            if (item.FindPropertyRelative("panelId").stringValue == id) return item;
        }
        return null;
    }

    private static void SetString(SerializedProperty item, string name, string value)
    { if (value != null) item.FindPropertyRelative(name).stringValue = value; }

    private static void SetBool(SerializedProperty item, string name, string value)
    { if (!string.IsNullOrWhiteSpace(value) && bool.TryParse(value, out bool parsed)) item.FindPropertyRelative(name).boolValue = parsed; }

    private static void SetInt(SerializedProperty item, string name, string value)
    { if (!string.IsNullOrWhiteSpace(value) && int.TryParse(value, out int parsed)) item.FindPropertyRelative(name).intValue = parsed; }

    private static void SetEnum(SerializedProperty item, string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (!Enum.TryParse(value, true, out PMR.PMR_PanelLayer parsed)) throw new ArgumentException("Invalid layer: " + value);
        item.FindPropertyRelative(name).enumValueIndex = (int)parsed;
    }

    private static PanelData ToData(PMR_PanelEntry entry) => new PanelData
    {
        panelId = entry.PanelId,
        panelName = entry.PanelName,
        prefabPath = entry.Prefab == null ? null : AssetDatabase.GetAssetPath(entry.Prefab),
        layer = entry.Layer.ToString(),
        keepInstanceOnHide = entry.KeepInstanceOnHide,
        isModal = entry.IsModal,
        stretchToFit = entry.StretchToFit,
        siblingIndex = entry.SiblingIndex
    };

    private static Response BaseResponse(PMR_Panel database, string operation) => new Response
    { ok = true, operation = operation, databasePath = AssetDatabase.GetAssetPath(database) };

    private static string Error(string operation, string message) => Serialize(new Response
    { ok = false, operation = operation, message = message });

    private static string Serialize(Response response) => JsonUtility.ToJson(response, true);
}
