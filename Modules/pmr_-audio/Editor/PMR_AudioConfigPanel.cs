using PMR;
using UnityEditor;
using UnityEngine;

public class PMR_AudioConfigPanel : EditorWindow
{
    private GUIStyle titleStyle;
    private GUIStyle groupStyle;
    private PMR_AudioConfig config;
    private SerializedObject serializedConfig;
    private Vector2 sfxScroll;
    private Vector2 bgmScroll;
    private string searchFilter = string.Empty;

    private GUIStyle TitleStyle => titleStyle ?? (titleStyle = new GUIStyle(EditorStyles.boldLabel) { richText = true });
    private GUIStyle GroupStyle => groupStyle ?? (groupStyle = new GUIStyle(EditorStyles.foldoutHeader) { fontStyle = FontStyle.Bold });

    [MenuItem("PMR_Framework/Audio/音频配置")]
    public static void Open()
    {
        var window = GetWindow<PMR_AudioConfigPanel>("音频配置");
        window.LoadConfig();
        window.Show();
    }

    private void OnEnable()
    {
        LoadConfig();
    }

    private void LoadConfig()
    {
        string[] guids = AssetDatabase.FindAssets("t:PMR_AudioConfig");
        if (guids.Length > 0)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            config = AssetDatabase.LoadAssetAtPath<PMR_AudioConfig>(path);
            config?.EnsureGroupsFromLegacyLists();
            if (config != null)
                EditorUtility.SetDirty(config);
        }

        serializedConfig = config != null ? new SerializedObject(config) : null;
    }

    private void OnGUI()
    {
        DrawToolbar();

        if (config == null)
        {
            EditorGUILayout.HelpBox("未找到 PMR_AudioConfig.asset，请通过 Create/PMR_Framework/Audio Config 创建。", MessageType.Warning);
            return;
        }

        serializedConfig.Update();
        DrawSearchBar();

        EditorGUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
        DrawGroupSection("音效 Groups (SFX)", "sfxGroups", ref sfxScroll, PMR_AudioConfig.DefaultSFXGroupName);
        GUILayout.Space(6f);
        DrawGroupSection("背景音乐 Groups (BGM)", "bgmGroups", ref bgmScroll, PMR_AudioConfig.DefaultBGMGroupName);
        EditorGUILayout.EndHorizontal();

        if (serializedConfig.ApplyModifiedProperties())
        {
            config.EnsureGroupsFromLegacyLists();
            EditorUtility.SetDirty(config);
        }
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        EditorGUI.BeginChangeCheck();
        config = (PMR_AudioConfig)EditorGUILayout.ObjectField(config, typeof(PMR_AudioConfig), false);
        if (EditorGUI.EndChangeCheck())
        {
            config?.EnsureGroupsFromLegacyLists();
            serializedConfig = config != null ? new SerializedObject(config) : null;
        }

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("选中配置", EditorStyles.toolbarButton, GUILayout.Width(80f)) && config != null)
        {
            Selection.activeObject = config;
            EditorGUIUtility.PingObject(config);
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawSearchBar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        searchFilter = EditorGUILayout.TextField("搜索", searchFilter, EditorStyles.toolbarSearchField);
        if (GUILayout.Button("X", EditorStyles.toolbarButton, GUILayout.Width(22f)))
        {
            searchFilter = string.Empty;
            GUI.FocusControl(null);
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawGroupSection(string title, string propertyName, ref Vector2 scroll, string defaultGroupName)
    {
        var groups = serializedConfig.FindProperty(propertyName);
        if (groups == null) return;

        EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField($"<color=#E91E63>{title} ({groups.arraySize})</color>", TitleStyle);
        if (GUILayout.Button("+ Group", GUILayout.Width(82f)))
            AddGroup(groups, defaultGroupName);
        EditorGUILayout.EndHorizontal();

        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));

        for (int i = 0; i < groups.arraySize; i++)
        {
            var group = groups.GetArrayElementAtIndex(i);
            DrawGroup(groups, group, i);
        }

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawGroup(SerializedProperty groups, SerializedProperty group, int index)
    {
        var groupId = group.FindPropertyRelative("groupId");
        var groupName = group.FindPropertyRelative("groupName");
        var entries = group.FindPropertyRelative("entries");
        string label = string.IsNullOrWhiteSpace(groupName.stringValue) ? groupId.stringValue : groupName.stringValue;
        if (string.IsNullOrWhiteSpace(label))
            label = "New Group";

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUILayout.BeginHorizontal();
        group.isExpanded = EditorGUILayout.Foldout(group.isExpanded, $"{label} ({entries.arraySize})", true, GroupStyle);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("+ Clip", GUILayout.Width(58f)))
            entries.InsertArrayElementAtIndex(entries.arraySize);
        if (GUILayout.Button("Delete", GUILayout.Width(58f)))
        {
            groups.DeleteArrayElementAtIndex(index);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
            return;
        }
        EditorGUILayout.EndHorizontal();

        if (group.isExpanded)
        {
            EditorGUILayout.PropertyField(groupId, new GUIContent("Group ID"));
            EditorGUILayout.PropertyField(groupName, new GUIContent("Group Name"));

            EditorGUILayout.Space(2f);
            DrawEntries(entries);
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawEntries(SerializedProperty entries)
    {
        for (int i = entries.arraySize - 1; i >= 0; i--)
        {
            var entry = entries.GetArrayElementAtIndex(i);
            var clipId = entry.FindPropertyRelative("clipId");
            var clipName = entry.FindPropertyRelative("clipName");
            var clip = entry.FindPropertyRelative("clip");

            if (!MatchesSearch(clipId, clipName, clip))
                continue;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Clip {i + 1}", EditorStyles.boldLabel);
            if (GUILayout.Button("Delete", GUILayout.Width(58f)))
            {
                entries.DeleteArrayElementAtIndex(i);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                continue;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.PropertyField(clipId, new GUIContent("ID"));
            EditorGUILayout.PropertyField(clipName, new GUIContent("Name"));
            EditorGUILayout.PropertyField(clip, new GUIContent("Clip"));
            EditorGUILayout.EndVertical();
        }
    }

    private bool MatchesSearch(SerializedProperty clipId, SerializedProperty clipName, SerializedProperty clip)
    {
        if (string.IsNullOrWhiteSpace(searchFilter))
            return true;

        string filter = searchFilter.Trim().ToLowerInvariant();
        string id = clipId.stringValue ?? string.Empty;
        string name = clipName.stringValue ?? string.Empty;
        string assetName = clip.objectReferenceValue != null ? clip.objectReferenceValue.name : string.Empty;

        return id.ToLowerInvariant().Contains(filter) ||
               name.ToLowerInvariant().Contains(filter) ||
               assetName.ToLowerInvariant().Contains(filter);
    }

    private static void AddGroup(SerializedProperty groups, string defaultGroupName)
    {
        int index = groups.arraySize;
        groups.InsertArrayElementAtIndex(index);
        var group = groups.GetArrayElementAtIndex(index);

        string name = index == 0 ? defaultGroupName : $"{defaultGroupName} {index + 1}";
        group.FindPropertyRelative("groupId").stringValue = name;
        group.FindPropertyRelative("groupName").stringValue = name;
        group.FindPropertyRelative("entries").ClearArray();
        group.isExpanded = true;
    }
}
