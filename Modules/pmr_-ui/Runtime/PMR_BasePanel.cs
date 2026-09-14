using UnityEngine;
using UnityEngine.Events;

namespace PMR
{
    /// <summary>Unified runtime panel lifecycle base.</summary>
    [DisallowMultipleComponent]
    public class PMR_BasePanel : MonoBehaviour
    {
        [Header("Panel")]
        [SerializeField] private string panelId;
        [SerializeField] private string panelName;
        [SerializeField] private PMR_PanelCategory category = PMR_PanelCategory.Fullscreen;

        [Header("Fader")]
        [SerializeField] private PMR_UIFader fader;

        [SerializeField, HideInInspector] private bool enableFade = true;
        [Min(0f)] [SerializeField, HideInInspector] private float fadeInDuration = 0.25f;
        [Min(0f)] [SerializeField, HideInInspector] private float fadeOutDuration = 0.25f;
        [SerializeField, HideInInspector] private AnimationCurve fadeInCurve;
        [SerializeField, HideInInspector] private AnimationCurve fadeOutCurve;
        [SerializeField, HideInInspector] private bool fadeMigratedToFader;
        [SerializeField, HideInInspector] private bool faderSlotMigrated;

        public string PanelId => string.IsNullOrWhiteSpace(panelId) ? name : panelId;
        public string PanelName => string.IsNullOrWhiteSpace(panelName) ? name : panelName;
        public PMR_PanelCategory Category => category;
        public PMR_UIFader Fader => fader;
        public CanvasGroup CanvasGroup => fader != null ? fader.CanvasGroup : null;
        public bool EnableFade => fader != null && fader.isActiveAndEnabled && (fader.UseFadeIn || fader.UseFadeOut);
        public float FadeInDuration => fader != null ? fader.FadeInDuration : fadeInDuration;
        public float FadeOutDuration => fader != null ? fader.FadeOutDuration : fadeOutDuration;
        public AnimationCurve FadeInCurve => fader != null ? fader.FadeInCurve : fadeInCurve;
        public AnimationCurve FadeOutCurve => fader != null ? fader.FadeOutCurve : fadeOutCurve;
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

        public bool ShouldFadeIn(bool animate = true) => fader != null && fader.ShouldFadeIn(animate);
        public bool ShouldFadeOut(bool animate = true) => fader != null && fader.ShouldFadeOut(animate);

        internal void InternalOpen(object userData)
        {
            IsOpen = true;
            IsVisible = true;
            gameObject.SetActive(true);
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

        internal void InternalShow(bool applyVisibility = true)
        {
            IsVisible = true;
            IsOpen = true;
            gameObject.SetActive(true);
            if (applyVisibility)
                fader?.SetVisible();
            OnShow();
        }

        protected virtual void Awake()
        {
            MigrateFaderSlot();
        }

        private void OnValidate()
        {
            MigrateFaderSlot();
        }

        private void MigrateFaderSlot()
        {
            if (!faderSlotMigrated)
            {
                if (fader == null)
                    fader = GetComponent<PMR_UIFader>();
                faderSlotMigrated = true;
            }

            if (fadeMigratedToFader || fader == null)
                return;

            fader.ApplyMigratedSettings(enableFade, enableFade, fadeInDuration, fadeOutDuration, fadeInCurve, fadeOutCurve);
            fadeMigratedToFader = true;
        }

        public void SetPanelId(string value) => panelId = value;
        public void SetPanelName(string value) => panelName = value;
        public void SetCategory(PMR_PanelCategory value) => category = value;
        public void SetFader(PMR_UIFader value) => fader = value;
    }
}
