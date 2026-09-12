using UnityEngine;
using UnityEngine.Events;

namespace PMR
{
    /// <summary>Unified runtime panel lifecycle base.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public class PMR_BasePanel : MonoBehaviour
    {
        [Header("Panel")]
        [SerializeField] private string panelId;
        [SerializeField] private string panelName;
        [SerializeField] private PMR_PanelCategory category = PMR_PanelCategory.Fullscreen;

        [Header("Fade")]
        [SerializeField] private bool enableFade = true;
        [Min(0f)] [SerializeField] private float fadeInDuration = 0.25f;
        [Min(0f)] [SerializeField] private float fadeOutDuration = 0.25f;
        [SerializeField] private AnimationCurve fadeInCurve;
        [SerializeField] private AnimationCurve fadeOutCurve;

        [System.NonSerialized] public CanvasGroup CanvasGroup;
        public string PanelId => string.IsNullOrWhiteSpace(panelId) ? name : panelId;
        public string PanelName => string.IsNullOrWhiteSpace(panelName) ? name : panelName;
        public PMR_PanelCategory Category => category;
        public bool EnableFade => enableFade;
        public float FadeInDuration => fadeInDuration;
        public float FadeOutDuration => fadeOutDuration;
        public AnimationCurve FadeInCurve => fadeInCurve;
        public AnimationCurve FadeOutCurve => fadeOutCurve;
        public bool IsOpen { get; private set; }
        public bool IsVisible { get; private set; }
        public UnityEvent OnOpened = new UnityEvent();
        public UnityEvent OnClosed = new UnityEvent();

        public virtual void OnInit() { }
        public virtual void OnOpen(object userData = null) { }
        public virtual void Refresh(object userData = null) { }
        public virtual void OnShow() { }
        public virtual void OnHide() { }
        public virtual void OnClose() { }
        public virtual void OnPoolReuse() { }

        internal void InternalOpen(object userData)
        {
            IsOpen = true;
            IsVisible = true;
            gameObject.SetActive(true);
            CanvasGroup.alpha = 1f;
            CanvasGroup.interactable = true;
            CanvasGroup.blocksRaycasts = true;
            OnOpen(userData);
            OnShow();
            OnOpened.Invoke();
        }

        internal void InternalClose()
        {
            IsOpen = false;
            IsVisible = false;
            OnHide();
            OnClose();
            OnClosed.Invoke();
        }

        internal void InternalHide()
        {
            IsVisible = false;
            OnHide();
            gameObject.SetActive(false);
        }

        internal void InternalShow()
        {
            IsVisible = true;
            IsOpen = true;
            gameObject.SetActive(true);
            CanvasGroup.alpha = 1f;
            CanvasGroup.interactable = true;
            CanvasGroup.blocksRaycasts = true;
            OnShow();
        }

        protected virtual void Awake()
        {
            CanvasGroup = GetComponent<CanvasGroup>();
            if (CanvasGroup == null)
                CanvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        public void SetPanelId(string value) => panelId = value;
        public void SetPanelName(string value) => panelName = value;
        public void SetCategory(PMR_PanelCategory value) => category = value;
    }
}
