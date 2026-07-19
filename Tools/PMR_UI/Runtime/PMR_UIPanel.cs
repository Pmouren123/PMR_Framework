using UnityEngine;

[DisallowMultipleComponent]
public class PMR_UIPanel : MonoBehaviour
{
    [SerializeField] private string panelId;

    [Header("淡入淡出")]
    [SerializeField] private bool enableFade = true;
    [Tooltip("淡入时长(秒)")] [SerializeField] private float fadeInDuration = 0.25f;
    [Tooltip("淡出时长(秒)")] [SerializeField] private float fadeOutDuration = 0.25f;
    [Tooltip("淡入曲线(可选, 为空则线性)")] [SerializeField] private AnimationCurve fadeInCurve;
    [Tooltip("淡出曲线(可选, 为空则线性)")] [SerializeField] private AnimationCurve fadeOutCurve;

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

    public bool EnableFade => enableFade;
    public float FadeInDuration => fadeInDuration;
    public float FadeOutDuration => fadeOutDuration;
    public AnimationCurve FadeInCurve => fadeInCurve;
    public AnimationCurve FadeOutCurve => fadeOutCurve;
}
