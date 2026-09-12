using System;
using System.Collections;
using System.Collections.Generic;
using PMR;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class PMR_UISystem : PMR_BaseSystem
{
    [SerializeField] private PMR_Panel panelDatabase;
    [SerializeField] private bool createCanvasIfMissing = true;

    private readonly Dictionary<string, PMR_PanelEntry> registeredPanels = new Dictionary<string, PMR_PanelEntry>();
    private readonly Dictionary<string, string> registeredPanelNames = new Dictionary<string, string>();
    private readonly Dictionary<string, PMR_BasePanel> activePanels = new Dictionary<string, PMR_BasePanel>();
    private readonly List<PMR_BasePanel> fullscreenStack = new List<PMR_BasePanel>();
    private readonly List<PMR_BasePanel> popupStack = new List<PMR_BasePanel>();
    private readonly List<PMR_BasePanel> floatingStack = new List<PMR_BasePanel>();
    private readonly Dictionary<string, Coroutine> fadeRoutines = new Dictionary<string, Coroutine>();
    private readonly Dictionary<string, int> fadeTokens = new Dictionary<string, int>();

    /// <summary>独立 Overlay Canvas，不受场景 Canvas 缩放影响</summary>
    private Canvas overlayCanvas;

    /// <summary>框架主 Canvas 引用</summary>
    private Canvas mainCanvas;

    /// <summary>挂载在 Overlay Canvas 上的面板 ID 集合</summary>
    private readonly HashSet<string> overlayPanelIds = new HashSet<string>();

    public PMR_Panel PanelDatabase => panelDatabase;
    public int RegisteredPanelCount => registeredPanels.Count;
    public int RegisteredCount => registeredPanels.Count;

    protected override void OnInitSystem()
    {
        if (panelDatabase == null)
        {
            Debug.LogWarning("[PMR_UISystem] Panel database is missing, initialization skipped.");
            return;
        }

        RebuildRegistry();
    }

    protected override void OnDisposeSystem()
    {
        foreach (var kv in fadeRoutines)
        {
            if (kv.Value != null)
                StopCoroutine(kv.Value);
        }
        fadeRoutines.Clear();
        fadeTokens.Clear();

        var panelsToDispose = new List<PMR_BasePanel>(activePanels.Values);
        foreach (PMR_BasePanel panel in panelsToDispose)
        {
            if (panel != null)
            {
                panel.InternalClose();
                Destroy(panel.gameObject);
            }
        }
        activePanels.Clear();
        fullscreenStack.Clear();
        popupStack.Clear();
        floatingStack.Clear();
        overlayPanelIds.Clear();

        if (overlayCanvas != null)
            Destroy(overlayCanvas.gameObject);
        overlayCanvas = null;

        registeredPanels.Clear();
        registeredPanelNames.Clear();
    }

    public void SetPanelDatabase(PMR_Panel database)
    {
        panelDatabase = database;
        RebuildRegistry();
    }

    public void RegisterPanel(PMR_PanelEntry panel)
    {
        if (panel == null || string.IsNullOrWhiteSpace(panel.PanelId))
        {
            Debug.LogWarning("[PMR_UISystem] 注册面板失败：面板 ID 为空。");
            return;
        }

        registeredPanels[panel.PanelId] = panel;
        RegisterPanelName(panel.PanelName, panel.PanelId);
        if (panel.Prefab != null)
        {
            RegisterPanelName(panel.Prefab.name, panel.PanelId);
        }
    }

    public List<string> GetRegisteredPanelIds()
    {
        return new List<string>(registeredPanels.Keys);
    }

    public bool TryGetRegisteredPanel(string panelName, out PMR_PanelEntry panel)
    {
        return TryResolvePanel(panelName, out _, out panel);
    }

    public bool ShowPanel(string panelName, Action onComplete = null)
    {
        return ShowPanelCore(panelName, null, null, true, onComplete);
    }

    public bool ShowPanel(string panelName, string sceneName, Action onComplete = null)
    {
        return ShowPanelCore(panelName, sceneName, null, true, onComplete);
    }

    public bool ShowPanel(string panelName, float fadeDuration)
    {
        return ShowPanel(panelName, fadeDuration, null);
    }

    public bool ShowPanel(string panelName, float fadeDuration, AnimationCurve fadeCurve)
    {
        return ShowPanelCore(panelName, null, null, true, Mathf.Max(0f, fadeDuration), fadeCurve, null);
    }

    private bool ShowPanelCore(string panelName, string sceneName, object userData, bool animate, Action onComplete)
    {
        return ShowPanelCore(panelName, sceneName, userData, animate, null, null, onComplete);
    }

    private bool ShowPanelCore(string panelName, string sceneName, object userData, bool animate, float? durationOverride, AnimationCurve curveOverride, Action onComplete)
    {
        if (!TryResolvePanel(panelName, out string panelId, out _))
        {
            Debug.LogWarning($"[PMR_UISystem] 显示面板失败：面板 '{panelName}' 未注册。");
            return false;
        }

        StopFade(panelId);
        if (!ShowPanelInternal(panelId, sceneName, userData, out GameObject instance, out _))
        {
            return false;
        }

        PMR_BasePanel basePanel = instance.GetComponent<PMR_BasePanel>();
        if (basePanel == null)
        {
            Debug.LogError($"[PMR_UISystem] 预制体 '{panelId}' 必须包含 PMR_BasePanel。", instance);
            Destroy(instance);
            activePanels.Remove(panelId);
            return false;
        }

        if ((animate && basePanel.EnableFade) || durationOverride.HasValue)
        {
            CanvasGroup canvasGroup = basePanel.CanvasGroup;
            PMR_UIFadeUtility.SetHidden(canvasGroup);
            float duration = durationOverride ?? basePanel.FadeInDuration;
            AnimationCurve curve = curveOverride ?? basePanel.FadeInCurve;
            StartFade(panelId, canvasGroup, 1f, duration, curve, () =>
            {
                PMR_UIFadeUtility.SetVisible(canvasGroup);
                onComplete?.Invoke();
            });
        }
        else
        {
            CanvasGroup canvasGroup = basePanel.CanvasGroup;
            if (canvasGroup != null)
                PMR_UIFadeUtility.SetVisible(canvasGroup);
            onComplete?.Invoke();
        }

        return true;
    }

    public bool HidePanel(string panelName, Action onComplete = null)
    {
        return HidePanelCore(panelName, true, null, null, onComplete);
    }

    public bool HidePanel(string panelName, float fadeDuration)
    {
        return HidePanel(panelName, fadeDuration, null);
    }

    public bool HidePanel(string panelName, float fadeDuration, AnimationCurve fadeCurve)
    {
        return HidePanelCore(panelName, true, Mathf.Max(0f, fadeDuration), fadeCurve, null);
    }

    private bool HidePanelCore(string panelName, bool animate, float? durationOverride, AnimationCurve curveOverride, Action onComplete)
    {
        if (!TryResolvePanel(panelName, out string panelId, out _))
        {
            return false;
        }

        if (!activePanels.TryGetValue(panelId, out PMR_BasePanel panel) || panel == null)
        {
            activePanels.Remove(panelId);
            return false;
        }

        StopFade(panelId);

        PMR_BasePanel basePanel = panel;
        if (basePanel == null)
            return false;

        if ((animate && basePanel.EnableFade) || durationOverride.HasValue)
        {
            CanvasGroup canvasGroup = basePanel.CanvasGroup;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            bool keepInstance = registeredPanels.TryGetValue(panelId, out PMR_PanelEntry entry) && entry.KeepInstanceOnHide;

            float duration = durationOverride ?? basePanel.FadeOutDuration;
            AnimationCurve curve = curveOverride ?? basePanel.FadeOutCurve;
            StartFade(panelId, canvasGroup, 0f, duration, curve, () =>
            {
                HidePanelInternal(panelId);
                // 仅对保留实例恢复交互, 不重置 alpha(已 inactive, 下次 ShowPanel 会处理)
                if (keepInstance && canvasGroup != null)
                {
                    canvasGroup.interactable = true;
                    canvasGroup.blocksRaycasts = true;
                }
                onComplete?.Invoke();
            });
        }
        else
        {
            HidePanelInternal(panelId);
            onComplete?.Invoke();
        }

        return true;
    }

    public bool ShowPanelWithFade(string panelName, Action onComplete = null)
    {
        return ShowPanel(panelName, onComplete);
    }

    public bool HidePanelWithFade(string panelName, Action onComplete = null)
    {
        return HidePanel(panelName, onComplete);
    }

    /// <summary>统一的 BasePanel 运行时入口。</summary>
    public PMR_BasePanel OpenPanel(string panelName, object userData = null, bool animate = false)
    {
        if (!ShowPanelCore(panelName, null, userData, animate, null))
            return null;

        return GetPanelInstance(panelName)?.GetComponent<PMR_BasePanel>();
    }

    // Short names are the primary instance API; the *Panel methods remain for compatibility.
    public PMR_BasePanel Open(string panelName, object userData = null, bool animate = true)
    {
        return OpenPanel(panelName, userData, animate);
    }

    public PMR_BasePanel Open(string panelName, float fadeDuration)
    {
        return Open(panelName, fadeDuration, null);
    }

    public PMR_BasePanel Open(string panelName, float fadeDuration, AnimationCurve fadeCurve)
    {
        if (!ShowPanelCore(panelName, null, null, true, Mathf.Max(0f, fadeDuration), fadeCurve, null))
            return null;

        return GetPanel(panelName);
    }

    public void ClosePanel(string panelName, bool animate = false)
    {
        if (animate)
        {
            HidePanel(panelName);
            return;
        }

        if (TryResolvePanel(panelName, out string panelId, out _))
        {
            StopFade(panelId);
            HidePanelInternal(panelId);
        }
    }

    public void Close(string panelName, bool animate = true)
    {
        ClosePanel(panelName, animate);
    }

    public void Close(string panelName, float fadeDuration)
    {
        Close(panelName, fadeDuration, null);
    }

    public void Close(string panelName, float fadeDuration, AnimationCurve fadeCurve)
    {
        HidePanelCore(panelName, true, Mathf.Max(0f, fadeDuration), fadeCurve, null);
    }

    public PMR_BasePanel GetPanel(string panelName)
    {
        return GetPanelInstance(panelName)?.GetComponent<PMR_BasePanel>();
    }

    public PMR_BasePanel Get(string panelName) => GetPanel(panelName);

    public bool IsPanelOpen(string panelName) => IsPanelVisible(panelName);

    public bool IsOpen(string panelName) => IsPanelOpen(panelName);

    public int ActiveCount => activePanels.Count;

    #region Internal

    private bool ShowPanelInternal(string panelId, string sceneName, object userData, out GameObject instance, out PMR_PanelEntry panel)
    {
        instance = null;
        panel = null;

        if (!registeredPanels.TryGetValue(panelId, out panel))
        {
            Debug.LogWarning($"[PMR_UISystem] 显示面板失败：面板 '{panelId}' 未注册。");
            return false;
        }

        if (panel.Prefab == null)
        {
            Debug.LogWarning($"[PMR_UISystem] 显示面板失败：面板 '{panelId}' 没有绑定预制体。");
            return false;
        }

        RectTransform root = ResolveRoot(sceneName);
        if (root == null)
        {
            Debug.LogWarning($"[PMR_UISystem] 显示面板失败：当前场景没有可用的 Canvas。");
            return false;
        }

        if (activePanels.TryGetValue(panelId, out PMR_BasePanel existing) && existing != null)
        {
            existing.InternalShow();
            // 重置 CanvasGroup（KeepInstanceOnHide 复用时上次 Fade 可能改了 alpha）
            var existingCg = existing.CanvasGroup;
            if (existingCg != null)
                PMR_UIFadeUtility.SetVisible(existingCg);
            EnterStack(existing, userData);
            instance = existing.gameObject;
            return true;
        }

        instance = Instantiate(panel.Prefab, root, false);
        instance.name = panel.Prefab.name;
        PMR_BasePanel basePanel = instance.GetComponent<PMR_BasePanel>();
        if (basePanel == null)
        {
            Destroy(instance);
            Debug.LogError($"[PMR_UISystem] 预制体 '{panelId}' 必须包含 PMR_BasePanel。", instance);
            return false;
        }

        basePanel.SetPanelId(panelId);
        basePanel.SetCategory(panel.Category);
        basePanel.OnInit();
        basePanel.InternalOpen(userData);
        EnterStack(basePanel, userData);
        activePanels[panelId] = basePanel;

        return true;
    }

    private bool HidePanelInternal(string panelId)
    {
        if (!activePanels.TryGetValue(panelId, out PMR_BasePanel panel) || panel == null)
            return false;

        LeaveStack(panel);
        GameObject instance = panel.gameObject;

        bool isOverlayPanel = overlayPanelIds.Contains(panelId);

        if (registeredPanels.TryGetValue(panelId, out PMR_PanelEntry entry) && entry.KeepInstanceOnHide)
        {
            panel.InternalHide();
            // 保持实例，仅隐藏；但需处理 overlay raycaster 清理
        }
        else
        {
            panel.InternalClose();
            activePanels.Remove(panelId);
            if (isOverlayPanel)
                overlayPanelIds.Remove(panelId);
            Destroy(instance);
        }

        // overlay 面板关闭后，无活跃 overlay 面板时禁用 raycaster
        if (isOverlayPanel)
        {
            DisableOverlayRaycasterIfEmpty();
        }

        return true;
    }

    /// <summary>overlay 无活跃子面板时禁用 GraphicRaycaster</summary>
    private void DisableOverlayRaycasterIfEmpty()
    {
        if (overlayCanvas == null) return;

        bool hasActiveOverlayPanel = false;
        foreach (var panelId in overlayPanelIds)
        {
            if (activePanels.TryGetValue(panelId, out PMR_BasePanel p) && p != null && p.gameObject.activeSelf)
            {
                hasActiveOverlayPanel = true;
                break;
            }
        }

        if (!hasActiveOverlayPanel)
        {
            var raycaster = overlayCanvas.GetComponent<GraphicRaycaster>();
            if (raycaster != null)
                raycaster.enabled = false;
        }
    }

    private void StartFade(string panelId, CanvasGroup canvasGroup, float targetAlpha, float duration, AnimationCurve curve, Action onComplete)
    {
        int token = NextFadeToken(panelId);
        fadeRoutines[panelId] = StartCoroutine(RunFade(panelId, token, canvasGroup, targetAlpha, duration, curve, onComplete));
    }

    private IEnumerator RunFade(string panelId, int token, CanvasGroup canvasGroup, float targetAlpha, float duration, AnimationCurve curve, Action onComplete)
    {
        yield return PMR_UIFadeUtility.Fade(canvasGroup, targetAlpha, duration, curve);

        if (!fadeTokens.TryGetValue(panelId, out int currentToken) || currentToken != token)
        {
            yield break;
        }

        fadeRoutines.Remove(panelId);
        onComplete?.Invoke();
    }

    private void StopFade(string panelId)
    {
        if (fadeRoutines.TryGetValue(panelId, out Coroutine routine) && routine != null)
        {
            StopCoroutine(routine);
        }

        fadeRoutines.Remove(panelId);
        NextFadeToken(panelId);
    }

    private int NextFadeToken(string panelId)
    {
        fadeTokens.TryGetValue(panelId, out int token);
        token++;
        fadeTokens[panelId] = token;
        return token;
    }

    private void EnterStack(PMR_BasePanel panel, object userData)
    {
        if (panel == null)
            return;

        panel.Refresh(userData);
        PushStack(panel);
    }

    private void PushStack(PMR_BasePanel panel)
    {
        List<PMR_BasePanel> stack = StackFor(panel.Category);
        PruneStack(stack);

        if (panel.Category == PMR_PanelCategory.Fullscreen)
        {
            PMR_BasePanel previous = TopOf(stack);
            if (previous != null && previous != panel && previous.IsVisible)
                previous.InternalHide();
        }

        stack.Remove(panel);
        stack.Add(panel);
        ApplyStackHierarchy();
    }

    private void LeaveStack(PMR_BasePanel panel)
    {
        if (panel == null)
            return;

        List<PMR_BasePanel> stack = StackFor(panel.Category);
        PruneStack(stack);
        bool wasTop = TopOf(stack) == panel;
        stack.Remove(panel);

        if (wasTop && panel.Category == PMR_PanelCategory.Fullscreen)
        {
            PMR_BasePanel previous = TopOf(stack);
            if (previous != null)
                previous.InternalShow();
        }

        ApplyStackHierarchy();
    }

    private void ApplyStackHierarchy()
    {
        PruneStack(fullscreenStack);
        PruneStack(popupStack);
        PruneStack(floatingStack);

        var byParent = new Dictionary<Transform, List<Transform>>();
        AppendHierarchy(byParent, fullscreenStack);
        AppendHierarchy(byParent, popupStack);
        AppendHierarchy(byParent, floatingStack);

        foreach (List<Transform> siblings in byParent.Values)
        {
            for (int i = 0; i < siblings.Count; i++)
                siblings[i].SetAsLastSibling();
        }
    }

    private static void AppendHierarchy(Dictionary<Transform, List<Transform>> byParent, List<PMR_BasePanel> stack)
    {
        for (int i = 0; i < stack.Count; i++)
        {
            PMR_BasePanel panel = stack[i];
            if (panel == null)
                continue;

            Transform parent = panel.transform.parent;
            if (parent == null)
                continue;

            if (!byParent.TryGetValue(parent, out List<Transform> siblings))
            {
                siblings = new List<Transform>();
                byParent.Add(parent, siblings);
            }

            siblings.Add(panel.transform);
        }
    }

    private List<PMR_BasePanel> StackFor(PMR_PanelCategory category)
    {
        switch (category)
        {
            case PMR_PanelCategory.Popup:
                return popupStack;
            case PMR_PanelCategory.Floating:
                return floatingStack;
            default:
                return fullscreenStack;
        }
    }

    private static PMR_BasePanel TopOf(List<PMR_BasePanel> stack)
    {
        for (int i = stack.Count - 1; i >= 0; i--)
        {
            if (stack[i] != null)
                return stack[i];
            stack.RemoveAt(i);
        }

        return null;
    }

    private static void PruneStack(List<PMR_BasePanel> stack)
    {
        for (int i = stack.Count - 1; i >= 0; i--)
        {
            if (stack[i] == null)
                stack.RemoveAt(i);
        }
    }

    #endregion

    #region Public

    public void HideAllPanels()
    {
        fullscreenStack.Clear();
        popupStack.Clear();
        floatingStack.Clear();
        List<string> panelIds = new List<string>(activePanels.Keys);
        for (int i = 0; i < panelIds.Count; i++)
        {
            HidePanel(panelIds[i]);
        }
    }

    public bool IsPanelVisible(string panelName)
    {
        if (!TryResolvePanel(panelName, out string panelId, out _))
        {
            return false;
        }

        return activePanels.TryGetValue(panelId, out PMR_BasePanel instance) && instance != null && instance.gameObject.activeSelf;
    }

    public GameObject GetPanelInstance(string panelName)
    {
        if (!TryResolvePanel(panelName, out string panelId, out _))
        {
            return null;
        }

        if (activePanels.TryGetValue(panelId, out PMR_BasePanel instance) && instance != null)
            return instance.gameObject;

        // 清理已销毁的失效引用
        activePanels.Remove(panelId);
        overlayPanelIds.Remove(panelId);
        return null;
    }

    /// <summary>获取或创建独立 Overlay Canvas(ScreenSpaceOverlay)，用于弹窗面板，不受场景Canvas缩放影响</summary>
    public Canvas GetOrCreateOverlayCanvas()
    {
        // 已被外部销毁则重建
        if (overlayCanvas == null)
            overlayCanvas = null;

        if (overlayCanvas != null)
            return overlayCanvas;

        GameObject go = new GameObject("PMR_OverlayCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        MoveToActiveScene(go);

        overlayCanvas = go.GetComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.sortingOrder = 100;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // 初始关闭 raycaster，由 ShowPanelOverlay 按需启用
        go.GetComponent<GraphicRaycaster>().enabled = false;

        return overlayCanvas;
    }

    /// <summary>在独立 Overlay Canvas 上显示面板</summary>
    public bool ShowPanelOverlay(string panelName, Action onComplete = null)
    {
        if (!TryResolvePanel(panelName, out string panelId, out PMR_PanelEntry panel))
        {
            Debug.LogWarning($"[PMR_UISystem] ShowPanelOverlay失败：面板 '{panelName}' 未注册。");
            return false;
        }

        if (panel.Prefab == null)
        {
            Debug.LogWarning($"[PMR_UISystem] ShowPanelOverlay失败：面板 '{panelId}' 没有绑定预制体。");
            return false;
        }

        StopFade(panelId);

        // 清理 activePanels 中已被外部销毁的失效引用
        if (activePanels.TryGetValue(panelId, out PMR_BasePanel staleExisting) && staleExisting == null)
        {
            activePanels.Remove(panelId);
            overlayPanelIds.Remove(panelId);
        }

        if (activePanels.TryGetValue(panelId, out PMR_BasePanel existing) && existing != null)
        {
            existing.InternalShow();
            var existingCg = existing.CanvasGroup;
            if (existingCg != null)
                PMR_UIFadeUtility.SetVisible(existingCg);
            EnterStack(existing, null);
            overlayCanvas.GetComponent<GraphicRaycaster>().enabled = true;
            overlayPanelIds.Add(panelId);
            onComplete?.Invoke();
            return true;
        }

        Canvas canvas = GetOrCreateOverlayCanvas();
        RectTransform root = canvas.transform as RectTransform;

        GameObject instance = Instantiate(panel.Prefab, root, false);
        instance.name = panel.Prefab.name;
        PMR_BasePanel basePanel = instance.GetComponent<PMR_BasePanel>();
        if (basePanel == null)
        {
            Destroy(instance);
            Debug.LogError($"[PMR_UISystem] 预制体 '{panelId}' 必须包含 PMR_BasePanel。", instance);
            return false;
        }

        basePanel.SetPanelId(panelId);
        basePanel.SetCategory(panel.Category);
        basePanel.OnInit();
        basePanel.InternalOpen(null);
        EnterStack(basePanel, null);
        var cg = basePanel.CanvasGroup;
        if (cg != null)
            PMR_UIFadeUtility.SetVisible(cg);

        canvas.GetComponent<GraphicRaycaster>().enabled = true;

        activePanels[panelId] = basePanel;
        overlayPanelIds.Add(panelId);
        onComplete?.Invoke();
        return true;
    }

    #endregion

    #region Registry

    private void RebuildRegistry()
    {
        registeredPanels.Clear();
        registeredPanelNames.Clear();

        if (panelDatabase == null)
        {
            return;
        }

        IReadOnlyList<PMR_PanelEntry> panels = panelDatabase.Panels;
        for (int i = 0; i < panels.Count; i++)
        {
            RegisterPanel(panels[i]);
        }
    }

    private bool TryResolvePanel(string panelName, out string panelId, out PMR_PanelEntry panel)
    {
        panelId = null;
        panel = null;

        if (string.IsNullOrWhiteSpace(panelName))
        {
            return false;
        }

        if (registeredPanelNames.TryGetValue(panelName, out panelId) && registeredPanels.TryGetValue(panelId, out panel))
        {
            return true;
        }

        if (registeredPanels.TryGetValue(panelName, out panel))
        {
            panelId = panel.PanelId;
            return true;
        }

        return false;
    }

    private void RegisterPanelName(string panelName, string panelId)
    {
        if (string.IsNullOrWhiteSpace(panelName) || string.IsNullOrWhiteSpace(panelId))
        {
            return;
        }

        if (registeredPanelNames.TryGetValue(panelName, out string existingPanelId) && existingPanelId != panelId)
        {
            Debug.LogWarning($"[PMR_UISystem] 面板名称 '{panelName}' 重复，运行时将继续使用第一个注册项 '{existingPanelId}'。");
            return;
        }

        registeredPanelNames[panelName] = panelId;
    }

    #endregion

    #region Canvas

    private RectTransform ResolveRoot(string sceneName = null)
    {
        if (mainCanvas != null)
        {
            if (!string.IsNullOrEmpty(sceneName))
                MoveToScene(mainCanvas.gameObject, sceneName);
            return mainCanvas.transform as RectTransform;
        }

        if (!createCanvasIfMissing)
            return null;

        GameObject canvasObject = new GameObject("PMR_UICanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        MoveToScene(canvasObject, sceneName);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 99;
        mainCanvas = canvas;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

#if UNITY_2023_1_OR_NEWER
        if (!ActiveSceneHasEventSystem() && FindAnyObjectByType<EventSystem>() == null)
#else
        if (!ActiveSceneHasEventSystem() && FindObjectOfType<EventSystem>() == null)
#endif
        {
            GameObject eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            MoveToScene(eventSystem, sceneName);
        }

        return canvasObject.transform as RectTransform;
    }

    private static void MoveToScene(GameObject target, string sceneName)
    {
        if (!string.IsNullOrEmpty(sceneName))
        {
            Scene scene = SceneManager.GetSceneByName(sceneName);
            if (scene.isLoaded)
            {
                SceneManager.MoveGameObjectToScene(target, scene);
                return;
            }
        }
        MoveToActiveScene(target);
    }

    private static Canvas FindActiveSceneCanvas()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            return null;
        }

        GameObject[] rootObjects = activeScene.GetRootGameObjects();
        for (int i = 0; i < rootObjects.Length; i++)
        {
            Canvas canvas = rootObjects[i].GetComponentInChildren<Canvas>(true);
            if (canvas != null)
            {
                return canvas;
            }
        }

        return null;
    }

    private static bool ActiveSceneHasEventSystem()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            return false;
        }

        GameObject[] rootObjects = activeScene.GetRootGameObjects();
        for (int i = 0; i < rootObjects.Length; i++)
        {
            if (rootObjects[i].GetComponentInChildren<EventSystem>(true) != null)
            {
                return true;
            }
        }

        return false;
    }

    private static void MoveToActiveScene(GameObject target)
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.IsValid())
        {
            SceneManager.MoveGameObjectToScene(target, activeScene);
        }
    }

    #endregion

    #region Static API

    private static PMR_UISystem Instance => PMR_Framework.GetSystem<PMR_UISystem>();

    /// <summary>显示面板</summary>
    public static void Show(string panelName) => Instance?.ShowPanel(panelName);

    /// <summary>在指定场景显示面板</summary>
    public static void Show(string panelName, string sceneName) => Instance?.ShowPanel(panelName, sceneName);

    /// <summary>隐藏面板</summary>
    public static void Hide(string panelName) => Instance?.HidePanel(panelName);

    /// <summary>面板是否可见</summary>
    public static bool IsVisible(string panelName) => Instance != null && Instance.IsPanelVisible(panelName);

    #endregion
}
