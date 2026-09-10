using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PMR;

/// <summary>UI 排序工具</summary>
public class PMR_UISortingTool : EditorWindow
{
    private enum SortMode { All, PMR_SortingOnly, CanvasOnly, SpriteRendererOnly }

    private readonly List<Entry> entries = new List<Entry>();
    private SortMode sortMode = SortMode.All;
    private bool autoRefresh = true;
    private double lastRefreshTime;

    private Vector2 scrollPos;
    private GUIStyle headerStyle, entryStyle;

    private static readonly Color ColorNormal  = new Color(0.25f, 0.50f, 0.70f, 0.50f);
    private static readonly Color ColorPopup   = new Color(0.78f, 0.52f, 0.16f, 0.50f);
    private static readonly Color ColorTopMost = new Color(0.78f, 0.22f, 0.22f, 0.50f);

    [MenuItem("PMR_Framework/UI/UI排序工具")]
    public static void Open()
    {
        var window = GetWindow<PMR_UISortingTool>("UI 排序");
        window.minSize = new Vector2(400f, 350f);
        window.Show();
    }

    private void OnEnable()  => Refresh();
    private void OnFocus()   => Refresh();
    private void OnHierarchyChange() { if (autoRefresh) Refresh(); }

    private void OnGUI()
    {
        if (PMR_Sorting.s_EditorDirty)
        {
            PMR_Sorting.s_EditorDirty = false;
            Refresh();
        }
        else if (autoRefresh && EditorApplication.timeSinceStartup - lastRefreshTime > 0.5f)
            Refresh();

        InitStyles();
        DrawToolbar();
        DrawGroups();
    }

    private void InitStyles()
    {
        if (headerStyle == null)
        {
            var textColor = EditorStyles.label.normal.textColor;
            headerStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                normal = { textColor = textColor },
                padding = new RectOffset(8, 8, 6, 2),
                margin  = new RectOffset(0, 0, 8, 0),
            };
            entryStyle = new GUIStyle(EditorStyles.helpBox)
            {
                padding = new RectOffset(4, 4, 2, 2),
                margin  = new RectOffset(4, 4, 1, 1),
            };
        }
    }

    // ────────────────── 工具栏 ──────────────────

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        sortMode = (SortMode)EditorGUILayout.EnumPopup(sortMode, GUILayout.Width(120f));
        GUILayout.FlexibleSpace();
        autoRefresh = GUILayout.Toggle(autoRefresh, "自动刷新", EditorStyles.toolbarButton, GUILayout.Width(60f));
        if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(40f)))
            Refresh();
        EditorGUILayout.EndHorizontal();
    }

    // ────────────────── 分组列表 ──────────────────

    private void DrawGroups()
    {
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);

        var groups = entries.GroupBy(e => e.sortLayerName)
                            .OrderBy(g => GetSortingLayerIndex(g.Key));

        foreach (var group in groups)
        {
            var list = group.ToList();
            list.Sort((a, b) =>
            {
                int orderResult = b.sortingOrder.CompareTo(a.sortingOrder);
                return orderResult != 0 ? orderResult : a.siblingIndex.CompareTo(b.siblingIndex);
            });

            DrawGroupHeader(group.Key, list);

            for (int i = 0; i < list.Count; i++)
                DrawEntry(list[i], list, i);

            EditorGUILayout.Space(6);
        }

        if (entries.Count == 0)
            EditorGUILayout.HelpBox("场景中未找到匹配的渲染对象。", MessageType.Info);

        EditorGUILayout.EndScrollView();
    }

    private void DrawGroupHeader(string layerName, List<Entry> list)
    {
        EditorGUILayout.BeginHorizontal();
        var labelColor = EditorStyles.label.normal.textColor;

        // 分组标题
        var titleStyle = new GUIStyle(headerStyle) { normal = { textColor = labelColor } };
        EditorGUILayout.LabelField(layerName, titleStyle);

        GUILayout.FlexibleSpace();
        EditorGUILayout.LabelField($"{list.Count} 项", EditorStyles.miniLabel, GUILayout.Width(40f));
        EditorGUILayout.EndHorizontal();

        // 分隔线
        var lineRect = EditorGUILayout.GetControlRect(false, 1f);
        EditorGUI.DrawRect(lineRect, new Color(0.3f, 0.3f, 0.3f, 0.4f));
    }

    private void DrawEntry(Entry entry, List<Entry> group, int index)
    {
        EditorGUILayout.BeginHorizontal(entryStyle);

        // 层级颜色条
        var barRect = GUILayoutUtility.GetRect(3f, EditorGUIUtility.singleLineHeight + 4f, GUILayout.Width(3f));
        EditorGUI.DrawRect(barRect, GetLayerColor(entry.pmrLayer));

        // 名称 - 点击选中
        var nameStyle = new GUIStyle(EditorStyles.label)
        {
            normal = { textColor = EditorStyles.label.normal.textColor }
        };
        if (GUILayout.Button(entry.displayName, nameStyle, GUILayout.MinWidth(90f)))
        {
            if (entry.go != null)
            {
                Selection.activeGameObject = entry.go;
                EditorGUIUtility.PingObject(entry.go);
            }
        }

        // SortingOrder
        EditorGUI.BeginChangeCheck();
        int newOrder = EditorGUILayout.IntField(entry.sortingOrder, GUILayout.Width(52f));
        if (EditorGUI.EndChangeCheck() && newOrder != entry.sortingOrder)
        {
            Undo.RecordObject(entry.go, "Change SortingOrder");
            entry.SetOrder(newOrder);
            Refresh();
        }

        // N / P / T 快速层级
        DrawLayerButton("N", PMR_PanelLayer.Normal, entry);
        DrawLayerButton("P", PMR_PanelLayer.Popup,  entry);
        DrawLayerButton("T", PMR_PanelLayer.TopMost, entry);

        // 上移 / 下移
        GUI.enabled = index > 0;
        if (GUILayout.Button("▲", EditorStyles.miniButton, GUILayout.Width(22f)))
            SwapInGroup(group, index, index - 1);
        GUI.enabled = index < group.Count - 1;
        if (GUILayout.Button("▼", EditorStyles.miniButton, GUILayout.Width(22f)))
            SwapInGroup(group, index, index + 1);
        GUI.enabled = true;

        EditorGUILayout.EndHorizontal();
    }

    private void DrawLayerButton(string label, PMR_PanelLayer layer, Entry entry)
    {
        if (entry.pmrSorting == null) return;

        bool isActive = entry.pmrSorting.Layer == layer;
        GUI.backgroundColor = isActive ? GetLayerColor(layer) : Color.white;
        if (GUILayout.Button(label, EditorStyles.miniButton, GUILayout.Width(22f)) && !isActive)
        {
            Undo.RecordObject(entry.go, "Change Layer");
            entry.pmrSorting.Layer = layer;
            entry.pmrSorting.Order = 0;
            Refresh();
        }
        GUI.backgroundColor = Color.white;
    }

    // ────────────────── 操作 ──────────────────

    private void SwapInGroup(List<Entry> group, int a, int b)
    {
        var itemA = group[a];
        var itemB = group[b];

        Undo.RecordObject(itemA.go, "Swap Sorting");
        Undo.RecordObject(itemB.go, "Swap Sorting");

        int orderA = itemA.sortingOrder;
        int orderB = itemB.sortingOrder;
        itemA.SetOrder(orderB);
        itemB.SetOrder(orderA);

        if (itemA.pmrSorting != null && itemA.pmrSorting.transform.parent != null)
            PMR_Sorting.SortChildren(itemA.pmrSorting.transform.parent);
        if (itemB.pmrSorting != null && itemB.pmrSorting.transform.parent != null && itemB.pmrSorting.transform.parent != itemA.pmrSorting?.transform.parent)
            PMR_Sorting.SortChildren(itemB.pmrSorting.transform.parent);

        Refresh();
    }

    // ────────────────── 数据刷新 ──────────────────

    private void Refresh()
    {
        entries.Clear();
        lastRefreshTime = EditorApplication.timeSinceStartup;

        var sortings = FindSceneObjects<PMR_Sorting>();
        var canvases = FindSceneObjects<Canvas>();
        var sprites  = FindSceneObjects<SpriteRenderer>();

        var covered = new HashSet<Component>();
        foreach (var s in sortings)
        {
            var c  = s.GetComponent<Canvas>();
            var sr = s.GetComponent<SpriteRenderer>();
            if (c  != null) covered.Add(c);
            if (sr != null) covered.Add(sr);
        }

        // PMR_Sorting 条目
        if (sortMode == SortMode.All || sortMode == SortMode.PMR_SortingOnly)
        {
            foreach (var s in sortings)
            {
                var so = new SerializedObject(s);
                string slName = so.FindProperty("sortingLayerName")?.stringValue ?? "Default";

                // UI 子对象继承父 PMR_Sorting 的层级名
                if (s.GetComponent<Canvas>() == null && s.GetComponent<SpriteRenderer>() == null)
                {
                    var parentS = s.GetComponentInParent<PMR_Sorting>(true);
                    if (parentS != null && parentS != s)
                        slName = parentS.SortingLayerName;
                }

                entries.Add(new Entry
                {
                    go            = s.gameObject,
                    displayName   = s.gameObject.name,
                    sortingOrder  = s.SortingOrder,
                    sortLayerName = slName,
                    pmrSorting    = s,
                    pmrLayer      = s.Layer,
                    siblingIndex  = s.transform.GetSiblingIndex(),
                });
            }
        }

        // Canvas 条目
        if (sortMode == SortMode.All || sortMode == SortMode.CanvasOnly)
        {
            foreach (var c in canvases)
            {
                if (covered.Contains(c)) continue;
                entries.Add(new Entry
                {
                    go            = c.gameObject,
                    displayName   = c.gameObject.name,
                    sortingOrder  = c.sortingOrder,
                    sortLayerName = string.IsNullOrEmpty(c.sortingLayerName) ? "Default" : c.sortingLayerName,
                    pmrSorting    = null,
                    pmrLayer      = OrderToLayer(c.sortingOrder),
                    siblingIndex  = c.transform.GetSiblingIndex(),
                });
            }
        }

        // SpriteRenderer 条目
        if (sortMode == SortMode.All || sortMode == SortMode.SpriteRendererOnly)
        {
            foreach (var sr in sprites)
            {
                if (covered.Contains(sr)) continue;
                entries.Add(new Entry
                {
                    go            = sr.gameObject,
                    displayName   = sr.gameObject.name,
                    sortingOrder  = sr.sortingOrder,
                    sortLayerName = string.IsNullOrEmpty(sr.sortingLayerName) ? "Default" : sr.sortingLayerName,
                    pmrSorting    = null,
                    pmrLayer      = PMR_PanelLayer.Normal,
                    siblingIndex  = sr.transform.GetSiblingIndex(),
                });
            }
        }
    }

    // ────────────────── 工具方法 ──────────────────

    private static int GetSortingLayerIndex(string layerName)
    {
        var layers = SortingLayer.layers;
        for (int i = 0; i < layers.Length; i++)
            if (layers[i].name == layerName) return i;
        return int.MaxValue;
    }

    private static PMR_PanelLayer OrderToLayer(int order)
    {
        if (order >= 200) return PMR_PanelLayer.TopMost;
        if (order >= 100) return PMR_PanelLayer.Popup;
        return PMR_PanelLayer.Normal;
    }

    private static T[] FindSceneObjects<T>() where T : UnityEngine.Object
    {
#if UNITY_6000_6_OR_NEWER
        return UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include);
#else
        return UnityEngine.Object.FindObjectsOfType<T>(true);
#endif
    }

    private static Color GetLayerColor(PMR_PanelLayer layer)
    {
        return layer switch
        {
            PMR_PanelLayer.Popup   => ColorPopup,
            PMR_PanelLayer.TopMost => ColorTopMost,
            _                       => ColorNormal,
        };
    }

    // ────────────────── 数据条目 ──────────────────

    private class Entry
    {
        public GameObject      go;
        public string          displayName;
        public int             sortingOrder;
        public string          sortLayerName;
        public PMR_Sorting     pmrSorting;
        public PMR_PanelLayer  pmrLayer;
        public int              siblingIndex;

        public void SetOrder(int value)
        {
            if (go == null) return;
            if (pmrSorting != null)
            {
                int baseVal = PMR_Sorting.LayerBaseFor(pmrSorting.Layer);
                pmrSorting.Order = Mathf.Max(0, value - baseVal);
            }
            else
            {
                var c = go.GetComponent<Canvas>();
                if (c != null) { c.overrideSorting = true; c.sortingOrder = value; }
                var sr = go.GetComponent<SpriteRenderer>();
                if (sr != null) sr.sortingOrder = value;
            }
        }
    }
}
