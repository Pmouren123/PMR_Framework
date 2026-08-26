using System.Collections.Generic;
using UnityEngine;

/// <summary>面板查看器窗口状态持久化</summary>
internal class PMR_UIPanelViewerSettings : ScriptableObject
{
    public string databaseAssetGuid;
    public string searchFilter = "";
    public Vector2 scrollPosition;
    public List<string> collapsedPanelIds = new List<string>();
    public int selectedPanelIndex = -1;

    private static PMR_UIPanelViewerSettings instance;

    public static PMR_UIPanelViewerSettings Instance
    {
        get
        {
            if (instance == null)
            {
                instance = LoadOrCreate();
            }
            return instance;
        }
    }

    private static PMR_UIPanelViewerSettings LoadOrCreate()
    {
        string path = PMR_UIEditorPaths.ViewerSettingsPath;
        var settings = UnityEditor.AssetDatabase.LoadAssetAtPath<PMR_UIPanelViewerSettings>(path);
        if (settings != null)
            return settings;

        settings = UnityEditor.AssetDatabase.LoadAssetAtPath<PMR_UIPanelViewerSettings>(PMR_UIEditorPaths.LegacyViewerSettingsPath);
        if (settings != null)
            return settings;

        // 确保父目录存在
        string dir = System.IO.Path.GetDirectoryName(path);
        if (!System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.CreateDirectory(dir);
            UnityEditor.AssetDatabase.Refresh();
        }

        settings = CreateInstance<PMR_UIPanelViewerSettings>();
        UnityEditor.AssetDatabase.CreateAsset(settings, path);
        UnityEditor.AssetDatabase.SaveAssets();
        return settings;
    }

    public void Save()
    {
        UnityEditor.EditorUtility.SetDirty(this);
    }

    public bool IsCollapsed(string panelId)
    {
        return collapsedPanelIds.Contains(panelId);
    }

    public void SetCollapsed(string panelId, bool collapsed)
    {
        if (collapsed)
        {
            if (!collapsedPanelIds.Contains(panelId))
                collapsedPanelIds.Add(panelId);
        }
        else
        {
            collapsedPanelIds.Remove(panelId);
        }
        Save();
    }
}
