using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class PMR_UIFrameWorkPanelViewer : EditorWindow
{
    private static readonly Color Accent = new Color(0.18f, 0.58f, 0.78f);
    private static readonly Color GroupAccent = new Color(0.95f, 0.59f, 0.0f);
    private static readonly Color SelectedRow = new Color(0.24f, 0.49f, 0.91f, 0.28f);

    private PMR_Panel database;
    private SerializedObject serializedDatabase;
    private readonly HashSet<string> collapsedPanelNames = new HashSet<string>();
    private Vector2 groupScroll;
    private Vector2 panelScroll;
    private string searchFilter = string.Empty;
    private string selectedGroupKey = string.Empty;
    private float groupColumnWidth = 220f;
    private bool pendingCreateGroup;
    private string pendingDeleteGroup;
    private string pendingUnregisterPanel;
    private GUIStyle rowStyle;
    private GUIStyle rowHeaderStyle;
    private GUIStyle groupRowStyle;

    [MenuItem("PMR_Framework/UI/UI面板配置")]
    public static void Open()
    {
        var window = GetWindow<PMR_UIFrameWorkPanelViewer>("PMR 面板");
        window.minSize = new Vector2(720f, 420f);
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
        SerializedProperty panels = serializedDatabase.FindProperty("panels");
        SerializedProperty groups = serializedDatabase.FindProperty("editorGroups");
        DrawOverview(panels.arraySize, groups != null ? groups.arraySize : 0);
        DrawSearch();
        DrawSplitContent(panels, groups);
        if (serializedDatabase.targetObject != null)
            serializedDatabase.ApplyModifiedProperties();
        FlushPendingActions();
    }

    private void InitStyles()
    {
        if (rowStyle != null)
            return;

        rowStyle = new GUIStyle(EditorStyles.helpBox)
        {
            padding = new RectOffset(9, 9, 7, 8),
            margin = new RectOffset(4, 4, 2, 4)
        };
        rowHeaderStyle = new GUIStyle(EditorStyles.boldLabel)
        {
            fontSize = 11,
            padding = new RectOffset(4, 4, 3, 3)
        };
        groupRowStyle = new GUIStyle(EditorStyles.label)
        {
            fontSize = 12,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(6, 4, 4, 4)
        };
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        EditorGUI.BeginChangeCheck();
        var selected = (PMR_Panel)EditorGUILayout.ObjectField(database, typeof(PMR_Panel), false, GUILayout.MinWidth(220f));
        if (EditorGUI.EndChangeCheck())
            SelectDatabase(selected);
        GUILayout.FlexibleSpace();
        GUI.enabled = database != null;
        if (GUILayout.Button("新建分组", EditorStyles.toolbarButton, GUILayout.Width(72f)))
            pendingCreateGroup = true;
        GUI.enabled = true;
        if (IconToolbarButton("Refresh", "重新载入"))
            LoadDatabase();
        GUI.enabled = database != null;
        if (IconToolbarButton("d_Project", "在 Project 中定位数据库"))
        {
            Selection.activeObject = database;
            EditorGUIUtility.PingObject(database);
        }
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();
    }

    private void DrawOverview(int panelCount, int groupCount)
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("面板注册表", new GUIStyle(EditorStyles.boldLabel) { fontSize = 14 }, GUILayout.Width(100f));
        EditorGUILayout.LabelField($"{panelCount} 个面板", EditorStyles.miniLabel, GUILayout.Width(72f));
        EditorGUILayout.LabelField($"{groupCount} 个分组", EditorStyles.miniLabel, GUILayout.Width(72f));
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

    private void DrawSplitContent(SerializedProperty panels, SerializedProperty groups)
    {
        EditorGUILayout.BeginHorizontal();
        DrawGroupColumn(panels, groups);
        DrawSplitter();
        DrawPanelColumn(panels, groups);
        EditorGUILayout.EndHorizontal();
    }

    private void DrawGroupColumn(SerializedProperty panels, SerializedProperty groups)
    {
        groupColumnWidth = Mathf.Clamp(groupColumnWidth, 160f, 360f);
        EditorGUILayout.BeginVertical(GUILayout.Width(groupColumnWidth), GUILayout.ExpandHeight(true));
        EditorGUILayout.LabelField("分组", EditorStyles.boldLabel);
        groupScroll = EditorGUILayout.BeginScrollView(groupScroll);
        DrawGroupRow(panels, groups, string.Empty, PMR_UIEditorDialog.UngroupedLabel, false);
        if (groups != null)
        {
            for (int i = 0; i < groups.arraySize; i++)
            {
                string groupName = groups.GetArrayElementAtIndex(i).stringValue ?? string.Empty;
                if (string.IsNullOrWhiteSpace(groupName))
                    continue;
                if (!GroupMatchesSearch(groupName, panels, CollectPanelIndices(panels, groupName)))
                    continue;
                DrawGroupRow(panels, groups, groupName, groupName, true);
            }
        }

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawGroupRow(
        SerializedProperty panels,
        SerializedProperty groups,
        string groupKey,
        string displayName,
        bool canEdit)
    {
        List<int> indices = string.IsNullOrEmpty(groupKey)
            ? CollectUngroupedIndices(panels, groups)
            : CollectPanelIndices(panels, groupKey);
        bool selected = string.Equals(selectedGroupKey, groupKey, StringComparison.Ordinal);
        Rect row = EditorGUILayout.BeginHorizontal(GUILayout.Height(24f));
        if (Event.current.type == EventType.Repaint)
        {
            if (selected)
                EditorGUI.DrawRect(row, SelectedRow);
            EditorGUI.DrawRect(new Rect(row.x, row.y, 3f, row.height), GroupAccent);
        }

        GUILayout.Space(8f);
        if (GUILayout.Button(displayName, groupRowStyle, GUILayout.ExpandWidth(true)))
            selectedGroupKey = groupKey;

        EditorGUILayout.LabelField(indices.Count.ToString(), EditorStyles.miniLabel, GUILayout.Width(28f));
        GUI.enabled = canEdit;
        if (IconButton("TreeEditor.Trash", "删除分组，面板回到未分组") && canEdit)
            pendingDeleteGroup = groupKey;
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();
    }

    private void DrawSplitter()
    {
        Rect rect = GUILayoutUtility.GetRect(6f, 6f, GUILayout.Width(6f), GUILayout.ExpandHeight(true));
        EditorGUI.DrawRect(new Rect(rect.x + 2f, rect.y, 1f, rect.height), new Color(0f, 0f, 0f, 0.25f));
        EditorGUIUtility.AddCursorRect(rect, MouseCursor.ResizeHorizontal);
        Event current = Event.current;
        int controlId = GUIUtility.GetControlID(FocusType.Passive);
        switch (current.GetTypeForControl(controlId))
        {
            case EventType.MouseDown:
                if (rect.Contains(current.mousePosition))
                {
                    GUIUtility.hotControl = controlId;
                    current.Use();
                }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == controlId)
                {
                    groupColumnWidth = Mathf.Clamp(groupColumnWidth + current.delta.x, 160f, 360f);
                    current.Use();
                    Repaint();
                }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == controlId)
                {
                    GUIUtility.hotControl = 0;
                    current.Use();
                }
                break;
        }
    }

    private void DrawPanelColumn(SerializedProperty panels, SerializedProperty groups)
    {
        EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        string title = string.IsNullOrEmpty(selectedGroupKey)
            ? PMR_UIEditorDialog.UngroupedLabel
            : selectedGroupKey;
        bool canRename = !string.IsNullOrEmpty(selectedGroupKey);
        EditorGUILayout.BeginHorizontal();
        if (canRename)
        {
            int groupIndex = FindGroupIndex(groups, selectedGroupKey);
            EditorGUI.BeginChangeCheck();
            string renamed = EditorGUILayout.DelayedTextField(selectedGroupKey, EditorStyles.boldLabel);
            if (EditorGUI.EndChangeCheck() && groupIndex >= 0 && Event.current.type != EventType.Layout)
                RenameGroup(groups, panels, groupIndex, selectedGroupKey, renamed);
        }
        else
        {
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        List<int> indices = string.IsNullOrEmpty(selectedGroupKey)
            ? CollectUngroupedIndices(panels, groups)
            : CollectPanelIndices(panels, selectedGroupKey);

        panelScroll = EditorGUILayout.BeginScrollView(panelScroll);
        if (indices.Count == 0)
            EditorGUILayout.HelpBox("这个分组还没有面板。", MessageType.Info);

        for (int i = 0; i < indices.Count; i++)
            DrawPanelEntry(panels, groups, indices[i]);

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawPanelEntry(SerializedProperty panels, SerializedProperty groups, int index)
    {
        var entry = panels.GetArrayElementAtIndex(index);
        var panelName = entry.FindPropertyRelative("panelName");
        var prefab = entry.FindPropertyRelative("prefab");
        string name = panelName.stringValue ?? string.Empty;
        bool collapsed = collapsedPanelNames.Contains(name);

        EditorGUILayout.BeginVertical(rowStyle);
        EditorGUILayout.BeginHorizontal();
        EditorGUI.DrawRect(GUILayoutUtility.GetRect(3f, EditorGUIUtility.singleLineHeight + 4f, GUILayout.Width(3f)), Accent);
        GUILayout.Space(4f);
        if (GUILayout.Button($"{(collapsed ? "▶" : "▼")}  {name}", rowHeaderStyle))
        {
            collapsed = !collapsed;
            if (collapsed)
                collapsedPanelNames.Add(name);
            else
                collapsedPanelNames.Remove(name);
        }

        GUILayout.FlexibleSpace();
        if (IconButton("SceneViewOrtho", "定位场景实例"))
            PMR_UIFrameWorkPanelLocator.JumpToPanel(name, prefab.objectReferenceValue as GameObject);
        GUI.enabled = prefab.objectReferenceValue != null;
        if (IconButton("Prefab Icon", "定位 Prefab"))
        {
            Selection.activeObject = prefab.objectReferenceValue;
            EditorGUIUtility.PingObject(prefab.objectReferenceValue);
        }

        GUI.enabled = true;
        if (IconButton("TreeEditor.Trash", "仅取消注册，不删除 Prefab"))
            pendingUnregisterPanel = name;
        EditorGUILayout.EndHorizontal();

        if (!collapsed)
        {
            EditorGUILayout.Space(5f);
            EditorGUILayout.PropertyField(panelName, new GUIContent("面板名称"));
            DrawGroupPopup(entry, groups);
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("category"), new GUIContent("分类"));
            EditorGUILayout.PropertyField(prefab, new GUIContent("Prefab"));
            if (prefab.objectReferenceValue == null)
                EditorGUILayout.HelpBox("未绑定 Prefab，该面板运行时无法创建。", MessageType.Warning);
            EditorGUILayout.PropertyField(entry.FindPropertyRelative("keepInstanceOnHide"), new GUIContent("隐藏后保留实例"));
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawGroupPopup(SerializedProperty entry, SerializedProperty groups)
    {
        SerializedProperty groupProp = entry.FindPropertyRelative("editorGroup");
        if (groupProp == null)
            return;

        var options = new List<string> { PMR_UIEditorDialog.UngroupedLabel };
        if (groups != null)
        {
            for (int i = 0; i < groups.arraySize; i++)
            {
                string groupName = groups.GetArrayElementAtIndex(i).stringValue;
                if (!string.IsNullOrWhiteSpace(groupName))
                    options.Add(groupName);
            }
        }

        string current = groupProp.stringValue ?? string.Empty;
        int selected = 0;
        if (!string.IsNullOrWhiteSpace(current))
        {
            int found = options.IndexOf(current);
            selected = found >= 0 ? found : 0;
        }

        int next = EditorGUILayout.Popup("编辑器分组", selected, options.ToArray());
        if (next == selected)
            return;

        groupProp.stringValue = next <= 0 ? string.Empty : options[next];
        selectedGroupKey = groupProp.stringValue;
    }

    private void FlushPendingActions()
    {
        bool createGroup = pendingCreateGroup;
        string deleteGroup = pendingDeleteGroup;
        string unregisterPanel = pendingUnregisterPanel;
        pendingCreateGroup = false;
        pendingDeleteGroup = null;
        pendingUnregisterPanel = null;

        if (!createGroup && string.IsNullOrEmpty(deleteGroup) && string.IsNullOrEmpty(unregisterPanel))
            return;

        EditorApplication.delayCall += () =>
        {
            if (this == null)
                return;
            if (createGroup)
                CreateGroup();
            if (!string.IsNullOrEmpty(deleteGroup) && ConfirmDeleteGroup(deleteGroup))
                DeleteSelectedGroup(deleteGroup);
            if (!string.IsNullOrEmpty(unregisterPanel) && ConfirmUnregister(unregisterPanel))
                UnregisterPanel(unregisterPanel);
            Repaint();
        };
    }

    private void CreateGroup()
    {
        if (database == null)
            return;

        serializedDatabase = new SerializedObject(database);
        SerializedProperty groups = serializedDatabase.FindProperty("editorGroups");
        if (groups == null)
            return;

        if (!PMR_UIEditorDialog.TryAskGroupName(ReadGroupNames(groups), out string groupName))
            return;

        Undo.RecordObject(database, "Create PMR Panel Group");
        groups.arraySize++;
        groups.GetArrayElementAtIndex(groups.arraySize - 1).stringValue = groupName;
        serializedDatabase.ApplyModifiedProperties();
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        selectedGroupKey = groupName;
    }

    private void DeleteSelectedGroup(string groupName)
    {
        if (database == null || string.IsNullOrEmpty(groupName))
            return;

        serializedDatabase = new SerializedObject(database);
        SerializedProperty groups = serializedDatabase.FindProperty("editorGroups");
        SerializedProperty panels = serializedDatabase.FindProperty("panels");
        int groupIndex = FindGroupIndex(groups, groupName);
        if (groupIndex < 0)
            return;

        DeleteGroup(groups, panels, groupIndex, groupName);
    }

    private void UnregisterPanel(string panelName)
    {
        if (database == null || string.IsNullOrWhiteSpace(panelName))
            return;

        Undo.RecordObject(database, "Unregister PMR Panel");
        database.Remove(panelName);
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        serializedDatabase = new SerializedObject(database);
    }

    private bool RenameGroup(
        SerializedProperty groups,
        SerializedProperty panels,
        int groupIndex,
        string oldName,
        string newName)
    {
        newName = newName != null ? newName.Trim() : string.Empty;
        if (string.Equals(oldName, newName, StringComparison.Ordinal))
            return false;
        if (string.IsNullOrWhiteSpace(newName))
        {
            EditorUtility.DisplayDialog("重命名分组", "分组名称不能为空。", "知道了");
            return false;
        }

        if (ContainsGroup(groups, newName))
        {
            EditorUtility.DisplayDialog("重命名分组", $"分组 '{newName}' 已经存在。", "知道了");
            return false;
        }

        Undo.RecordObject(database, "Rename PMR Panel Group");
        groups.GetArrayElementAtIndex(groupIndex).stringValue = newName;
        for (int i = 0; i < panels.arraySize; i++)
        {
            SerializedProperty groupProp = panels.GetArrayElementAtIndex(i).FindPropertyRelative("editorGroup");
            if (groupProp != null && string.Equals(groupProp.stringValue, oldName, StringComparison.Ordinal))
                groupProp.stringValue = newName;
        }

        serializedDatabase.ApplyModifiedProperties();
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        selectedGroupKey = newName;
        return true;
    }

    private void DeleteGroup(SerializedProperty groups, SerializedProperty panels, int groupIndex, string groupName)
    {
        Undo.RecordObject(database, "Delete PMR Panel Group");
        for (int i = 0; i < panels.arraySize; i++)
        {
            SerializedProperty groupProp = panels.GetArrayElementAtIndex(i).FindPropertyRelative("editorGroup");
            if (groupProp != null && string.Equals(groupProp.stringValue, groupName, StringComparison.Ordinal))
                groupProp.stringValue = string.Empty;
        }

        groups.DeleteArrayElementAtIndex(groupIndex);
        serializedDatabase.ApplyModifiedProperties();
        EditorUtility.SetDirty(database);
        AssetDatabase.SaveAssets();
        if (string.Equals(selectedGroupKey, groupName, StringComparison.Ordinal))
            selectedGroupKey = string.Empty;
    }

    private List<int> CollectPanelIndices(SerializedProperty panels, string groupName)
    {
        var indices = new List<int>();
        for (int i = 0; i < panels.arraySize; i++)
        {
            var entry = panels.GetArrayElementAtIndex(i);
            if (!string.Equals(ReadEditorGroup(entry), groupName, StringComparison.Ordinal))
                continue;
            if (!PanelMatchesSearch(entry, groupName))
                continue;
            indices.Add(i);
        }

        return indices;
    }

    private List<int> CollectUngroupedIndices(SerializedProperty panels, SerializedProperty groups)
    {
        var indices = new List<int>();
        for (int i = 0; i < panels.arraySize; i++)
        {
            var entry = panels.GetArrayElementAtIndex(i);
            string groupName = ReadEditorGroup(entry);
            if (!string.IsNullOrWhiteSpace(groupName) && ContainsGroup(groups, groupName))
                continue;
            if (!PanelMatchesSearch(entry, PMR_UIEditorDialog.UngroupedLabel))
                continue;
            indices.Add(i);
        }

        return indices;
    }

    private static List<string> ReadGroupNames(SerializedProperty groups)
    {
        var names = new List<string>();
        if (groups == null)
            return names;

        for (int i = 0; i < groups.arraySize; i++)
        {
            string groupName = groups.GetArrayElementAtIndex(i).stringValue;
            if (!string.IsNullOrWhiteSpace(groupName))
                names.Add(groupName);
        }

        return names;
    }

    private static int FindGroupIndex(SerializedProperty groups, string groupName)
    {
        if (groups == null || string.IsNullOrWhiteSpace(groupName))
            return -1;

        for (int i = 0; i < groups.arraySize; i++)
        {
            if (string.Equals(groups.GetArrayElementAtIndex(i).stringValue, groupName, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private static bool ContainsGroup(SerializedProperty groups, string groupName)
    {
        return FindGroupIndex(groups, groupName) >= 0;
    }

    private static string ReadEditorGroup(SerializedProperty entry)
    {
        SerializedProperty group = entry.FindPropertyRelative("editorGroup");
        return group == null ? string.Empty : group.stringValue ?? string.Empty;
    }

    private bool GroupMatchesSearch(string groupName, SerializedProperty panels, List<int> indices)
    {
        if (string.IsNullOrWhiteSpace(searchFilter))
            return true;
        if (groupName.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        return indices.Count > 0;
    }

    private bool PanelMatchesSearch(SerializedProperty entry, string groupName)
    {
        if (string.IsNullOrWhiteSpace(searchFilter))
            return true;

        string name = entry.FindPropertyRelative("panelName").stringValue ?? string.Empty;
        PMR.PMR_PanelCategory category = ReadCategory(entry);
        string label = PMR.PMR_PanelCategoryUtil.DisplayName(category);
        return name.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
               label.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
               category.ToString().IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
               groupName.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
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

    private static bool IconButton(string icon, string tooltip) =>
        GUILayout.Button(EditorGUIUtility.IconContent(icon, tooltip), EditorStyles.miniButton, GUILayout.Width(28f), GUILayout.Height(20f));

    private static bool IconToolbarButton(string icon, string tooltip) =>
        GUILayout.Button(EditorGUIUtility.IconContent(icon, tooltip), EditorStyles.toolbarButton, GUILayout.Width(28f));

    private static bool ConfirmUnregister(string panelName)
    {
        string label = string.IsNullOrWhiteSpace(panelName) ? "当前面板" : panelName;
        return EditorUtility.DisplayDialog("取消注册面板", $"确定取消注册 '{label}' 吗？\n\nPrefab 和场景对象不会被删除。", "取消注册", "返回");
    }

    private static bool ConfirmDeleteGroup(string groupName)
    {
        return EditorUtility.DisplayDialog(
            "删除分组",
            $"确定删除分组 '{groupName}' 吗？\n\n面板不会被取消注册，只会回到未分组。",
            "删除分组",
            "返回");
    }

    private void SelectDatabase(PMR_Panel selected)
    {
        database = selected;
        serializedDatabase = database == null ? null : new SerializedObject(database);
        selectedGroupKey = string.Empty;
    }

    private void LoadDatabase()
    {
        if (database == null)
            database = PMR_UIEditorPaths.FindPanelDatabase();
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
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
