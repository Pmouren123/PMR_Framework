using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    /// <summary>模态遮罩, 自动创建在 Popup 层和 Normal 层之间</summary>
    public class PMR_UIKitModalMask : MonoBehaviour
    {
        [SerializeField] private Color maskColor = new Color(0f, 0f, 0f, 0.5f);

        private CanvasGroup canvasGroup;
        private Canvas canvas;
        private PMR_BasePanel currentOwner;
        private static int globalSortOrder = 199;

        public bool IsActive => gameObject.activeSelf && canvasGroup != null && canvasGroup.alpha > 0.01f;

        private void Awake()
        {
            canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
                canvasGroup = gameObject.AddComponent<CanvasGroup>();

            canvas = GetComponent<Canvas>();
            if (canvas == null)
                canvas = gameObject.AddComponent<Canvas>();

            canvas.overrideSorting = true;
            canvas.sortingOrder = globalSortOrder;
            gameObject.AddComponent<UnityEngine.UI.Image>().color = maskColor;

            Hide();
        }

        /// <summary>显示遮罩, 返回关联的遮罩实例</summary>
        public static PMR_UIKitModalMask Show(PMR_BasePanel owner, Transform parent)
        {
            var mask = GetOrCreate(parent);
            mask.currentOwner = owner;
            mask.gameObject.SetActive(true);
            mask.canvasGroup.alpha = 1f;
            mask.canvasGroup.blocksRaycasts = true;
            mask.canvas.sortingOrder = owner.Layer == PMR_PanelLayer.TopMost ? globalSortOrder + 5 : globalSortOrder;
            return mask;
        }

        /// <summary>隐藏遮罩</summary>
        public static void HideCurrent(PMR_BasePanel owner)
        {
            var mask = FindAnyObjectByType<PMR_UIKitModalMask>(FindObjectsInactive.Include);
            if (mask != null && mask.currentOwner == owner)
                mask.Hide();
        }

        private void Hide()
        {
            currentOwner = null;
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false;
            gameObject.SetActive(false);
        }

        private static PMR_UIKitModalMask GetOrCreate(Transform parent)
        {
            var existing = FindAnyObjectByType<PMR_UIKitModalMask>(FindObjectsInactive.Include);
            if (existing != null)
                return existing;

            var go = new GameObject("PMR_UIKit_ModalMask");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return go.AddComponent<PMR_UIKitModalMask>();
        }
    }
}
