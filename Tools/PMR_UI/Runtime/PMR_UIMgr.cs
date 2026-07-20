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

        // 直接销毁面板实例, 不触发淡出动画
        foreach (var kv in activePanels)
        {
            if (kv.Value != null)
                Destroy(kv.Value);
        }
        activePanels.Clear();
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
        if (!TryResolvePanel(panelName, out string panelId, out _))
        {
            Debug.LogWarning($"[PMR_UIMgr] 显示面板失败：面板 '{panelName}' 未注册。");
            return false;
        }

        StopFade(panelId);
        if (!ShowPanelInternal(panelId, out GameObject instance, out _))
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

        RectTransform root = ResolveRoot();
        if (root == null)
        {
            Debug.LogWarning($"[PMR_UIMgr] 显示面板失败：当前场景没有可用的 Canvas。");
            return false;
        }

        if (activePanels.TryGetValue(panelId, out GameObject existing) && existing != null)
        {
            existing.SetActive(true);
            ApplySiblingIndex(existing.transform, panel.SiblingIndex);
            instance = existing;
            return true;
        }

        instance = Instantiate(panel.Prefab, root, false);
        instance.name = panel.Prefab.name;
        StretchToRoot(instance.transform);
        ApplySiblingIndex(instance.transform, panel.SiblingIndex);
        instance.SetActive(true);

        activePanels[panelId] = instance;

        return true;
    }

    private bool HidePanelInternal(string panelId)
    {
        if (!activePanels.TryGetValue(panelId, out GameObject instance) || instance == null)
        {
            return false;
        }

        instance.SetActive(false);

        if (registeredPanels.TryGetValue(panelId, out PMR_PanelEntry panel) && panel.KeepInstanceOnHide)
        {
            // 保持实例，仅隐藏
        }
        else
        {
            activePanels.Remove(panelId);
            Destroy(instance);
        }

        return true;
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

        activePanels.TryGetValue(panelId, out GameObject instance);
        return instance;
    }

    /// <summary>在场景中查找匹配 panelId 的 PMR_UIPanel 实例</summary>
    private GameObject FindScenePanelInstance(string panelId)
    {
        var allPanels = FindObjectsByType<PMR_UIPanel>();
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

    private RectTransform ResolveRoot()
    {
        Canvas existingCanvas = FindActiveSceneCanvas();
        if (existingCanvas != null)
        {
            return existingCanvas.transform as RectTransform;
        }

        var inv = Inventory;
        if (!inv.createCanvasIfMissing)
        {
            return null;
        }

        GameObject canvasObject = new GameObject("PMR_UICanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        MoveToActiveScene(canvasObject);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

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
            MoveToActiveScene(eventSystem);
        }

        return canvasObject.transform as RectTransform;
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
}
