using UnityEngine;
using PMR;

/// <summary>统一排序组件: Canvas/Sprite/UI 子对象通用, 业务层只需关心 Layer 和 Order</summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[AddComponentMenu("PMR_Framework/PMR Sorting")]
public class PMR_Sorting : MonoBehaviour
{
    /// <summary>排序值变更事件 (Editor 和 Runtime 均可用)</summary>
    public static event System.Action OnAnyChanged;

    [Header("排序")]
    [SerializeField] private PMR_PanelLayer layer = PMR_PanelLayer.Normal;
    [SerializeField] private int order = 0;

    [PMR_SortingLayer]
    [SerializeField] private string sortingLayerName = "Default";

    private Canvas _canvas;
    private SpriteRenderer _spriteRenderer;
    private bool _isUIChild;

    /// <summary>排序层 (Normal / Popup / TopMost), 决定所在渲染区间</summary>
    public PMR_PanelLayer Layer
    {
        get => layer;
        set { layer = value; ApplySorting();
#if UNITY_EDITOR
            RepaintToolWindow();
#endif
        }
    }

    /// <summary>层内排序值, 越大越靠前(渲染在上层)</summary>
    public int Order
    {
        get => order;
        set { order = Mathf.Max(0, value); ApplySorting();
#if UNITY_EDITOR
            RepaintToolWindow();
#endif
        }
    }

    /// <summary>Unity Sorting Layer 名称 (内部用, Canvas/Sprite 跨类型排序)</summary>
    public string SortingLayerName
    {
        get => sortingLayerName;
        set
        {
            sortingLayerName = value ?? "Default";
            ApplySorting();
#if UNITY_EDITOR
            RepaintToolWindow();
#endif
        }
    }

    /// <summary>最终 sortingOrder = LayerBase + Order</summary>
    public int SortingOrder => LayerBase + order;

    public static int LayerBaseFor(PMR_PanelLayer lyr) => lyr switch
    {
        PMR_PanelLayer.Popup   => 100,
        PMR_PanelLayer.TopMost => 200,
        _                       => 0,
    };

    private int LayerBase => LayerBaseFor(layer);

    private void Awake() => CacheComponents();
    private void OnEnable() => ApplySorting();
    private void OnValidate()
    {
        order = Mathf.Max(0, order);
        CacheComponents();
#if UNITY_EDITOR
        // SetAsLastSibling 不能在 OnValidate 中调用, 延迟到下一帧
        if (!Application.isPlaying)
        {
            var self = this;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (self != null) self.ApplySorting();
            };
        }
        else
            ApplySorting();
        RepaintToolWindow();
#else
        ApplySorting();
#endif
    }


    private void CacheComponents()
    {
        _canvas = GetComponent<Canvas>();
        if (_canvas == null)
            _spriteRenderer = GetComponent<SpriteRenderer>();

        _isUIChild = _canvas == null && _spriteRenderer == null && GetComponent<RectTransform>() != null;
    }

    private void ApplySorting()
    {
        int orderVal = SortingOrder;

        if (_canvas != null)
        {
            _canvas.overrideSorting = true;
            _canvas.sortingOrder = orderVal;
            _canvas.sortingLayerName = sortingLayerName;
        }
        else if (_spriteRenderer != null)
        {
            _spriteRenderer.sortingLayerName = sortingLayerName;
            _spriteRenderer.sortingOrder = orderVal;
        }
        else if (_isUIChild && transform.parent != null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                var self = this;
                UnityEditor.EditorApplication.delayCall += () =>
                {
                    if (self != null)
                        SortSiblingsByOrder(self.transform.parent, self.SortingOrder);
                };
                OnAnyChanged?.Invoke();
                return;
            }
#endif
            SortSiblingsByOrder(transform.parent, orderVal);
        }

        OnAnyChanged?.Invoke();
    }

    /// <summary>将同父级下所有 PMR_Sorting 按排序值重整 sibling 顺序</summary>
    private static void SortSiblingsByOrder(Transform parent, int myOrder)
    {
        // 收集同父下的 PMR_Sorting
        int childCount = parent.childCount;
        var list = new System.Collections.Generic.List<(Transform t, int order)>();
        for (int i = 0; i < childCount; i++)
        {
            var child = parent.GetChild(i);
            var s = child.GetComponent<PMR_Sorting>();
            if (s != null && s._isUIChild)
                list.Add((child, s.SortingOrder));
        }

        // 按排序值升序排列 (低在前先渲染, 高在后覆盖)
        list.Sort((a, b) => a.order.CompareTo(b.order));

        // 重设 sibling index (优先保持非 PMR_Sorting 的 sibling 不动)
        for (int i = 0; i < list.Count; i++)
            list[i].t.SetAsLastSibling();
    }

    [ContextMenu("强制刷新排序")]
    public void ForceApply()
    {
        CacheComponents();
        ApplySorting();
    }

    public static bool s_EditorDirty;

#if UNITY_EDITOR
    private static void RepaintToolWindow()
    {
        s_EditorDirty = true;
        UnityEditor.EditorApplication.update -= OnceRepaint;
        UnityEditor.EditorApplication.update += OnceRepaint;
    }

    private static void OnceRepaint()
    {
        UnityEditor.EditorApplication.update -= OnceRepaint;
        foreach (var win in Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>())
            if (win != null && win.GetType().Name == "PMR_UISortingTool")
                win.Repaint();
    }
#endif
}
