using System;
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
    private readonly Dictionary<string, PMR_BasePanel> activePanels = new Dictionary<string, PMR_BasePanel>();
    private readonly List<PMR_BasePanel> fullscreenStack = new List<PMR_BasePanel>();
    private readonly List<PMR_BasePanel> popupStack = new List<PMR_BasePanel>();
    private readonly List<PMR_BasePanel> floatingStack = new List<PMR_BasePanel>();


    /// <summary>独立 Overlay Canvas，不受场景 Canvas 缩放影响</summary>
    private Canvas overlayCanvas;

    /// <summary>框架主 Canvas 引用</summary>
    private Canvas mainCanvas;

    /// <summary>挂载在 Overlay Canvas 上的面板名称集合</summary>
    private readonly HashSet<string> overlayPanelNames = new HashSet<string>();

    public PMR_Panel PanelDatabase => panelDatabase;
    public int RegisteredPanelCount => registeredPanels.Count;
    public int RegisteredCount => registeredPanels.Count;

    protected override void Awake()
    {
        RegisterSystem();
        base.Awake();
    }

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
        var panelsToDispose = new List<PMR_BasePanel>(activePanels.Values);
        foreach (PMR_BasePanel panel in panelsToDispose)
        {
            if (panel != null)
            {
                panel.Fader?.Stop();
                panel.InternalClose();
                Destroy(panel.gameObject);
            }
        }
        activePanels.Clear();
        fullscreenStack.Clear();
        popupStack.Clear();
        floatingStack.Clear();
        overlayPanelNames.Clear();

        if (overlayCanvas != null)
            Destroy(overlayCanvas.gameObject);
        overlayCanvas = null;

        registeredPanels.Clear();
    }

    public void SetPanelDatabase(PMR_Panel database)
    {
        panelDatabase = database;
        RebuildRegistry();
    }

    public void RegisterPanel(PMR_PanelEntry panel)
    {
        if (panel == null || string.IsNullOrWhiteSpace(panel.PanelName))
        {
            Debug.LogWarning("[PMR_UISystem] 注册面板失败：面板名称为空。");
            return;
        }

        if (registeredPanels.TryGetValue(panel.PanelName, out PMR_PanelEntry existing) && existing != panel)
        {
            Debug.LogWarning($"[PMR_UISystem] 面板名称 '{panel.PanelName}' 重复，运行时将继续使用第一个注册项。");
            return;
        }

        registeredPanels[panel.PanelName] = panel;
    }

    public List<string> GetRegisteredPanelNames()
    {
        return new List<string>(registeredPanels.Keys);
    }

    public bool TryGetRegisteredPanel(string panelName, out PMR_PanelEntry panel)
    {
        return TryResolvePanel(panelName, out panel);
    }

    private bool ShowPanelCore(string panelName, string sceneName, object userData, bool animate, Action onComplete)
    {
        return ShowPanelCore(panelName, sceneName, userData, animate, null, null, onComplete);
    }

    private bool ShowPanelCore(string panelName, string sceneName, object userData, bool animate, float? durationOverride, AnimationCurve curveOverride, Action onComplete)
    {
        if (!TryResolvePanel(panelName, out PMR_PanelEntry resolved) || resolved == null)
        {
            Debug.LogWarning($"[PMR_UISystem] 显示面板失败：面板 '{panelName}' 未注册。");
            return false;
        }

        string key = resolved.PanelName;
        StopFade(key);
        if (!ShowPanelInternal(key, sceneName, userData, out GameObject instance, out _))
        {
            return false;
        }

        PMR_BasePanel basePanel = instance.GetComponent<PMR_BasePanel>();
        if (basePanel == null)
        {
            Debug.LogError($"[PMR_UISystem] 预制体 '{key}' 必须包含 PMR_BasePanel。", instance);
            Destroy(instance);
            activePanels.Remove(key);
            return false;
        }

        ShowWithFader(basePanel, animate, onComplete, durationOverride, curveOverride);

        return true;
    }

    private bool HidePanel(string panelName, Action onComplete = null)
    {
        return HidePanelCore(panelName, true, null, null, onComplete);
    }

    private bool HidePanelCore(string panelName, bool animate, float? durationOverride, AnimationCurve curveOverride, Action onComplete)
    {
        if (!TryResolvePanel(panelName, out PMR_PanelEntry resolved) || resolved == null)
        {
            return false;
        }

        string key = resolved.PanelName;
        if (!activePanels.TryGetValue(key, out PMR_BasePanel panel) || panel == null)
        {
            activePanels.Remove(key);
            return false;
        }

        StopFade(key);

        PMR_BasePanel basePanel = panel;
        if (basePanel == null)
            return false;

        HideWithFader(basePanel, animate, () =>
        {
            HidePanelInternal(key);
            onComplete?.Invoke();
        }, durationOverride, curveOverride);

        return true;
    }

    public PMR_BasePanel Open(string panelName, object userData = null, bool animate = true)
    {
        if (!ShowPanelCore(panelName, null, userData, animate, null))
            return null;

        return Get(panelName);
    }

    public PMR_BasePanel Open(string panelName, float fadeDuration)
    {
        return Open(panelName, fadeDuration, null);
    }

    public PMR_BasePanel Open(string panelName, float fadeDuration, AnimationCurve fadeCurve)
    {
        if (!ShowPanelCore(panelName, null, null, true, Mathf.Max(0f, fadeDuration), fadeCurve, null))
            return null;

        return Get(panelName);
    }

    public void Close(string panelName, bool animate = true)
    {
        if (animate)
        {
            HidePanel(panelName);
            return;
        }

        if (TryResolvePanel(panelName, out PMR_PanelEntry resolved) && resolved != null)
        {
            StopFade(resolved.PanelName);
            HidePanelInternal(resolved.PanelName);
        }
    }

    public void Close(string panelName, float fadeDuration)
    {
        Close(panelName, fadeDuration, null);
    }

    public void Close(string panelName, float fadeDuration, AnimationCurve fadeCurve)
    {
        HidePanelCore(panelName, true, Mathf.Max(0f, fadeDuration), fadeCurve, null);
    }

    public PMR_BasePanel Get(string panelName)
    {
        return GetPanelInstance(panelName)?.GetComponent<PMR_BasePanel>();
    }

    public bool IsOpen(string panelName) => IsPanelVisible(panelName);

    public int ActiveCount => activePanels.Count;

    #region Internal

    private bool ShowPanelInternal(string panelName, string sceneName, object userData, out GameObject instance, out PMR_PanelEntry panel)
    {
        instance = null;
        panel = null;

        if (!registeredPanels.TryGetValue(panelName, out panel))
        {
            Debug.LogWarning($"[PMR_UISystem] 显示面板失败：面板 '{panelName}' 未注册。");
            return false;
        }

        if (panel.Prefab == null)
        {
            Debug.LogWarning($"[PMR_UISystem] 显示面板失败：面板 '{panelName}' 没有绑定预制体。");
            return false;
        }

        RectTransform root = ResolveRoot(sceneName);
        if (root == null)
        {
            Debug.LogWarning($"[PMR_UISystem] 显示面板失败：当前场景没有可用的 Canvas。");
            return false;
        }

        if (activePanels.TryGetValue(panelName, out PMR_BasePanel existing) && existing != null)
        {
            existing.InternalShow(false);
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
            Debug.LogError($"[PMR_UISystem] 预制体 '{panelName}' 必须包含 PMR_BasePanel。", instance);
            return false;
        }

        basePanel.SetPanelName(panelName);
        basePanel.SetCategory(panel.Category);
        basePanel.OnInit();
        basePanel.InternalOpen(userData);
        EnterStack(basePanel, userData);
        activePanels[panelName] = basePanel;

        return true;
    }

    private bool HidePanelInternal(string panelName)
    {
        if (!activePanels.TryGetValue(panelName, out PMR_BasePanel panel) || panel == null)
            return false;

        LeaveStack(panel);
        GameObject instance = panel.gameObject;

        bool isOverlayPanel = overlayPanelNames.Contains(panelName);

        if (registeredPanels.TryGetValue(panelName, out PMR_PanelEntry entry) && entry.KeepInstanceOnHide)
        {
            panel.InternalHide();
            // 保持实例，仅隐藏；但需处理 overlay raycaster 清理
        }
        else
        {
            panel.InternalClose();
            activePanels.Remove(panelName);
            if (isOverlayPanel)
                overlayPanelNames.Remove(panelName);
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
        foreach (var overlayName in overlayPanelNames)
        {
            if (activePanels.TryGetValue(overlayName, out PMR_BasePanel p) && p != null && p.gameObject.activeSelf)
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

    private void StopFade(string panelName)
    {
        if (activePanels.TryGetValue(panelName, out PMR_BasePanel panel) && panel != null)
            panel.Fader?.Stop();
    }

    private static void ShowWithFader(PMR_BasePanel panel, bool animate, Action onComplete, float? durationOverride = null, AnimationCurve curveOverride = null)
    {
        PMR_UIFader fader = panel != null ? panel.Fader : null;
        if (fader != null)
            fader.Show(animate, onComplete, durationOverride, curveOverride);
        else
            onComplete?.Invoke();
    }

    private static void HideWithFader(PMR_BasePanel panel, bool animate, Action onComplete, float? durationOverride = null, AnimationCurve curveOverride = null)
    {
        PMR_UIFader fader = panel != null ? panel.Fader : null;
        if (fader != null)
            fader.Hide(animate, onComplete, durationOverride, curveOverride);
        else
            onComplete?.Invoke();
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
        List<string> names = new List<string>(activePanels.Keys);
        for (int i = 0; i < names.Count; i++)
        {
            HidePanel(names[i]);
        }
    }

    public bool IsPanelVisible(string panelName)
    {
        if (!TryResolvePanel(panelName, out PMR_PanelEntry resolved) || resolved == null)
        {
            return false;
        }

        return activePanels.TryGetValue(resolved.PanelName, out PMR_BasePanel instance) && instance != null && instance.gameObject.activeSelf;
    }

    public GameObject GetPanelInstance(string panelName)
    {
        if (!TryResolvePanel(panelName, out PMR_PanelEntry resolved) || resolved == null)
        {
            return null;
        }

        string key = resolved.PanelName;
        if (activePanels.TryGetValue(key, out PMR_BasePanel instance) && instance != null)
            return instance.gameObject;

        // 清理已销毁的失效引用
        activePanels.Remove(key);
        overlayPanelNames.Remove(key);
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
        if (!TryResolvePanel(panelName, out PMR_PanelEntry panel) || panel == null)
        {
            Debug.LogWarning($"[PMR_UISystem] ShowPanelOverlay失败：面板 '{panelName}' 未注册。");
            return false;
        }

        string key = panel.PanelName;
        if (panel.Prefab == null)
        {
            Debug.LogWarning($"[PMR_UISystem] ShowPanelOverlay失败：面板 '{key}' 没有绑定预制体。");
            return false;
        }

        StopFade(key);

        // 清理 activePanels 中已被外部销毁的失效引用
        if (activePanels.TryGetValue(key, out PMR_BasePanel staleExisting) && staleExisting == null)
        {
            activePanels.Remove(key);
            overlayPanelNames.Remove(key);
        }

        if (activePanels.TryGetValue(key, out PMR_BasePanel existing) && existing != null)
        {
            existing.InternalShow(false);
            EnterStack(existing, null);
            overlayCanvas.GetComponent<GraphicRaycaster>().enabled = true;
            overlayPanelNames.Add(key);
            ShowWithFader(existing, true, onComplete);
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
            Debug.LogError($"[PMR_UISystem] 预制体 '{key}' 必须包含 PMR_BasePanel。", instance);
            return false;
        }

        basePanel.SetPanelName(key);
        basePanel.SetCategory(panel.Category);
        basePanel.OnInit();
        basePanel.InternalOpen(null);
        EnterStack(basePanel, null);
        canvas.GetComponent<GraphicRaycaster>().enabled = true;

        activePanels[key] = basePanel;
        overlayPanelNames.Add(key);
        ShowWithFader(basePanel, true, onComplete);
        return true;
    }

    #endregion

    #region Registry

    private void RebuildRegistry()
    {
        registeredPanels.Clear();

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

    private bool TryResolvePanel(string panelName, out PMR_PanelEntry panel)
    {
        panel = null;

        if (string.IsNullOrWhiteSpace(panelName))
        {
            return false;
        }

        return registeredPanels.TryGetValue(panelName, out panel);
    }

    #endregion

    #region Canvas

    private RectTransform ResolveRoot(string sceneName = null)
    {
        if (mainCanvas == null)
            mainCanvas = FindActiveSceneCanvas();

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
}
