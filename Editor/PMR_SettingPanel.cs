using PMR;
using UnityEditor;
using UnityEngine;

public class PMR_SettingPanel : EditorWindow
{
    private PMR_Setting setting;
    private SerializedObject serializedSetting;
    private Vector2 scrollPosition;

    [MenuItem("PMR_Framework/全局设置面板")]
    public static void Open()
    {
        var window = GetWindow<PMR_SettingPanel>("全局设置");
        window.LoadSetting();
        window.Show();
    }

    private void OnEnable()
    {
        LoadSetting();
    }

    private void LoadSetting()
    {
        string[] guids = AssetDatabase.FindAssets("t:PMR_Setting");
        if (guids.Length > 0)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            setting = AssetDatabase.LoadAssetAtPath<PMR_Setting>(path);
        }
        serializedSetting = setting != null ? new SerializedObject(setting) : null;
    }

    private void OnGUI()
    {
        DrawToolbar();

        if (setting == null)
        {
            EditorGUILayout.HelpBox("未找到 PMR_Setting.asset, 请在 PMR_Framework/Setting 创建。", MessageType.Warning);
            return;
        }

        serializedSetting.Update();

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

        DrawSection("核心模块");
        DrawProperty("enableModelMgr", "启用 ModelMgr");
        DrawProperty("enableSystemMgr", "启用 SystemMgr");

        EditorGUILayout.Space(8f);
        DrawSection("框架事件");
        DrawProperty("enableFrameworkEvents", "启用框架事件");

        EditorGUILayout.Space(8f);
        DrawSection("服务器模式 (HTTP/WebSocket)");
        DrawProperty("enableServerNet", "启用服务器联网");

        EditorGUILayout.Space(8f);
        DrawSection("局域网联机 (Host/Client)");
        DrawProperty("enableLocalNet", "启用局域网联机");
        DrawProperty("transportMode", "传输模式");

        EditorGUILayout.Space(8f);
        DrawSection("音频");
        DrawProperty("enableAudio", "启用音频模块");

        EditorGUILayout.Space(8f);
        DrawSection("资源库");
        DrawProperty("inventory", "Inventory");

        EditorGUILayout.EndScrollView();
        serializedSetting.ApplyModifiedProperties();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        EditorGUI.BeginChangeCheck();
        setting = (PMR_Setting)EditorGUILayout.ObjectField(setting, typeof(PMR_Setting), false);
        if (EditorGUI.EndChangeCheck())
        {
            serializedSetting = setting != null ? new SerializedObject(setting) : null;
        }

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("选中配置", EditorStyles.toolbarButton, GUILayout.Width(80f)) && setting != null)
        {
            Selection.activeObject = setting;
            EditorGUIUtility.PingObject(setting);
        }

        if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(60f)))
        {
            LoadSetting();
        }

        EditorGUILayout.EndHorizontal();
    }

    private void DrawSection(string title)
    {
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
    }

    private void DrawProperty(string propName, string label)
    {
        var prop = serializedSetting.FindProperty(propName);
        if (prop != null)
            EditorGUILayout.PropertyField(prop, new GUIContent(label));
    }
}
