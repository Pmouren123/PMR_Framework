using UnityEditor;
using UnityEngine;

public class PMR_UIFrameWorkPanelViewer : EditorWindow
{
    private const string DefaultDatabasePath = "Assets/pmr_-framework/Tools/PMR_UI/Resources/PMR_Panel.asset";

    private PMR_Panel database;
    private SerializedObject serializedDatabase;
    private PMR_UIPanelViewerSettings settings;

    private Vector2 scrollPosition;
    private string searchFilter = "";
    private bool settingsLoaded;

    [MenuItem(PMR_UIEditorPaths.WindowMenuRoot + "/已注册面板")]
    public static void Open()
    {
        PMR_UIFrameWorkPanelViewer window = GetWindow<PMR_UIFrameWorkPanelViewer>("PMR 面板");
        window.LoadDatabase();
        window.Show();
    }

    [MenuItem(PMR_UIEditorPaths.GameObjectMenuRoot + "/查看已注册面板", false, -98)]
    private static void OpenFromGameObjectMenu()
    {
        Open();
    }

    private void OnEnable()
    {
        LoadSettings();
        LoadDatabase();
    }

    private void OnDisable()
    {
        SaveSettings();
    }

    private void OnGUI()
    {
        DrawToolbar();

        if (database == null)
        {
            EditorGUILayout.HelpBox("没有找到 PMR_Panel.asset。", MessageType.Warning);
            if (GUILayout.Button("创建 PMR_Panel.asset"))
            {
                CreateDatabase();
            }

            return;
        }

        serializedDatabase.Update();
        SerializedProperty panels = serializedDatabase.FindProperty("panels");

        EditorGUILayout.Space(4f);
        DrawSearchBar();
        EditorGUILayout.LabelField($"已注册面板数量：{panels.arraySize}", EditorStyles.boldLabel);

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        for (int i = 0; i < panels.arraySize; i++)
        {
            SerializedProperty entry = panels.GetArrayElementAtIndex(i);
            string panelId = entry.FindPropertyRelative("panelId").stringValue;
            string panelName = entry.FindPropertyRelative("panelName").stringValue;

            // 搜索过滤
            if (!string.IsNullOrEmpty(searchFilter))
            {
                if (!panelId.Contains(searchFilter) && !panelName.Contains(searchFilter))
                    continue;
            }

            DrawPanelEntry(panels, i);
        }
        EditorGUILayout.EndScrollView();

        serializedDatabase.ApplyModifiedProperties();
    }

    private void DrawSearchBar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        searchFilter = EditorGUILayout.TextField("搜索", searchFilter, EditorStyles.toolbarSearchField);
        if (GUILayout.Button("", EditorStyles.toolbarButton, GUILayout.Width(20f)))
        {
            searchFilter = "";
            GUI.FocusControl(null);
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        EditorGUI.BeginChangeCheck();
        database = (PMR_Panel)EditorGUILayout.ObjectField(database, typeof(PMR_Panel), false, GUILayout.MinWidth(220f));
        if (EditorGUI.EndChangeCheck())
        {
            serializedDatabase = database == null ? null : new SerializedObject(database);
            if (database != null && settings != null)
            {
                settings.databaseAssetGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(database));
                settings.Save();
            }
        }

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(70f)))
        {
            LoadDatabase();
        }

        if (GUILayout.Button("选中数据", EditorStyles.toolbarButton, GUILayout.Width(90f)) && database != null)
        {
            Selection.activeObject = database;
            EditorGUIUtility.PingObject(database);
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawPanelEntry(SerializedProperty panels, int index)
    {
        SerializedProperty entry = panels.GetArrayElementAtIndex(index);
        SerializedProperty panelId = entry.FindPropertyRelative("panelId");
        SerializedProperty panelName = entry.FindPropertyRelative("panelName");
        SerializedProperty prefab = entry.FindPropertyRelative("prefab");
        SerializedProperty keepInstanceOnHide = entry.FindPropertyRelative("keepInstanceOnHide");
        SerializedProperty siblingIndex = entry.FindPropertyRelative("siblingIndex");

        string pid = panelId.stringValue;
        bool isCollapsed = settings != null && settings.IsCollapsed(pid);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        // 可折叠标题栏
        EditorGUILayout.BeginHorizontal();

        string foldIcon = isCollapsed ? "►" : "▼";
        if (GUILayout.Button($"{foldIcon} {panelName.stringValue} ({pid})", EditorStyles.label))
        {
            isCollapsed = !isCollapsed;
            settings?.SetCollapsed(pid, isCollapsed);
        }

        if (GUILayout.Button("跳转", GUILayout.Width(55f)))
        {
            PMR_UIFrameWorkPanelLocator.JumpToPanel(pid, prefab.objectReferenceValue as GameObject);
        }

        if (GUILayout.Button("选中预制体", GUILayout.Width(95f)) && prefab.objectReferenceValue != null)
        {
            Selection.activeObject = prefab.objectReferenceValue;
            EditorGUIUtility.PingObject(prefab.objectReferenceValue);
        }

        if (GUILayout.Button("更新Prefab", GUILayout.Width(90f)))
        {
            UpdatePanelPrefab(panelId, panelName, prefab);
        }

        if (GUILayout.Button("移除", GUILayout.Width(70f)))
        {
            if (!RemovePanelEntry(panels, index, panelId, prefab))
            {
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                return;
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
            return;
        }

        EditorGUILayout.EndHorizontal();

        if (!isCollapsed)
        {
            EditorGUILayout.PropertyField(panelId, new GUIContent("面板ID"));
            EditorGUILayout.PropertyField(panelName, new GUIContent("面板名称"));
            EditorGUILayout.PropertyField(prefab, new GUIContent("预制体"));
            EditorGUILayout.PropertyField(keepInstanceOnHide, new GUIContent("隐藏时保留实例"));
            EditorGUILayout.PropertyField(siblingIndex, new GUIContent("层级索引"));
        }

        EditorGUILayout.EndVertical();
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

    private bool RemovePanelEntry(SerializedProperty panels, int index, SerializedProperty panelId, SerializedProperty prefab)
    {
        GameObject prefabAsset = prefab.objectReferenceValue as GameObject;
        string prefabPath = prefabAsset == null ? null : AssetDatabase.GetAssetPath(prefabAsset);
        string panelLabel = string.IsNullOrWhiteSpace(panelId.stringValue) ? "当前面板" : panelId.stringValue;
        string message = string.IsNullOrWhiteSpace(prefabPath)
            ? $"确定移除 '{panelLabel}' 吗？当前项没有可删除的Prefab资产。"
            : $"确定移除 '{panelLabel}' 并删除Prefab资产吗？\n{prefabPath}";

        if (!EditorUtility.DisplayDialog("移除面板", message, "移除", "取消"))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(prefabPath) && !AssetDatabase.DeleteAsset(prefabPath))
        {
            EditorUtility.DisplayDialog("移除面板", $"Prefab删除失败，已取消移除面板。\n{prefabPath}", "知道了");
            return false;
        }

        panels.DeleteArrayElementAtIndex(index);
        serializedDatabase.ApplyModifiedProperties();
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return true;
    }

    private void UpdatePanelPrefab(SerializedProperty panelId, SerializedProperty panelName, SerializedProperty prefab)
    {
        GameObject currentPrefab = prefab.objectReferenceValue as GameObject;
        if (currentPrefab == null)
        {
            EditorUtility.DisplayDialog("更新Prefab", "当前面板没有绑定Prefab，无法确定要更新的目标资产。", "知道了");
            return;
        }

        GameObject source = PMR_UIFrameWorkPanelLocator.FindSceneInstance(panelId.stringValue, currentPrefab);
        if (source == null)
        {
            EditorUtility.DisplayDialog("更新Prefab", "没有在当前层级中找到这个面板实例，无法更新Prefab。", "知道了");
            return;
        }

        string prefabPath = AssetDatabase.GetAssetPath(currentPrefab);
        if (string.IsNullOrWhiteSpace(prefabPath))
        {
            EditorUtility.DisplayDialog("更新Prefab", "当前绑定对象不是项目中的Prefab资产。", "知道了");
            return;
        }

        if (!EditorUtility.DisplayDialog("更新Prefab", $"确定用当前选中的 '{source.name}' 覆盖更新 '{prefabPath}' 吗？", "更新", "取消"))
        {
            return;
        }

        GameObject updatedPrefab = PrefabUtility.SaveAsPrefabAsset(source, prefabPath);
        if (updatedPrefab == null)
        {
            EditorUtility.DisplayDialog("更新Prefab", "Prefab更新失败，请检查控制台错误。", "知道了");
            return;
        }

        prefab.objectReferenceValue = updatedPrefab;
        panelName.stringValue = source.name;
        serializedDatabase.ApplyModifiedProperties();
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorGUIUtility.PingObject(updatedPrefab);
    }

    private void LoadDatabase()
    {
        // 优先用SO记住的guid恢复上次选中的database
        if (settings != null && !string.IsNullOrEmpty(settings.databaseAssetGuid))
        {
            string path = AssetDatabase.GUIDToAssetPath(settings.databaseAssetGuid);
            if (!string.IsNullOrEmpty(path))
            {
                database = AssetDatabase.LoadAssetAtPath<PMR_Panel>(path);
            }
        }

        // 回退默认路径
        if (database == null)
        {
            database = AssetDatabase.LoadAssetAtPath<PMR_Panel>(DefaultDatabasePath);
        }

        serializedDatabase = database == null ? null : new SerializedObject(database);
    }

    private void CreateDatabase()
    {
        database = ScriptableObject.CreateInstance<PMR_Panel>();
        AssetDatabase.CreateAsset(database, DefaultDatabasePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        serializedDatabase = new SerializedObject(database);
        Selection.activeObject = database;

        if (settings != null)
        {
            settings.databaseAssetGuid = AssetDatabase.AssetPathToGUID(DefaultDatabasePath);
            settings.Save();
        }
    }
}
