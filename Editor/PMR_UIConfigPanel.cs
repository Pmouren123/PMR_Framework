using UnityEditor;
using UnityEngine;

public class PMR_UIConfigPanel : EditorWindow
{
    private GUIStyle _titleStyle;
    private GUIStyle TitleStyle => _titleStyle ?? (_titleStyle = new GUIStyle(EditorStyles.boldLabel) { richText = true });
    private PMR_Panel database;
    private SerializedObject serializedDatabase;
    private Vector2 scrollPosition;
    private string searchFilter = "";

    [MenuItem("PMR_Framework/UI/UI管理器")]
    public static void Open()
    {
        var window = GetWindow<PMR_UIConfigPanel>("UI配置");
        window.LoadDatabase();
        window.Show();
    }

    private void OnEnable()
    {
        LoadDatabase();
    }

    private void LoadDatabase()
    {
        string[] guids = AssetDatabase.FindAssets("t:PMR_Panel");
        if (guids.Length > 0)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            database = AssetDatabase.LoadAssetAtPath<PMR_Panel>(path);
        }
        serializedDatabase = database != null ? new SerializedObject(database) : null;
    }

    private void OnGUI()
    {
        DrawToolbar();

        if (database == null)
        {
            EditorGUILayout.HelpBox("未找到 PMR_Panel.asset, 请在 PMR_Framework/Panel Database 创建。", MessageType.Warning);
            return;
        }

        serializedDatabase.Update();
        var panels = serializedDatabase.FindProperty("panels");

        DrawSearchBar();
        EditorGUILayout.LabelField($"<color=#00BCD4>已注册面板: {panels.arraySize}</color>", TitleStyle);

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));

        for (int i = 0; i < panels.arraySize; i++)
        {
            var entry = panels.GetArrayElementAtIndex(i);
            var panelId = entry.FindPropertyRelative("panelId");
            var panelName = entry.FindPropertyRelative("panelName");

            string pid = panelId.stringValue;
            string pname = panelName.stringValue;

            if (!string.IsNullOrEmpty(searchFilter))
            {
                if (!pid.ToLower().Contains(searchFilter.ToLower()) &&
                    !pname.ToLower().Contains(searchFilter.ToLower()))
                    continue;
            }

            DrawPanelEntry(entry);
        }

        EditorGUILayout.EndScrollView();
        serializedDatabase.ApplyModifiedProperties();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        EditorGUI.BeginChangeCheck();
        database = (PMR_Panel)EditorGUILayout.ObjectField(database, typeof(PMR_Panel), false);
        if (EditorGUI.EndChangeCheck())
            serializedDatabase = database != null ? new SerializedObject(database) : null;

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("选中配置", EditorStyles.toolbarButton, GUILayout.Width(80f)) && database != null)
        {
            Selection.activeObject = database;
            EditorGUIUtility.PingObject(database);
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawSearchBar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        searchFilter = EditorGUILayout.TextField("搜索", searchFilter, EditorStyles.toolbarSearchField);
        if (GUILayout.Button("X", EditorStyles.toolbarButton, GUILayout.Width(22f)))
        {
            searchFilter = "";
            GUI.FocusControl(null);
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawPanelEntry(SerializedProperty entry)
    {
        var panelId = entry.FindPropertyRelative("panelId");
        var panelName = entry.FindPropertyRelative("panelName");
        var prefab = entry.FindPropertyRelative("prefab");
        var keepInstanceOnHide = entry.FindPropertyRelative("keepInstanceOnHide");
        var layer = entry.FindPropertyRelative("layer");
        var isModal = entry.FindPropertyRelative("isModal");

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField(panelName.stringValue, EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(panelId, new GUIContent("Panel ID"));
        EditorGUILayout.PropertyField(panelName, new GUIContent("面板名称"));
        EditorGUILayout.PropertyField(prefab, new GUIContent("预制体"));
        EditorGUILayout.PropertyField(keepInstanceOnHide, new GUIContent("隐藏时保留实例"));
        EditorGUILayout.PropertyField(layer, new GUIContent("面板层级"));
        EditorGUILayout.PropertyField(isModal, new GUIContent("模态"));
        EditorGUILayout.EndVertical();
    }
}
