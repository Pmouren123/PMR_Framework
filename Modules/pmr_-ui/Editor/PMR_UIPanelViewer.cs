using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class PMR_UIFrameWorkPanelViewer : EditorWindow
{
    private static readonly Color Accent = new Color(0.18f, 0.58f, 0.78f);
    private PMR_Panel database;
    private SerializedObject serializedDatabase;
    private readonly HashSet<string> collapsedPanelIds = new HashSet<string>();
    private readonly HashSet<string> collapsedCategories = new HashSet<string>();
    private Vector2 scrollPosition;
    private string searchFilter = string.Empty;
    private GUIStyle rowStyle;
    private GUIStyle rowHeaderStyle;

    [MenuItem("PMR_Framework/UI/UI面板配置")]
    public static void Open()
    {
        var window = GetWindow<PMR_UIFrameWorkPanelViewer>("PMR 面板");
        window.minSize = new Vector2(520f, 420f);
        window.LoadDatabase();
        window.Show();
    }

    [MenuItem(PMR_UIEditorPaths.GameObjectMenuRoot + "/查看已注册面板", false, -98)]
    private static void OpenFromGameObjectMenu()
    {
        GameObject selected = Selection.activeGameObject;
        Open();
        if (selected != null)
            Selection.activeGameObject = selected;
    }

    private void OnEnable() => LoadDatabase();

    private void OnGUI()
    {
        InitStyles();
        DrawToolbar();
        if (database == null)
        {
            EditorGUILayout.Space(12f);
            EditorGUILayout.HelpBox("没有找到 PMR 面板数据库。新数据库将创建在框架目录之外。", MessageType.Info);
            if (GUILayout.Button("创建面板数据库", GUILayout.Height(30f))) CreateDatabase();
            return;
        }

        serializedDatabase.Update();
        var panels = serializedDatabase.FindProperty("panels");
        DrawOverview(panels.arraySize);
        DrawSearch();
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        if (!DrawGroupedPanels(panels))
            EditorGUILayout.HelpBox("没有匹配的面板。", MessageType.Info);
        EditorGUILayout.EndScrollView();
        if (serializedDatabase.targetObject != null) serializedDatabase.ApplyModifiedProperties();
    }

    private void InitStyles()
    {
        if (rowStyle != null) return;
        rowStyle = new GUIStyle(EditorStyles.helpBox)
        {
            padding = new RectOffset(9, 9, 7, 8),
            margin = new RectOffset(6, 6, 2, 4)
        };
        rowHeaderStyle = new GUIStyle(EditorStyles.boldLabel)
        {
            fontSize = 11,
            padding = new RectOffset(4, 4, 3, 3)
        };
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        EditorGUI.BeginChangeCheck();
        var selected = (PMR_Panel)EditorGUILayout.ObjectField(database, typeof(PMR_Panel), false, GUILayout.MinWidth(220f));
        if (EditorGUI.EndChangeCheck()) SelectDatabase(selected);
        GUILayout.FlexibleSpace();
        if (IconToolbarButton("Refresh", "重新载入")) LoadDatabase();
        GUI.enabled = database != null;
        if (IconToolbarButton("d_Project", "在 Project 中定位数据库"))
        {
            Selection.activeObject = database;
            EditorGUIUtility.PingObject(database);
        }
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();
    }

    private void DrawOverview(int count)
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("面板注册表", new GUIStyle(EditorStyles.boldLabel) { fontSize = 14 }, GUILayout.Width(100f));
        EditorGUILayout.LabelField($"{count} 个面板", EditorStyles.miniLabel, GUILayout.Width(72f));
        GUILayout.FlexibleSpace();
        EditorGUILayout.LabelField(AssetDatabase.GetAssetPath(database), EditorStyles.miniLabel, GUILayout.MaxWidth(360f));
        EditorGUILayout.EndHorizontal();
    }

    private void DrawSearch()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        searchFilter = EditorGUILayout.TextField(searchFilter, EditorStyles.toolbarSearchField);
        GUI.enabled = !string.IsNullOrEmpty(searchFilter);
        if (GUILayout.Button("清除", EditorStyles.toolbarButton, GUILayout.Width(42f)))
        {
            searchFilter = string.Empty;
            GUI.FocusControl(null);
        }
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();
    }

    private bool DrawGroupedPanels(SerializedProperty panels)
    {
        var fullscreen = new List<int>();
        var popup = new List<int>();
        var floating = new List<int>();

        for (int i = 0; i < panels.arraySize; i++)
        {
            var entry = panels.GetArrayElementAtIndex(i);
            string id = entry.FindPropertyRelative("panelId").stringValue ?? string.Empty;
            string name = entry.FindPropertyRelative("panelName").stringValue ?? string.Empty;
            PMR.PMR_PanelCategory category = ReadCategory(entry);
            string label = PMR.PMR_PanelCategoryUtil.DisplayName(category);
            if (!MatchesSearch(id, name, label, category.ToString())) continue;

            if (category == PMR.PMR_PanelCategory.Popup)
                popup.Add(i);
            else if (category == PMR.PMR_PanelCategory.Floating)
                floating.Add(i);
            else
                fullscreen.Add(i);
        }

        bool any = fullscreen.Count > 0 || popup.Count > 0 || floating.Count > 0;
        if (fullscreen.Count > 0 && DrawCategoryGroup(panels, PMR.PMR_PanelCategoryUtil.DisplayName(PMR.PMR_PanelCategory.Fullscreen), fullscreen, true))
            return true;
        if (popup.Count > 0 && DrawCategoryGroup(panels, PMR.PMR_PanelCategoryUtil.DisplayName(PMR.PMR_PanelCategory.Popup), popup, true))
            return true;
        if (floating.Count > 0 && DrawCategoryGroup(panels, PMR.PMR_PanelCategoryUtil.DisplayName(PMR.PMR_PanelCategory.Floating), floating, true))
            return true;
        return any;
    }

    private static PMR.PMR_PanelCategory ReadCategory(SerializedProperty entry)
    {
        SerializedProperty category = entry.FindPropertyRelative("category");
        if (category == null)
            return PMR.PMR_PanelCategory.Fullscreen;

        int index = category.enumValueIndex;
        if (Enum.IsDefined(typeof(PMR.PMR_PanelCategory), index))
            return (PMR.PMR_PanelCategory)index;
        return PMR.PMR_PanelCategory.Fullscreen;
    }

    private bool DrawCategoryGroup(SerializedProperty panels, string category, List<int> indices, bool showHeader)
    {
        if (showHeader)
        {
            bool collapsed = collapsedCategories.Contains(category);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button($"{(collapsed ? "▶" : "▼")}  {category}  ({indices.Count})", EditorStyles.boldLabel))
            {
                if (collapsed) collapsedCategories.Remove(category);
                else collapsedCategories.Add(category);
                collapsed = !collapsed;
            }
            EditorGUILayout.EndHorizontal();
            if (collapsed)
                return false;
        }

        for (int i = 0; i < indices.Count; i++)
        {
            if (DrawPanelEntry(panels, indices[i]))
                return true;
        }

        return false;
    }

    private bool DrawPanelEntry(SerializedProperty panels, int index)
    {
        var entry = panels.GetArrayElementAtIndex(index);
        var panelId = entry.FindPropertyRelative("panelId");
        var panelName = entry.FindPropertyRelative("panelName");
        var prefab = entry.FindPropertyRelative("prefab");
        string id = panelId.stringValue ?? string.Empty;
        string name = string.IsNullOrWhiteSpace(panelName.stringValue) ? id : panelName.stringValue;
        bool collapsed = collapsedPanelIds.Contains(id);

        EditorGUILayout.BeginVertical(rowStyle);
        Rect rect = EditorGUILayout.BeginHorizontal();
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3f, EditorGUIUtility.singleLineHeight + 6f), Accent);
        GUILayout.Space(6f);
        string suffix = string.Equals(name, id, StringComparison.Ordinal) ? string.Empty : $"  [{id}]";
        if (GUILayout.Button($"{(collapsed ? "▶" : "▼")}  {index + 1}.  {name}{suffix}", rowHeaderStyle))
        {
            collapsed = !collapsed;
            if (collapsed) collapsedPanelIds.Add(id);
            else collapsedPanelIds.Remove(id);
        }
        GUILayout.FlexibleSpace();
        if (IconButton("SceneViewOrtho", "定位场景实例"))
            PMR_UIFrameWorkPanelLocator.JumpToPanel(id, prefab.objectReferenceValue as GameObject);
        GUI.enabled = prefab.objectReferenceValue != null;
        if (IconButton("Prefab Icon", "定位 Prefab"))
        {
            Selection.activeObject = prefab.objectReferenceValue;
            EditorGUIUtility.PingObject(prefab.objectReferenceValue);
        }
        GUI.enabled = true;
        bool remove = IconButton("TreeEditor.Trash", "仅取消注册，不删除 Prefab") && ConfirmUnregister(id);
        EditorGUILayout.EndHorizontal();

        if (remove)
        {
            Undo.RecordObject(database, "Unregister PMR Panel");
            panels.DeleteArrayElementAtIndex(index);
            serializedDatabase.ApplyModifiedProperties();
            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssets();
            EditorGUILayout.EndVertical();
            return true;
        }

        if (!collapsed)
        {
            EditorGUILayout.Space(5f);
            EditorGUILayout.PropertyField(panelId, new GUIContent("Panel ID"));
            EditorGUILayout.PropertyField(panelName, new GUIContent("显示名称"));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("category"), new GUIContent("分类"));
            EditorGUILayout.PropertyField(prefab, new GUIContent("Prefab"));
            if (prefab.objectReferenceValue == null)
                EditorGUILayout.HelpBox("未绑定 Prefab，该面板运行时无法创建。", MessageType.Warning);
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("keepInstanceOnHide"), new GUIContent("隐藏后保留实例"));
        }
        EditorGUILayout.EndVertical();
        return false;
    }

    private static bool IconButton(string icon, string tooltip) =>
        GUILayout.Button(EditorGUIUtility.IconContent(icon, tooltip), EditorStyles.miniButton, GUILayout.Width(28f), GUILayout.Height(20f));

    private static bool IconToolbarButton(string icon, string tooltip) =>
        GUILayout.Button(EditorGUIUtility.IconContent(icon, tooltip), EditorStyles.toolbarButton, GUILayout.Width(28f));

    private bool MatchesSearch(string id, string name, string categoryLabel, string categoryName) =>
        string.IsNullOrWhiteSpace(searchFilter) ||
        id.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
        name.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
        categoryLabel.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
        categoryName.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool ConfirmUnregister(string id)
    {
        string label = string.IsNullOrWhiteSpace(id) ? "当前面板" : id;
        return EditorUtility.DisplayDialog("取消注册面板", $"确定取消注册 '{label}' 吗？\n\nPrefab 和场景对象不会被删除。", "取消注册", "返回");
    }

    private void SelectDatabase(PMR_Panel selected)
    {
        database = selected;
        serializedDatabase = database == null ? null : new SerializedObject(database);
    }

    private void LoadDatabase()
    {
        if (database == null) database = PMR_UIEditorPaths.FindPanelDatabase();
        serializedDatabase = database == null ? null : new SerializedObject(database);
    }

    private void CreateDatabase()
    {
        EnsureProjectDataFolder();
        database = ScriptableObject.CreateInstance<PMR_Panel>();
        AssetDatabase.CreateAsset(database, PMR_UIEditorPaths.DatabasePath);
        AssetDatabase.SaveAssets();
        SelectDatabase(database);
        Selection.activeObject = database;
    }

    private static void EnsureProjectDataFolder()
    {
        string[] parts = PMR_UIEditorPaths.ProjectDataRoot.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
