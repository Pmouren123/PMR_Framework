using System;
using UnityEditor;
using UnityEngine;

public class PMR_UIFrameWorkPanelViewer : EditorWindow
{
    private static readonly Color Accent = new Color(0.18f, 0.58f, 0.78f);
    private PMR_Panel database;
    private SerializedObject serializedDatabase;
    private PMR_UIPanelViewerSettings settings;
    private Vector2 scrollPosition;
    private string searchFilter = string.Empty;
    private bool settingsLoaded;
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
    private static void OpenFromGameObjectMenu() => Open();

    private void OnEnable() { LoadSettings(); LoadDatabase(); }
    private void OnDisable() => SaveSettings();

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
        int visible = 0;
        for (int i = 0; i < panels.arraySize; i++)
        {
            var entry = panels.GetArrayElementAtIndex(i);
            string id = entry.FindPropertyRelative("panelId").stringValue ?? string.Empty;
            string name = entry.FindPropertyRelative("panelName").stringValue ?? string.Empty;
            if (!MatchesSearch(id, name)) continue;
            visible++;
            if (DrawPanelEntry(panels, i)) break;
        }
        if (visible == 0) EditorGUILayout.HelpBox("没有匹配的面板。", MessageType.Info);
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

    private bool DrawPanelEntry(SerializedProperty panels, int index)
    {
        var entry = panels.GetArrayElementAtIndex(index);
        var panelId = entry.FindPropertyRelative("panelId");
        var panelName = entry.FindPropertyRelative("panelName");
        var prefab = entry.FindPropertyRelative("prefab");
        string id = panelId.stringValue ?? string.Empty;
        string name = string.IsNullOrWhiteSpace(panelName.stringValue) ? id : panelName.stringValue;
        bool collapsed = settings != null && settings.IsCollapsed(id);

        EditorGUILayout.BeginVertical(rowStyle);
        Rect rect = EditorGUILayout.BeginHorizontal();
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3f, EditorGUIUtility.singleLineHeight + 6f), Accent);
        GUILayout.Space(6f);
        string suffix = string.Equals(name, id, StringComparison.Ordinal) ? string.Empty : $"  [{id}]";
        if (GUILayout.Button($"{(collapsed ? "▶" : "▼")}  {index + 1}.  {name}{suffix}", rowHeaderStyle))
        {
            collapsed = !collapsed;
            settings?.SetCollapsed(id, collapsed);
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
            EditorGUILayout.PropertyField(prefab, new GUIContent("Prefab"));
            if (prefab.objectReferenceValue == null)
                EditorGUILayout.HelpBox("未绑定 Prefab，该面板运行时无法创建。", MessageType.Warning);
            EditorGUILayout.Space(3f);
            EditorGUILayout.LabelField("显示行为", EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("layer"), new GUIContent("显示层级"));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("stretchToFit"), new GUIContent("拉伸至父节点"));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("isModal"), new GUIContent("使用模态遮罩"));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("keepInstanceOnHide"), new GUIContent("隐藏后保留实例"));
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("siblingIndex"), new GUIContent("兄弟节点索引", "-1 表示使用默认顺序"));
            EditorGUI.indentLevel--;
        }
        EditorGUILayout.EndVertical();
        return false;
    }

    private static bool IconButton(string icon, string tooltip) =>
        GUILayout.Button(EditorGUIUtility.IconContent(icon, tooltip), EditorStyles.miniButton, GUILayout.Width(28f), GUILayout.Height(20f));

    private static bool IconToolbarButton(string icon, string tooltip) =>
        GUILayout.Button(EditorGUIUtility.IconContent(icon, tooltip), EditorStyles.toolbarButton, GUILayout.Width(28f));

    private bool MatchesSearch(string id, string name) =>
        string.IsNullOrWhiteSpace(searchFilter) ||
        id.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
        name.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool ConfirmUnregister(string id)
    {
        string label = string.IsNullOrWhiteSpace(id) ? "当前面板" : id;
        return EditorUtility.DisplayDialog("取消注册面板", $"确定取消注册 '{label}' 吗？\n\nPrefab 和场景对象不会被删除。", "取消注册", "返回");
    }

    private void SelectDatabase(PMR_Panel selected)
    {
        database = selected;
        serializedDatabase = database == null ? null : new SerializedObject(database);
        if (database == null || settings == null) return;
        settings.databaseAssetGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(database));
        settings.Save();
    }

    private void LoadSettings()
    {
        if (settingsLoaded) return;
        settings = PMR_UIPanelViewerSettings.Instance;
        scrollPosition = settings.scrollPosition;
        searchFilter = settings.searchFilter;
        settingsLoaded = true;
    }

    private void SaveSettings()
    {
        if (settings == null) return;
        settings.scrollPosition = scrollPosition;
        settings.searchFilter = searchFilter;
        settings.Save();
    }

    private void LoadDatabase()
    {
        database = null;
        if (settings != null && !string.IsNullOrEmpty(settings.databaseAssetGuid))
        {
            string path = AssetDatabase.GUIDToAssetPath(settings.databaseAssetGuid);
            if (!string.IsNullOrEmpty(path)) database = AssetDatabase.LoadAssetAtPath<PMR_Panel>(path);
        }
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
