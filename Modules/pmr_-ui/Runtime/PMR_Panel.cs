using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "PMR_Panel", menuName = "PMR_Framework/Panel Database")]
public class PMR_Panel : ScriptableObject
{
    [SerializeField, HideInInspector, Tooltip("仅编辑器分组，运行时忽略")]
    private List<string> editorGroups = new List<string>();
    [SerializeField] private List<PMR_PanelEntry> panels = new List<PMR_PanelEntry>();

    public IReadOnlyList<string> EditorGroups => editorGroups;
    public IReadOnlyList<PMR_PanelEntry> Panels => panels;

    public bool TryGetPanel(string panelName, out PMR_PanelEntry panel)
    {
        panel = null;

        if (string.IsNullOrWhiteSpace(panelName))
        {
            return false;
        }

        for (int i = 0; i < panels.Count; i++)
        {
            if (panels[i] != null && string.Equals(panels[i].PanelName, panelName, StringComparison.Ordinal))
            {
                panel = panels[i];
                return true;
            }
        }

        return false;
    }

    public bool RegisterOrUpdate(PMR_PanelEntry panel)
    {
        if (panel == null || string.IsNullOrWhiteSpace(panel.PanelName))
        {
            return false;
        }

        for (int i = 0; i < panels.Count; i++)
        {
            if (panels[i] != null && string.Equals(panels[i].PanelName, panel.PanelName, StringComparison.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(panel.EditorGroup))
                    panel.SetEditorGroup(panels[i].EditorGroup);
                panels[i] = panel;
                return true;
            }
        }

        panels.Add(panel);
        return true;
    }

    public bool Remove(string panelName)
    {
        for (int i = panels.Count - 1; i >= 0; i--)
        {
            if (panels[i] != null && string.Equals(panels[i].PanelName, panelName, StringComparison.Ordinal))
            {
                panels.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    private void OnValidate()
    {
        panels.RemoveAll(panel => panel == null || string.IsNullOrWhiteSpace(panel.PanelName));
        if (editorGroups == null)
            editorGroups = new List<string>();

        for (int i = editorGroups.Count - 1; i >= 0; i--)
        {
            if (string.IsNullOrWhiteSpace(editorGroups[i]))
            {
                editorGroups.RemoveAt(i);
                continue;
            }

            editorGroups[i] = editorGroups[i].Trim();
            for (int j = 0; j < i; j++)
            {
                if (string.Equals(editorGroups[j], editorGroups[i], StringComparison.Ordinal))
                {
                    editorGroups.RemoveAt(i);
                    break;
                }
            }
        }

        for (int i = 0; i < panels.Count; i++)
        {
            string group = panels[i] != null ? panels[i].EditorGroup : null;
            if (string.IsNullOrWhiteSpace(group))
                continue;
            if (!ContainsEditorGroup(group))
                editorGroups.Add(group);
        }
    }

    public void EnsureEditorGroup(string groupName)
    {
        if (string.IsNullOrWhiteSpace(groupName) || ContainsEditorGroup(groupName))
            return;

        editorGroups.Add(groupName.Trim());
    }

    private bool ContainsEditorGroup(string groupName)
    {
        for (int i = 0; i < editorGroups.Count; i++)
        {
            if (string.Equals(editorGroups[i], groupName, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}

[Serializable]
public class PMR_PanelEntry
{
    [SerializeField] private string panelName;
    [SerializeField, HideInInspector, Tooltip("仅编辑器分组，运行时忽略")]
    private string editorGroup;
    [SerializeField] private PMR.PMR_PanelCategory category = PMR.PMR_PanelCategory.Fullscreen;
    [SerializeField] private GameObject prefab;
    [FormerlySerializedAs("cacheInstance")]
    [SerializeField] private bool keepInstanceOnHide = true;

    public PMR_PanelEntry(string panelName, GameObject prefab, PMR.PMR_PanelCategory category = PMR.PMR_PanelCategory.Fullscreen)
    {
        this.panelName = panelName;
        this.category = category;
        this.prefab = prefab;
    }

    public string PanelName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(panelName))
            {
                return panelName;
            }

            return prefab == null ? string.Empty : prefab.name;
        }
    }

    public string EditorGroup => editorGroup ?? string.Empty;
    public PMR.PMR_PanelCategory Category => category;
    public GameObject Prefab => prefab;
    public bool KeepInstanceOnHide => keepInstanceOnHide;

    public void SetPrefab(GameObject value)
    {
        prefab = value;
    }

    public void SetCategory(PMR.PMR_PanelCategory value)
    {
        category = value;
    }

    public void SetEditorGroup(string value)
    {
        editorGroup = value ?? string.Empty;
    }
}
