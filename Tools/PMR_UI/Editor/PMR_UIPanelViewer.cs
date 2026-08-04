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

    private GUIStyle titleStyle;
    private GUIStyle subtitleStyle;
    private GUIStyle cardHeaderStyle;
    private GUIStyle sectionStyle;

    [MenuItem("PMR_Framework/UI/UI面板配置")]
    public static void Open()
    {
        PMR_UIFrameWorkPanelViewer window = GetWindow<PMR_UIFrameWorkPanelViewer>("PMR 面板");
        window.minSize = new Vector2(420f, 500f);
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

    private void InitStyles()
    {
        if (titleStyle == null)
        {
            var labelColor = EditorStyles.label.normal.textColor;
            titleStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 14,
                richText = true,
                normal = { textColor = labelColor },
            };
            subtitleStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                normal = { textColor = labelColor },
            };
            cardHeaderStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                normal = { textColor = labelColor },
                padding = new RectOffset(8, 8, 6, 4),
            };
            sectionStyle = new GUIStyle(EditorStyles.helpBox)
            {
                padding = new RectOffset(10, 10, 8, 8),
                margin = new RectOffset(4, 4, 2, 6),
            };
        }
    }

    private void OnGUI()
    {
        InitStyles();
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

        DrawSearchBar();
        DrawSummary(panels.arraySize);

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        for (int i = 0; i < panels.arraySize; i++)
        {
            SerializedProperty entry = panels.GetArrayElementAtIndex(i);
            string panelId = entry.FindPropertyRelative("panelId").stringValue;
            string panelName = entry.FindPropertyRelative("panelName").stringValue;
            SerializedProperty prefab = entry.FindPropertyRelative("prefab");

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

    private void DrawSummary(int count)
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField($"已注册面板", titleStyle, GUILayout.Width(100f));
        EditorGUILayout.LabelField($"<color=#00BCD4><b>{count}</b></color>", titleStyle, GUILayout.Width(30f));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.Space(4);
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
        SerializedProperty layer = entry.FindPropertyRelative("layer");
        SerializedProperty isModal = entry.FindPropertyRelative("isModal");
        SerializedProperty stretchToFit = entry.FindPropertyRelative("stretchToFit");

        string pid = panelId.stringValue;
        bool isCollapsed = settings != null && settings.IsCollapsed(pid);

        EditorGUILayout.BeginVertical(sectionStyle);

        // 卡片头部 + 蓝色强调线
        var headerRect = EditorGUILayout.BeginHorizontal();
        EditorGUI.DrawRect(new Rect(headerRect.x, headerRect.y, 4f, EditorGUIUtility.singleLineHeight + 10f), new Color(0f, 0.74f, 0.83f));
        GUILayout.Space(8f);

        string foldIcon = isCollapsed ? "►" : "▼";
        string displayName = string.IsNullOrEmpty(panelName.stringValue) ? pid : panelName.stringValue;
        if (GUILayout.Button($"{foldIcon} #{index}  {displayName}  ({pid})", cardHeaderStyle))
        {
            isCollapsed = !isCollapsed;
            settings?.SetCollapsed(pid, isCollapsed);
        }

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("跳转", EditorStyles.miniButton, GUILayout.Width(45f)))
        {
            PMR_UIFrameWorkPanelLocator.JumpToPanel(pid, prefab.objectReferenceValue as GameObject);
        }

        if (GUILayout.Button("预制体", EditorStyles.miniButton, GUILayout.Width(55f)) && prefab.objectReferenceValue != null)
        {
            Selection.activeObject = prefab.objectReferenceValue;
            EditorGUIUtility.PingObject(prefab.objectReferenceValue);
        }

        if (GUILayout.Button("更新", EditorStyles.miniButton, GUILayout.Width(45f)))
        {
            UpdatePanelPrefab(panelId, panelName, prefab);
        }

        if (GUILayout.Button("X", EditorStyles.miniButton, GUILayout.Width(24f)))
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
            EditorGUILayout.Space(4);

            // 基本信息
            DrawSection("基本信息", () =>
            {
                EditorGUILayout.PropertyField(panelId, new GUIContent("Panel ID"));
                EditorGUILayout.PropertyField(panelName, new GUIContent("名称"));
                EditorGUILayout.PropertyField(prefab, new GUIContent("预制体"));
            });

            // 显示设置
            DrawSection("显示设置", () =>
            {
                EditorGUILayout.PropertyField(layer, new GUIContent("层级"));
                var noStretch = !stretchToFit.boolValue;
                noStretch = EditorGUILayout.Toggle(new GUIContent("不拉伸全屏"), noStretch);
                stretchToFit.boolValue = !noStretch;
                EditorGUILayout.PropertyField(isModal, new GUIContent("模态遮罩"));
                EditorGUILayout.PropertyField(keepInstanceOnHide, new GUIContent("隐藏时缓存"));
                EditorGUILayout.PropertyField(siblingIndex, new GUIContent("排序索引"));
            });
        }

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(2);
    }

    private void DrawSection(string title, System.Action drawContent)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        var rect = EditorGUILayout.BeginHorizontal();
        EditorGUI.DrawRect(new Rect(rect.x + 4, rect.y + 3, rect.width - 8, 1f), new Color(0.3f, 0.3f, 0.3f, 0.3f));
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.LabelField(title, subtitleStyle);
        EditorGUI.indentLevel++;
        drawContent();
        EditorGUI.indentLevel--;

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

        Undo.RecordObject(database, "Remove Panel Entry");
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

        Undo.RecordObject(database, "Update Panel Prefab");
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
