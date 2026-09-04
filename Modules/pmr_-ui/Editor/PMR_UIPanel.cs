using UnityEngine;

[DisallowMultipleComponent]
public class PMR_UIPanel : MonoBehaviour
{
    [SerializeField] private string panelId;
    [SerializeField] private string panelName;

    public string PanelId => string.IsNullOrWhiteSpace(panelId) ? name : panelId;
    public string PanelName => string.IsNullOrWhiteSpace(panelName) ? name : panelName;
    public void SetPanelId(string value) => panelId = value;
    public void SetPanelName(string value) => panelName = value;
}
