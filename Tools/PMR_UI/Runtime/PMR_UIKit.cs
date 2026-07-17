using UnityEngine;
using UnityEngine.Events;

namespace PMR
{
    /// <summary>面板生命周期基类, 替代 PMR_UIPanel</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public abstract class PMR_BasePanel : MonoBehaviour
    {
        [Header("面板配置")]
        [SerializeField] private string panelId;
        [SerializeField] private PMR_PanelLayer layer = PMR_PanelLayer.Normal;
        [Tooltip("开启后打开面板时自动生成半透明遮罩, 阻止点击下层面板")] [SerializeField] private bool isModal;

        /// <summary>CanvasGroup 缓存</summary>
        [System.NonSerialized] public CanvasGroup CanvasGroup;

        /// <summary>面板 ID</summary>
        public string PanelId => string.IsNullOrWhiteSpace(panelId) ? name : panelId;

        /// <summary>面板层级</summary>
        public PMR_PanelLayer Layer => layer;

        /// <summary>是否模态(显示时自动遮罩下层)</summary>
        public bool IsModal => isModal;

        /// <summary>面板是否处于打开状态</summary>
        public bool IsOpen { get; private set; }

        /// <summary>面板是否处于显示状态</summary>
        public bool IsVisible { get; private set; }

        /// <summary>打开完成事件</summary>
        public UnityEvent OnOpened = new UnityEvent();

        /// <summary>关闭完成事件</summary>
        public UnityEvent OnClosed = new UnityEvent();

        /// <summary>初始化, 仅调用一次</summary>
        public virtual void OnInit() { }

        /// <summary>每次打开时调用</summary>
        public virtual void OnOpen(object userData = null) { }

        /// <summary>每次显示(SetActive=true)时调用</summary>
        public virtual void OnShow() { }

        /// <summary>每次隐藏(SetActive=false)时调用</summary>
        public virtual void OnHide() { }

        /// <summary>关闭(销毁)时调用</summary>
        public virtual void OnClose() { }

        /// <summary>从对象池取出复用时调用, 重置面板状态</summary>
        public virtual void OnPoolReuse() { }

        /// <summary>内部打开流程</summary>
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

        /// <summary>内部关闭流程</summary>
        internal void InternalClose()
        {
            IsOpen = false;
            IsVisible = false;
            OnHide();
            OnClose();
            OnClosed.Invoke();
        }

        /// <summary>内部隐藏(保持实例)</summary>
        internal void InternalHide()
        {
            IsVisible = false;
            OnHide();
            gameObject.SetActive(false);
        }

        /// <summary>内部显示(复用实例)</summary>
        internal void InternalShow()
        {
            IsVisible = true;
            gameObject.SetActive(true);
            CanvasGroup.alpha = 1f;
            OnShow();
        }

        protected virtual void Awake()
        {
            CanvasGroup = GetComponent<CanvasGroup>();
            if (CanvasGroup == null)
                CanvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        internal void SetPanelId(string id) => panelId = id;
    }
}
