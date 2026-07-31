using System.Collections.Generic;
using PMR;
using PMR_System;
using UnityEditor;
using UnityEngine;

public class PMR_SystemRegister : EditorWindow
{
    private GUIStyle _titleStyle;
    private GUIStyle TitleStyle => _titleStyle ?? (_titleStyle = new GUIStyle(EditorStyles.boldLabel) { richText = true });
    private Vector2 scrollPosition;
    private string searchFilter = "";
    private List<ISystem> cachedSystems = new List<ISystem>();

    [MenuItem("PMR_Framework/Debug/系统面板")]
    public static void Open()
    {
        var window = GetWindow<PMR_SystemRegister>("系统面板");
        window.Refresh();
        window.Show();
    }

    private void OnEnable()
    {
        Refresh();
        EditorApplication.update += OnEditorUpdate;
    }

    private void OnDisable()
    {
        EditorApplication.update -= OnEditorUpdate;
    }

    private void OnEditorUpdate()
    {
        if (Application.isPlaying)
            Repaint();
    }

    private void OnGUI()
    {
        DrawToolbar();

        if (cachedSystems.Count == 0)
        {
            EditorGUILayout.HelpBox(
                Application.isPlaying ? "当前没有注册任何 System。" : "请进入 PlayMode 查看已注册的 System。",
                MessageType.Info);
            return;
        }

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));

        EditorGUILayout.LabelField($"<color=#2196F3>已注册 System: {cachedSystems.Count}</color>", TitleStyle);
        EditorGUILayout.Space(4f);

        for (int i = 0; i < cachedSystems.Count; i++)
        {
            var sys = cachedSystems[i];

            string typeName = sys.GetType().Name;
            string fullName = sys.GetType().FullName;

            // 搜索过滤
            if (!string.IsNullOrEmpty(searchFilter))
            {
                if (!typeName.ToLower().Contains(searchFilter.ToLower()) &&
                    (fullName == null || !fullName.ToLower().Contains(searchFilter.ToLower())))
                    continue;
            }

            DrawSystemEntry(sys, typeName, i);
        }

        EditorGUILayout.EndScrollView();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        searchFilter = EditorGUILayout.TextField(searchFilter, EditorStyles.toolbarSearchField, GUILayout.MinWidth(150f));

        if (GUILayout.Button("X", EditorStyles.toolbarButton, GUILayout.Width(24f)))
        {
            searchFilter = "";
            GUI.FocusControl(null);
        }

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(60f)))
            Refresh();

        EditorGUILayout.EndHorizontal();
    }

    private void DrawSystemEntry(ISystem sys, string typeName, int index)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.BeginHorizontal();

        // 类型名
        string initIcon = sys.IsInitialized ? "[√]" : "[ ]";
        EditorGUILayout.LabelField($"{initIcon} {typeName}", EditorStyles.boldLabel);

        // Priority
        EditorGUILayout.LabelField($"Prio: {sys.Priority}", EditorStyles.label, GUILayout.Width(60f));

        // 状态
        string statusLabel = sys.IsInitialized ? "已初始化" : "未初始化";
        EditorGUILayout.LabelField(statusLabel, EditorStyles.label, GUILayout.Width(60f));

        GUILayout.FlexibleSpace();

        // 选中GameObject
        if (sys is MonoBehaviour mb && mb != null)
        {
            if (GUILayout.Button("定位", GUILayout.Width(50f)))
            {
                Selection.activeGameObject = mb.gameObject;
                EditorGUIUtility.PingObject(mb.gameObject);
            }
        }
        else
        {
            EditorGUILayout.LabelField("非Mono", EditorStyles.label, GUILayout.Width(50f));
        }

        EditorGUILayout.EndHorizontal();

        // 额外信息
        if (sys is MonoBehaviour mb2 && mb2 != null)
        {
            bool isDontDestroy = mb2.gameObject.scene.name == "DontDestroyOnLoad";
            string sceneInfo = isDontDestroy ? "DontDestroyOnLoad" : mb2.gameObject.scene.name;
            EditorGUILayout.LabelField($"  Scene: {sceneInfo}  |  Active: {mb2.gameObject.activeInHierarchy}", EditorStyles.label);
        }

        EditorGUILayout.EndVertical();
    }

    private void Refresh()
    {
        cachedSystems.Clear();

        if (!Application.isPlaying)
            return;

        var mgr = PMR_SystemMgr.Instance;
        if (mgr == null)
            return;

        var systems = mgr.Systems;
        for (int i = 0; i < systems.Count; i++)
        {
            cachedSystems.Add(systems[i]);
        }
    }
}
