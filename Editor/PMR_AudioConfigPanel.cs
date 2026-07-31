using PMR;
using UnityEditor;
using UnityEngine;

public class PMR_AudioConfigPanel : EditorWindow
{
    private GUIStyle _titleStyle;
    private GUIStyle TitleStyle => _titleStyle ?? (_titleStyle = new GUIStyle(EditorStyles.boldLabel) { richText = true });
    private PMR_AudioConfig config;
    private SerializedObject serializedConfig;
    private Vector2 sfxScroll, bgmScroll;
    private string searchFilter = "";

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
        }
        serializedConfig = config != null ? new SerializedObject(config) : null;
    }

    private void OnGUI()
    {
        DrawToolbar();

        if (config == null)
        {
            EditorGUILayout.HelpBox("未找到 PMR_AudioConfig.asset, 请在 PMR_Framework/Audio Config 创建。", MessageType.Warning);
            return;
        }

        serializedConfig.Update();

        DrawSearchBar();

        // 左右分栏: SFX | BGM
        EditorGUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
        DrawSection("音效 (SFX)", "sfxClips", ref sfxScroll);
        GUILayout.Space(4f);
        DrawSection("背景音乐 (BGM)", "bgmClips", ref bgmScroll);
        EditorGUILayout.EndHorizontal();

        serializedConfig.ApplyModifiedProperties();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        EditorGUI.BeginChangeCheck();
        config = (PMR_AudioConfig)EditorGUILayout.ObjectField(config, typeof(PMR_AudioConfig), false);
        if (EditorGUI.EndChangeCheck())
            serializedConfig = config != null ? new SerializedObject(config) : null;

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
            searchFilter = "";
            GUI.FocusControl(null);
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawSection(string title, string propertyName, ref Vector2 scroll)
    {
        var prop = serializedConfig.FindProperty(propertyName);
        if (prop == null) return;

        EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        EditorGUILayout.LabelField($"<color=#E91E63>{title} ({prop.arraySize})</color>", TitleStyle);

        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));

        for (int i = prop.arraySize - 1; i >= 0; i--)
        {
            var entry = prop.GetArrayElementAtIndex(i);
            var clipId = entry.FindPropertyRelative("clipId");
            var clip = entry.FindPropertyRelative("clip");

            string cid = clipId.stringValue;
            string clipName = clip.objectReferenceValue != null ? clip.objectReferenceValue.name : "(空)";

            if (!string.IsNullOrEmpty(searchFilter))
            {
                if (!cid.ToLower().Contains(searchFilter.ToLower()) &&
                    !clipName.ToLower().Contains(searchFilter.ToLower()))
                    continue;
            }

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.PropertyField(clipId, new GUIContent("ID"));
            EditorGUILayout.PropertyField(clip, new GUIContent("Clip"));
            EditorGUILayout.EndVertical();
        }

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }
}
