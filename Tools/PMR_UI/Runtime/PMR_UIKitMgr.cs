using System;
using System.Collections;
using System.Collections.Generic;
using PMR;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>UIKit 管理器: 多层级面板管理、模态遮罩、过渡动画</summary>
public class PMR_UIKitMgr : PMR_BaseSystem
{
    [Header("对象池")]
    [SerializeField] private int panelPoolMaxSize = 5;

    private PMR_Panel panelDatabase;

    // Canvas 分层: 每个层级一个 Canvas
    private Canvas normalCanvas;
    private Canvas popupCanvas;
    private Canvas topMostCanvas;

    // 已注册面板
    private readonly Dictionary<string, PMR_PanelEntry> registeredPanels = new Dictionary<string, PMR_PanelEntry>();
    private readonly Dictionary<string, string> nameToId = new Dictionary<string, string>();

    // 运行时实例
    private readonly Dictionary<string, PMR_BasePanel> activePanels = new Dictionary<string, PMR_BasePanel>();
    private readonly Dictionary<PMR_PanelLayer, Stack<PMR_BasePanel>> panelStack = new Dictionary<PMR_PanelLayer, Stack<PMR_BasePanel>>();

    // 面板对象池: panelId -> LRU 缓存(按闲置时间淘汰)
    private readonly Dictionary<string, PMR_LRUCache<PMR_BasePanel, bool>> panelPool = new Dictionary<string, PMR_LRUCache<PMR_BasePanel, bool>>();

    public PMR_Panel PanelDatabase => panelDatabase;
    public int RegisteredCount => registeredPanels.Count;
    public int ActiveCount => activePanels.Count;

    private static PMR_Inventory Inventory => PMR_Framework.Instance?.Setting?.inventory;

    protected override void OnInitSystem()
    {
        var inv = Inventory;
        if (inv == null)
        {
            Debug.LogWarning("[PMR_UIKit] Inventory 未配置, 跳过初始化。");
            return;
        }

        panelDatabase = inv.panelDatabase;
        if (inv.dontDestroyOnLoad)
            DontDestroyOnLoad(gameObject);

        for (int i = 0; i <= (int)PMR_PanelLayer.TopMost; i++)
            panelStack[(PMR_PanelLayer)i] = new Stack<PMR_BasePanel>();

        CreateLayerCanvases();
        RebuildRegistry();
    }

    protected override void OnDisposeSystem()
    {
        CloseAllPanels();
        ClearPanelPool();
        registeredPanels.Clear();
        nameToId.Clear();
    }

    #region Layer Canvases

    private void CreateLayerCanvases()
    {
        normalCanvas = GetOrCreateLayerCanvas("PMR_UIKit_Normal", 0);
        popupCanvas = GetOrCreateLayerCanvas("PMR_UIKit_Popup", 100);
        topMostCanvas = GetOrCreateLayerCanvas("PMR_UIKit_TopMost", 200);
    }

    private Canvas GetOrCreateLayerCanvas(string name, int sortOrder)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform);
        var canvas = go.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = sortOrder;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        go.AddComponent<GraphicRaycaster>();
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return canvas;
    }

    private Canvas GetLayerCanvas(PMR_PanelLayer layer)
    {
        return layer switch
        {
            PMR_PanelLayer.Popup => popupCanvas,
            PMR_PanelLayer.TopMost => topMostCanvas,
            _ => normalCanvas,
        };
    }

    #endregion

    #region Registry

    private void RebuildRegistry()
    {
        registeredPanels.Clear();
        nameToId.Clear();
        if (panelDatabase == null) return;

        var panels = panelDatabase.Panels;
        for (int i = 0; i < panels.Count; i++)
        {
            var p = panels[i];
            if (p == null || string.IsNullOrWhiteSpace(p.PanelId)) continue;
            registeredPanels[p.PanelId] = p;
            if (!string.IsNullOrWhiteSpace(p.PanelName))
                nameToId[p.PanelName] = p.PanelId;
            if (p.Prefab != null)
                nameToId[p.Prefab.name] = p.PanelId;
        }
    }

    private bool TryResolveId(string panelName, out string panelId)
    {
        panelId = null;
        if (string.IsNullOrWhiteSpace(panelName)) return false;

        if (registeredPanels.ContainsKey(panelName))
        {
            panelId = panelName;
            return true;
        }
        return nameToId.TryGetValue(panelName, out panelId);
    }

    #endregion

    #region Open / Close

    /// <summary>打开面板</summary>
    public PMR_BasePanel OpenPanel(string panelName, object userData = null, bool animate = false)
    {
        if (!TryResolveId(panelName, out string panelId) || !registeredPanels.TryGetValue(panelId, out var entry))
        {
            Debug.LogWarning($"[PMR_UIKit] 面板 '{panelName}' 未注册。");
            return null;
        }

        if (activePanels.TryGetValue(panelId, out var exist) && exist != null)
        {
            exist.InternalShow();
            HandleModal(exist, open: true);
            return exist;
        }

        // 尝试从对象池获取
        PMR_BasePanel panel = GetFromPool(panelId);
        if (panel != null)
        {
            panel.transform.SetParent(GetLayerCanvas(entry.Layer).transform, false);
            panel.OnPoolReuse();
            panel.InternalOpen(userData);
        }
        else
        {
            var go = Instantiate(entry.Prefab, GetLayerCanvas(entry.Layer).transform, false);
            panel = go.GetComponent<PMR_BasePanel>();
            if (panel == null)
            {
                Destroy(go);
                Debug.LogError($"[PMR_UIKit] 预制体 '{panelId}' 缺少 PMR_BasePanel 组件。");
                return null;
            }
            panel.SetPanelId(panelId);
            panel.OnInit();
            panel.InternalOpen(userData);
        }

        activePanels[panelId] = panel;
        panelStack[panel.Layer].Push(panel);
        HandleModal(panel, open: true);

        if (animate)
        {
            var uiPanel = panel.GetComponent<PMR_UIPanel>();
            float dur = uiPanel != null && uiPanel.EnableFade ? uiPanel.FadeInDuration : 0.25f;
            AnimationCurve curve = uiPanel != null ? uiPanel.FadeInCurve : null;
            StartCoroutine(FadeIn(panel, dur, curve));
        }

        return panel;
    }

    /// <summary>关闭面板</summary>
    public void ClosePanel(string panelName, bool animate = false)
    {
        if (!TryResolveId(panelName, out string panelId)) return;
        if (!activePanels.TryGetValue(panelId, out var panel)) return;

        if (animate)
        {
            var uiPanel = panel.GetComponent<PMR_UIPanel>();
            float dur = uiPanel != null && uiPanel.EnableFade ? uiPanel.FadeOutDuration : 0.25f;
            AnimationCurve curve = uiPanel != null ? uiPanel.FadeOutCurve : null;
            StartCoroutine(FadeOutAndClose(panel, dur, curve));
        }
        else
        {
            DoClose(panel);
        }
    }

    /// <summary>关闭全部面板</summary>
    public void CloseAllPanels()
    {
        var ids = new List<string>(activePanels.Keys);
        for (int i = ids.Count - 1; i >= 0; i--)
            ClosePanel(ids[i]);
    }

    /// <summary>获取面板实例</summary>
    public PMR_BasePanel GetPanel(string panelName)
    {
        TryResolveId(panelName, out string id);
        activePanels.TryGetValue(id, out var panel);
        return panel;
    }

    /// <summary>面板是否打开</summary>
    public bool IsPanelOpen(string panelName)
    {
        TryResolveId(panelName, out string id);
        return activePanels.ContainsKey(id) && activePanels[id] != null && activePanels[id].IsOpen;
    }

    /// <summary>获取层级栈顶面板</summary>
    public PMR_BasePanel GetTopPanel(PMR_PanelLayer layer)
    {
        var stack = panelStack[layer];
        return stack.Count > 0 ? stack.Peek() : null;
    }

    private void DoClose(PMR_BasePanel panel)
    {
        var panelId = panel.PanelId;
        var entry = registeredPanels.TryGetValue(panelId, out var e) ? e : null;
        var layer = panel.Layer;

        // 关闭子面板（TopMost 关闭关联的 Popup 等）
        CloseChildrenOf(panel);

        HandleModal(panel, open: false);
        panel.InternalClose();

        // 清理栈
        var stack = panelStack[layer];
        if (stack.Count > 0 && stack.Peek() == panel)
            stack.Pop();

        activePanels.Remove(panelId);

        if (entry != null && entry.KeepInstanceOnHide)
        {
            panel.gameObject.SetActive(false);
        }
        else
        {
            ReturnToPool(panelId, panel);
        }
    }

    private void CloseChildrenOf(PMR_BasePanel panel)
    {
        // 关闭所有在 topMost 栈上比当前面板更后的面板
        var topStack = panelStack[PMR_PanelLayer.TopMost];
        var toClose = new List<PMR_BasePanel>();
        foreach (var p in topStack)
        {
            if (p == panel) break;
            toClose.Add(p);
        }
        for (int i = toClose.Count - 1; i >= 0; i--)
            DoClose(toClose[i]);
    }

    #endregion

    #region Object Pool

    private PMR_BasePanel GetFromPool(string panelId)
    {
        if (!panelPool.TryGetValue(panelId, out var cache) || cache.Count == 0)
            return null;

        // 从 LRU 中取任意一个空闲面板
        var panel = cache.TakeAnyKey();
        if (panel != null)
        {
            cache.Remove(panel);
            panel.gameObject.SetActive(true);
        }
        return panel;
    }

    private void ReturnToPool(string panelId, PMR_BasePanel panel)
    {
        if (panel == null) return;

        panel.gameObject.SetActive(false);

        if (!panelPool.TryGetValue(panelId, out var cache))
        {
            cache = new PMR_LRUCache<PMR_BasePanel, bool>(panelPoolMaxSize);
            panelPool[panelId] = cache;
        }

        // LRU: 满时自动淘汰最久未使用的面板
        var evicted = cache.PutAndGetEvicted(panel, true);
        if (evicted != null && evicted.gameObject != null)
            Destroy(evicted.gameObject);
    }

    /// <summary>清理面板对象池</summary>
    public void ClearPanelPool()
    {
        foreach (var kv in panelPool)
        {
            var cache = kv.Value;
            while (cache.Count > 0)
            {
                var panel = cache.TakeAnyKey();
                if (panel != null)
                {
                    cache.Remove(panel);
                    if (panel.gameObject != null) Destroy(panel.gameObject);
                }
            }
        }
        panelPool.Clear();
    }

    /// <summary>获取指定面板的对象池数量</summary>
    public int GetPoolCount(string panelId)
    {
        return panelPool.TryGetValue(panelId, out var c) ? c.Count : 0;
    }

    #endregion

    #region Modal

    private void HandleModal(PMR_BasePanel panel, bool open)
    {
        if (!panel.IsModal) return;

        if (open)
        {
            PMR_UIKitModalMask.Show(panel, GetLayerCanvas(panel.Layer).transform);
        }
        else
        {
            // 检查是否还有同级模态面板打开
            bool hasOtherModal = false;
            foreach (var kv in activePanels)
            {
                if (kv.Value != panel && kv.Value.IsOpen && kv.Value.IsModal && kv.Value.Layer == panel.Layer)
                {
                    hasOtherModal = true;
                    break;
                }
            }
            if (!hasOtherModal)
                PMR_UIKitModalMask.HideCurrent(panel);
        }
    }

    #endregion

    #region Transition

    private IEnumerator FadeIn(PMR_BasePanel panel, float duration, AnimationCurve curve)
    {
        var cg = panel.CanvasGroup;
        cg.alpha = 0f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            float t = curve != null && curve.keys.Length > 0 ? curve.Evaluate(progress) : progress;
            cg.alpha = Mathf.Lerp(0f, 1f, t);
            yield return null;
        }
        cg.alpha = 1f;
    }

    private IEnumerator FadeOutAndClose(PMR_BasePanel panel, float duration, AnimationCurve curve)
    {
        var cg = panel.CanvasGroup;
        cg.interactable = false;
        cg.blocksRaycasts = false;
        float startAlpha = cg.alpha;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            float t = curve != null && curve.keys.Length > 0 ? curve.Evaluate(progress) : progress;
            cg.alpha = Mathf.Lerp(startAlpha, 0f, t);
            yield return null;
        }
        DoClose(panel);
    }

    #endregion
}
