using UnityEngine;

[DisallowMultipleComponent]
public class PMR_UIPanel : MonoBehaviour
{
    [SerializeField] private string panelId;

    public string PanelId
    {
        get
        {
            if (string.IsNullOrWhiteSpace(panelId))
            {
                return name;
            }

            return panelId;
        }
    }

    public void SetPanelId(string value)
    {
        panelId = value;
    }
}
