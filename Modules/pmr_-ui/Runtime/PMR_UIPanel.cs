using UnityEngine;

[DisallowMultipleComponent]
public class PMR_UIPanel : MonoBehaviour
{
    [SerializeField] private string panelId;
    [SerializeField] private string panelName;

    [Header("淡入淡出")]
    [SerializeField] private bool enableFade = true;
    [Tooltip("淡入时长(秒)")] [SerializeField] private float fadeInDuration = 0.25f;
    [Tooltip("淡出时长(秒)")] [SerializeField] private float fadeOutDuration = 0.25f;
    [Tooltip("淡入曲线")] [SerializeField] private AnimationCurve fadeInCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("淡出曲线")] [SerializeField] private AnimationCurve fadeOutCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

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

    public string PanelName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(panelName))
            {
                return panelName;
            }

            return name;
        }
    }

    public void SetPanelId(string value)
    {
        panelId = value;
    }

    public void SetPanelName(string value)
    {
        panelName = value;
    }

    public bool EnableFade => enableFade;
    public float FadeInDuration => fadeInDuration;
    public float FadeOutDuration => fadeOutDuration;
    public AnimationCurve FadeInCurve => fadeInCurve;
    public AnimationCurve FadeOutCurve => fadeOutCurve;
}
