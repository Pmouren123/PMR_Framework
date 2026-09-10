using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>统一控制 Canvas、SpriteRenderer 和 UGUI 子节点的渲染顺序。</summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[AddComponentMenu("PMR_Framework/PMR Sorting")]
public class PMR_Sorting : MonoBehaviour
{
    public static event Action OnAnyChanged;

    [Header("排序")]
    [SerializeField] private PMR.PMR_PanelLayer layer = PMR.PMR_PanelLayer.Normal;
    [Min(0)] [SerializeField] private int order;

    [PMR_SortingLayer]
    [SerializeField] private string sortingLayerName = "Default";

    private Canvas canvas;
    private SpriteRenderer spriteRenderer;
    private bool isUiChild;

    public PMR.PMR_PanelLayer Layer
    {
        get => layer;
        set
        {
            if (layer == value) return;
            layer = value;
            ApplySorting();
        }
    }

    public int Order
    {
        get => order;
        set
        {
            int clamped = Mathf.Max(0, value);
            if (order == clamped) return;
            order = clamped;
            ApplySorting();
        }
    }

    public string SortingLayerName
    {
        get => string.IsNullOrEmpty(sortingLayerName) ? "Default" : sortingLayerName;
        set
        {
            string normalized = string.IsNullOrEmpty(value) ? "Default" : value;
            if (sortingLayerName == normalized) return;
            sortingLayerName = normalized;
            ApplySorting();
        }
    }

    public int SortingOrder
    {
        get
        {
            long value = (long)LayerBaseFor(layer) + order;
            return value > int.MaxValue ? int.MaxValue : (int)value;
        }
    }

    public static int LayerBaseFor(PMR.PMR_PanelLayer value)
    {
        switch (value)
        {
            case PMR.PMR_PanelLayer.Popup: return 100;
            case PMR.PMR_PanelLayer.TopMost: return 200;
            default: return 0;
        }
    }

    private void Awake() => CacheComponents();
    private void OnEnable() => ApplySorting();
    private void OnTransformParentChanged() => ApplySorting();

    private void OnValidate()
    {
        order = Mathf.Max(0, order);
        if (string.IsNullOrEmpty(sortingLayerName)) sortingLayerName = "Default";
        CacheComponents();

#if UNITY_EDITOR
        PMR_SortingEditorScheduler.Schedule(this);
#else
        ApplySorting();
#endif
    }

    private void CacheComponents()
    {
        canvas = GetComponent<Canvas>();
        spriteRenderer = canvas == null ? GetComponent<SpriteRenderer>() : null;
        isUiChild = canvas == null && spriteRenderer == null && GetComponent<RectTransform>() != null;
    }

    private void ApplySorting()
    {
        CacheComponents();

        if (canvas != null)
        {
            canvas.overrideSorting = true;
            canvas.sortingLayerName = SortingLayerName;
            canvas.sortingOrder = SortingOrder;
        }
        else if (spriteRenderer != null)
        {
            spriteRenderer.sortingLayerName = SortingLayerName;
            spriteRenderer.sortingOrder = SortingOrder;
        }
        else if (isUiChild && transform.parent != null)
        {
            SortChildren(transform.parent);
        }

        OnAnyChanged?.Invoke();
#if UNITY_EDITOR
        PMR_SortingEditorScheduler.MarkDirty();
#endif
    }

    /// <summary>按有效排序值稳定重排同一父节点下已配置排序组件的 UI 子物体。</summary>
    public static void SortChildren(Transform parent)
    {
        if (parent == null) return;

        var children = new List<ChildOrder>(parent.childCount);
        var sortableSlots = new List<int>();
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            PMR_Sorting sorting = child.GetComponent<PMR_Sorting>();
            bool sortable = sorting != null && sorting.isUiChild;
            if (sortable)
            {
                children.Add(new ChildOrder(child, sorting.SortingOrder, i));
                sortableSlots.Add(i);
            }
        }

        children.Sort((a, b) =>
        {
            int result = a.order.CompareTo(b.order);
            return result != 0 ? result : a.originalIndex.CompareTo(b.originalIndex);
        });

        for (int i = 0; i < children.Count; i++)
        {
            int targetSlot = sortableSlots[i];
            if (parent.GetChild(targetSlot) != children[i].transform)
                children[i].transform.SetSiblingIndex(targetSlot);
        }
    }

    [ContextMenu("强制刷新排序")]
    public void ForceApply()
    {
        CacheComponents();
        ApplySorting();
    }

    /// <summary>重新应用当前场景中所有 PMR_Sorting 的设置。</summary>
    public static void ApplyAll()
    {
#if UNITY_6000_6_OR_NEWER
        PMR_Sorting[] all = FindObjectsByType<PMR_Sorting>(FindObjectsInactive.Include);
#else
        PMR_Sorting[] all = FindObjectsOfType<PMR_Sorting>(true);
#endif
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null) all[i].ApplySorting();
    }

    public static bool s_EditorDirty;

    private struct ChildOrder
    {
        public readonly Transform transform;
        public readonly int order;
        public readonly int originalIndex;

        public ChildOrder(Transform transform, int order, int originalIndex)
        {
            this.transform = transform;
            this.order = order;
            this.originalIndex = originalIndex;
        }
    }

#if UNITY_EDITOR
    private static class PMR_SortingEditorScheduler
    {
        private static readonly HashSet<PMR_Sorting> pending = new HashSet<PMR_Sorting>();

        public static void Schedule(PMR_Sorting sorting)
        {
            if (sorting != null) pending.Add(sorting);
            UnityEditor.EditorApplication.delayCall -= Flush;
            UnityEditor.EditorApplication.delayCall += Flush;
        }

        public static void MarkDirty()
        {
            s_EditorDirty = true;
        }

        private static void Flush()
        {
            UnityEditor.EditorApplication.delayCall -= Flush;
            PMR_Sorting[] scheduled = new PMR_Sorting[pending.Count];
            pending.CopyTo(scheduled);
            pending.Clear();
            for (int i = 0; i < scheduled.Length; i++)
                if (scheduled[i] != null) scheduled[i].ApplySorting();
        }
    }
#endif
}
