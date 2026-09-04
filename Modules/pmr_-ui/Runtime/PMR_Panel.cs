using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "PMR_Panel", menuName = "PMR_Framework/Panel Database")]
public class PMR_Panel : ScriptableObject
{
    [SerializeField] private List<PMR_PanelEntry> panels = new List<PMR_PanelEntry>();

    public IReadOnlyList<PMR_PanelEntry> Panels => panels;

    public bool TryGetPanel(string panelId, out PMR_PanelEntry panel)
    {
        panel = null;

        if (string.IsNullOrWhiteSpace(panelId))
        {
            return false;
        }

        for (int i = 0; i < panels.Count; i++)
        {
            if (panels[i] != null && string.Equals(panels[i].PanelId, panelId, StringComparison.Ordinal))
            {
                panel = panels[i];
                return true;
            }
        }

        return false;
    }

    public bool RegisterOrUpdate(PMR_PanelEntry panel)
    {
        if (panel == null || string.IsNullOrWhiteSpace(panel.PanelId))
        {
            return false;
        }

        for (int i = 0; i < panels.Count; i++)
        {
            if (panels[i] != null && string.Equals(panels[i].PanelId, panel.PanelId, StringComparison.Ordinal))
            {
                panels[i] = panel;
                return true;
            }
        }

        panels.Add(panel);
        return true;
    }

    public bool Remove(string panelId)
    {
        for (int i = panels.Count - 1; i >= 0; i--)
        {
            if (panels[i] != null && string.Equals(panels[i].PanelId, panelId, StringComparison.Ordinal))
            {
                panels.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    private void OnValidate()
    {
        panels.RemoveAll(panel => panel == null || string.IsNullOrWhiteSpace(panel.PanelId));
    }
}

[Serializable]
public class PMR_PanelEntry
{
    [SerializeField] private string panelId;
    [SerializeField] private string panelName;
    [SerializeField] private GameObject prefab;
    [FormerlySerializedAs("cacheInstance")]
    [SerializeField] private bool keepInstanceOnHide = true;
    [SerializeField] private int siblingIndex = -1;

    [Header("Panel Layout")]
    [SerializeField] private PMR.PMR_PanelLayer layer = PMR.PMR_PanelLayer.Normal;
    [Tooltip("开启后打开面板时自动生成半透明遮罩, 阻止点击下层面板")] [SerializeField] private bool isModal;
    [Tooltip("是否拉伸到全屏(关掉则保持预制体原始大小)")] [SerializeField] private bool stretchToFit = true;

    public PMR_PanelEntry(string panelId, GameObject prefab)
        : this(panelId, prefab == null ? panelId : prefab.name, prefab)
    {
    }

    public PMR_PanelEntry(string panelId, string panelName, GameObject prefab)
    {
        this.panelId = panelId;
        this.panelName = panelName;
        this.prefab = prefab;
    }

    public string PanelId => panelId;
    public string PanelName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(panelName))
            {
                return panelName;
            }

            return prefab == null ? panelId : prefab.name;
        }
    }

    public GameObject Prefab => prefab;
    public bool KeepInstanceOnHide => keepInstanceOnHide;
    public int SiblingIndex => siblingIndex;
    public PMR.PMR_PanelLayer Layer => layer;
    public bool IsModal => isModal;
    public bool StretchToFit => stretchToFit;

    public void SetPrefab(GameObject value)
    {
        prefab = value;
    }
}
