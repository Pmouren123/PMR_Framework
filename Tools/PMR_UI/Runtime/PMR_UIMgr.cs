using System;
using System.Collections;
using System.Collections.Generic;
using PMR;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class PMR_UIMgr : PMR_BaseSystem
{
    private PMR_Panel panelDatabase;

    private readonly Dictionary<string, PMR_PanelEntry> registeredPanels = new Dictionary<string, PMR_PanelEntry>();
    private readonly Dictionary<string, string> registeredPanelNames = new Dictionary<string, string>();
    private readonly Dictionary<string, GameObject> activePanels = new Dictionary<string, GameObject>();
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

    private static PMR_Inventory Inventory
    {
        get
        {
            var framework = PMR_Framework.Instance;
            if (framework == null) return null;
            var setting = framework.Setting;
            if (setting == null) return null;
            return setting.inventory;
        }
    }

    protected override void OnInitSystem()
    {
        var inv = Inventory;
        if (inv == null)
        {
            Debug.LogWarning("[PMR_UIMgr] Inventory 未配置，跳过初始化。请在 Setting 中挂载 PMR_Inventory。");
            return;
        }

        panelDatabase = inv.panelDatabase;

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

        foreach (var kv in activePanels)
        {
            if (kv.Value != null)
                Destroy(kv.Value);
        }
        activePanels.Clear();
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
            Debug.LogWarning("[PMR_UIMgr] 注册面板失败：面板 ID 为空。");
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
        return ShowPanel(panelName, null, onComplete);
    }

    public bool ShowPanel(string panelName, string sceneName, Action onComplete = null)
    {
        if (!TryResolvePanel(panelName, out string panelId, out _))
        {
            Debug.LogWarning($"[PMR_UIMgr] 显示面板失败：面板 '{panelName}' 未注册。");
            return false;
        }

        StopFade(panelId);
        if (!ShowPanelInternal(panelId, sceneName, out GameObject instance, out _))
        {
            return false;
        }

        PMR_UIPanel uiPanel = instance.GetComponent<PMR_UIPanel>();
        if (uiPanel != null && uiPanel.EnableFade)
        {
            CanvasGroup canvasGroup = PMR_UIFadeUtility.GetOrAddCanvasGroup(instance);
            PMR_UIFadeUtility.SetHidden(canvasGroup);
            StartFade(panelId, canvasGroup, 1f, uiPanel.FadeInDuration, uiPanel.FadeInCurve, () =>
            {
                PMR_UIFadeUtility.SetVisible(canvasGroup);
                onComplete?.Invoke();
            });
        }
        else
        {
            CanvasGroup canvasGroup = instance.GetComponent<CanvasGroup>();
            if (canvasGroup != null)
                PMR_UIFadeUtility.SetVisible(canvasGroup);
            onComplete?.Invoke();
        }

        return true;
    }

    public bool HidePanel(string panelName, Action onComplete = null)
    {
        if (!TryResolvePanel(panelName, out string panelId, out _))
        {
            return false;
        }

        if (!activePanels.TryGetValue(panelId, out GameObject instance) || instance == null)
        {
            // 回退: 查找场景中已有的 PMR_UIPanel 实例
            instance = FindScenePanelInstance(panelId);
            if (instance == null)
                return false;
            // 将场景中的实例注册到 activePanels, 确保后续 HidePanelInternal 能找到
            activePanels[panelId] = instance;
        }

        StopFade(panelId);

        PMR_UIPanel uiPanel = instance.GetComponent<PMR_UIPanel>();
        if (uiPanel != null && uiPanel.EnableFade)
        {
            CanvasGroup canvasGroup = PMR_UIFadeUtility.GetOrAddCanvasGroup(instance);
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            bool keepInstance = registeredPanels.TryGetValue(panelId, out PMR_PanelEntry entry) && entry.KeepInstanceOnHide;

            StartFade(panelId, canvasGroup, 0f, uiPanel.FadeOutDuration, uiPanel.FadeOutCurve, () =>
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

    #region Internal

    private bool ShowPanelInternal(string panelId, out GameObject instance, out PMR_PanelEntry panel)
    {
        return ShowPanelInternal(panelId, null, out instance, out panel);
    }

    private bool ShowPanelInternal(string panelId, string sceneName, out GameObject instance, out PMR_PanelEntry panel)
    {
        instance = null;
        panel = null;

        if (!registeredPanels.TryGetValue(panelId, out panel))
        {
            Debug.LogWarning($"[PMR_UIMgr] 显示面板失败：面板 '{panelId}' 未注册。");
            return false;
        }

        if (panel.Prefab == null)
        {
            Debug.LogWarning($"[PMR_UIMgr] 显示面板失败：面板 '{panelId}' 没有绑定预制体。");
            return false;
        }

        RectTransform root = ResolveRoot(sceneName);
        if (root == null)
        {
            Debug.LogWarning($"[PMR_UIMgr] 显示面板失败：当前场景没有可用的 Canvas。");
            return false;
        }

        if (activePanels.TryGetValue(panelId, out GameObject existing) && existing != null)
        {
            existing.SetActive(true);
            // 重置 CanvasGroup（KeepInstanceOnHide 复用时上次 Fade 可能改了 alpha）
            var existingCg = existing.GetComponent<CanvasGroup>();
            if (existingCg != null)
                PMR_UIFadeUtility.SetVisible(existingCg);
            ApplySiblingIndex(existing.transform, panel.SiblingIndex);
            instance = existing;
            return true;
        }

        instance = Instantiate(panel.Prefab, root, false);
        instance.name = panel.Prefab.name;
        if (panel.StretchToFit) StretchToRoot(instance.transform);
        ApplySiblingIndex(instance.transform, panel.SiblingIndex);
        instance.SetActive(true);

        activePanels[panelId] = instance;

        return true;
    }

    private bool HidePanelInternal(string panelId)
    {
        if (!activePanels.TryGetValue(panelId, out GameObject instance) || instance == null)
            return false;

        bool isOverlayPanel = overlayPanelIds.Contains(panelId);

        instance.SetActive(false);

        if (registeredPanels.TryGetValue(panelId, out PMR_PanelEntry panel) && panel.KeepInstanceOnHide)
        {
            // 保持实例，仅隐藏；但需处理 overlay raycaster 清理
        }
        else
        {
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
            if (activePanels.TryGetValue(panelId, out GameObject p) && p != null && p.activeSelf)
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

    #endregion

    #region Public

    public void HideAllPanels()
    {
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

        return activePanels.TryGetValue(panelId, out GameObject instance) && instance != null && instance.activeSelf;
    }

    public GameObject GetPanelInstance(string panelName)
    {
        if (!TryResolvePanel(panelName, out string panelId, out _))
        {
            return null;
        }

        if (activePanels.TryGetValue(panelId, out GameObject instance) && instance != null)
            return instance;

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
            Debug.LogWarning($"[PMR_UIMgr] ShowPanelOverlay失败：面板 '{panelName}' 未注册。");
            return false;
        }

        if (panel.Prefab == null)
        {
            Debug.LogWarning($"[PMR_UIMgr] ShowPanelOverlay失败：面板 '{panelId}' 没有绑定预制体。");
            return false;
        }

        StopFade(panelId);

        // 清理 activePanels 中已被外部销毁的失效引用
        if (activePanels.TryGetValue(panelId, out GameObject staleExisting) && staleExisting == null)
        {
            activePanels.Remove(panelId);
            overlayPanelIds.Remove(panelId);
        }

        if (activePanels.TryGetValue(panelId, out GameObject existing) && existing != null)
        {
            existing.SetActive(true);
            var existingCg = existing.GetComponent<CanvasGroup>();
            if (existingCg != null)
                PMR_UIFadeUtility.SetVisible(existingCg);
            overlayCanvas.GetComponent<GraphicRaycaster>().enabled = true;
            overlayPanelIds.Add(panelId);
            onComplete?.Invoke();
            return true;
        }

        Canvas canvas = GetOrCreateOverlayCanvas();
        RectTransform root = canvas.transform as RectTransform;

        GameObject instance = Instantiate(panel.Prefab, root, false);
        instance.name = panel.Prefab.name;
        if (panel.StretchToFit) StretchToRoot(instance.transform);
        instance.SetActive(true);

        var cg = instance.GetComponent<CanvasGroup>();
        if (cg != null)
            PMR_UIFadeUtility.SetVisible(cg);

        canvas.GetComponent<GraphicRaycaster>().enabled = true;

        activePanels[panelId] = instance;
        overlayPanelIds.Add(panelId);
        onComplete?.Invoke();
        return true;
    }

    /// <summary>在场景中查找匹配 panelId 的 PMR_UIPanel 实例</summary>
    private GameObject FindScenePanelInstance(string panelId)
    {
        var allPanels = FindObjectsByType<PMR_UIPanel>(FindObjectsSortMode.None);
        for (int i = 0; i < allPanels.Length; i++)
        {
            if (allPanels[i] != null && string.Equals(allPanels[i].PanelId, panelId, StringComparison.Ordinal))
                return allPanels[i].gameObject;
        }
        return null;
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
            Debug.LogWarning($"[PMR_UIMgr] 面板名称 '{panelName}' 重复，运行时将继续使用第一个注册项 '{existingPanelId}'。");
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

        var inv = Inventory;
        if (!inv.createCanvasIfMissing)
            return null;

        GameObject canvasObject = new GameObject("PMR_UICanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        MoveToScene(canvasObject, sceneName);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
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

    private static void StretchToRoot(Transform target)
    {
        RectTransform rectTransform = target as RectTransform;
        if (rectTransform == null)
        {
            return;
        }

        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
        rectTransform.localScale = Vector3.one;
    }

    private static void ApplySiblingIndex(Transform target, int siblingIndex)
    {
        if (target == null || siblingIndex < 0)
        {
            return;
        }

        target.SetSiblingIndex(Mathf.Min(siblingIndex, target.parent.childCount - 1));
    }

    #endregion

    #region Static API

    private static PMR_UIMgr Instance => PMR_Framework.GetSystem<PMR_UIMgr>();

    /// <summary>显示面板</summary>
    public static void Show(string panelId) => Instance?.ShowPanel(panelId);

    /// <summary>在指定场景显示面板</summary>
    public static void Show(string panelId, string sceneName) => Instance?.ShowPanel(panelId, sceneName);

    /// <summary>隐藏面板</summary>
    public static void Hide(string panelId) => Instance?.HidePanel(panelId);

    /// <summary>面板是否可见</summary>
    public static bool IsVisible(string panelId) => Instance != null && Instance.IsPanelVisible(panelId);

    #endregion
}
