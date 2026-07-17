using PMR;
using UnityEditor;
using UnityEngine;

public class PMR_SettingPanel : EditorWindow
{
    private GUIStyle _foldTitleStyle;
    private GUIStyle FoldTitleStyle => _foldTitleStyle ?? (_foldTitleStyle = new GUIStyle(EditorStyles.foldout)
    {
        richText = true,
        fontStyle = FontStyle.Bold
    });

    private PMR_Setting setting;
    private SerializedObject serializedSetting;
    private Vector2 scrollPosition;
    private bool foldCore = true;
    private bool foldNet = true;
    private bool foldLocalNet = true;
    private bool foldAudio = true;
    private bool foldInventory = true;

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

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));

        DrawFoldBegin(ref foldCore, "<color=#4CAF50>核心模块 / 事件</color>");
        if (foldCore)
        {
            DrawProperty("enableModelMgr", "启用 ModelMgr");
            DrawProperty("enableSystemMgr", "启用 SystemMgr");
            DrawProperty("enableFrameworkEvents", "启用框架事件");
        }
        DrawFoldEnd(foldCore);

        EditorGUILayout.Space(4f);

        DrawFoldBegin(ref foldNet, "<color=#9C27B0>服务器模式 (HTTP/WebSocket)</color>");
        if (foldNet)
            DrawProperty("enableServerNet", "启用服务器联网");
        DrawFoldEnd(foldNet);

        EditorGUILayout.Space(4f);

        DrawFoldBegin(ref foldLocalNet, "<color=#FF9800>局域网联机 (Host/Client)</color>");
        if (foldLocalNet)
        {
            DrawProperty("enableLocalNet", "启用局域网联机");
            DrawProperty("transportMode", "传输模式");
        }
        DrawFoldEnd(foldLocalNet);

        EditorGUILayout.Space(4f);

        DrawFoldBegin(ref foldAudio, "<color=#E91E63>音频</color>");
        if (foldAudio)
            DrawProperty("enableAudio", "启用音频模块");
        DrawFoldEnd(foldAudio);

        EditorGUILayout.Space(4f);

        DrawFoldBegin(ref foldInventory, "<color=#607D8B>资源库</color>");
        if (foldInventory)
            DrawProperty("inventory", "Inventory");
        DrawFoldEnd(foldInventory);

        EditorGUILayout.EndScrollView();
        serializedSetting.ApplyModifiedProperties();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        EditorGUI.BeginChangeCheck();
        setting = (PMR_Setting)EditorGUILayout.ObjectField(setting, typeof(PMR_Setting), false);
        if (EditorGUI.EndChangeCheck())
            serializedSetting = setting != null ? new SerializedObject(setting) : null;

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("选中配置", EditorStyles.toolbarButton, GUILayout.Width(80f)) && setting != null)
        {
            Selection.activeObject = setting;
            EditorGUIUtility.PingObject(setting);
        }

        if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(60f)))
            LoadSetting();

        EditorGUILayout.EndHorizontal();
    }

    private void DrawFoldBegin(ref bool fold, string title)
    {
        fold = EditorGUILayout.Foldout(fold, title, true, FoldTitleStyle);
        if (fold)
            EditorGUI.indentLevel++;
    }

    private void DrawFoldEnd(bool fold)
    {
        if (fold)
            EditorGUI.indentLevel--;
    }

    private void DrawProperty(string propName, string label)
    {
        var prop = serializedSetting.FindProperty(propName);
        if (prop != null)
            EditorGUILayout.PropertyField(prop, new GUIContent(label));
    }
}
