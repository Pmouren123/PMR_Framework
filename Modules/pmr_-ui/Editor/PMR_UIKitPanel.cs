using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>UIKit 脚本生成器: 扫描 Prefab 的 UGUI 组件, 自动生成 C# 面板代码</summary>
public class PMR_UIKitPanel : EditorWindow
{
    private GUIStyle titleStyle;
    private GUIStyle TitleStyle => titleStyle ?? (titleStyle = new GUIStyle(EditorStyles.boldLabel)
    {
        richText = true,
        normal = { textColor = EditorStyles.label.normal.textColor },
    });

    private GameObject targetPrefab;
    private string className = "MyPanel";
    private string scriptOutputPath = "Assets/Scripts/UI";
    private string namespaceName = "";

    private Vector2 previewScroll;
    private List<PMR_UIKitGenerator.ComponentInfo> foundComponents = new List<PMR_UIKitGenerator.ComponentInfo>();

    [MenuItem("PMR_Framework/UI/UIKit")]
    public static void Open()
    {
        var window = GetWindow<PMR_UIKitPanel>("UIKit 面板");
        window.minSize = new Vector2(420f, 500f);
        window.Show();
    }

    private void OnGUI()
    {
        DrawTitle();
        EditorGUILayout.Space(6f);

        DrawInputSection();
        EditorGUILayout.Space(8f);

        GUI.enabled = targetPrefab != null;
        if (GUILayout.Button("扫描组件", GUILayout.Height(30f)))
            ScanComponents();
        GUI.enabled = true;

        EditorGUILayout.Space(6f);

        if (foundComponents.Count > 0)
            DrawPreview();

        GUI.enabled = targetPrefab != null && !string.IsNullOrWhiteSpace(className);
        if (GUILayout.Button("生成脚本", GUILayout.Height(35f)))
            GenerateScript();
        GUI.enabled = true;
    }

    private void DrawTitle()
    {
        EditorGUILayout.LabelField("<color=#00BCD4><size=16>UI 脚本生成</size></color>", TitleStyle);
    }

    private void DrawInputSection()
    {
        EditorGUILayout.LabelField("目标 Prefab", GUILayout.Width(80f));
        targetPrefab = (GameObject)EditorGUILayout.ObjectField(targetPrefab, typeof(GameObject), false);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("类名", GUILayout.Width(80f));
        className = EditorGUILayout.TextField(className);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("命名空间(可选)", GUILayout.Width(80f));
        namespaceName = EditorGUILayout.TextField(namespaceName);

        EditorGUILayout.Space(4f);
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("输出路径", GUILayout.Width(80f));
        scriptOutputPath = EditorGUILayout.TextField(scriptOutputPath);
        if (GUILayout.Button("...", GUILayout.Width(30f)))
            PickOutputFolder();
        EditorGUILayout.EndHorizontal();
    }

    /// <summary>扫描 Prefab 中所有 UGUI 组件</summary>
    private void ScanComponents()
    {
        foundComponents = PMR_UIKitGenerator.Scan(targetPrefab);
    }

    #if false
    private void DrawPreviewLegacyBroken()
    {
        EditorGUILayout.LabelField($"<color=#4CAF50>UI预生产 ({foundComponents.Count})</color>", TitleStyle);
        EditorGUILayout.HelpBox("勾选要生成的 UI，并可直接修改生成字段名称。", MessageType.Info);
        EditorGUILayout.HelpBox("Select UI components to generate and edit their field names.", MessageType.Info);
        previewScroll = EditorGUILayout.BeginScrollView(previewScroll, GUILayout.Height(220f));

        PMR_UIKitGenerator.DrawComponentRows(foundComponents);
        EditorGUILayout.EndScrollView();
    }

    #endif

    private void DrawPreview()
    {
        EditorGUILayout.LabelField("UI Pre-production", TitleStyle);
        EditorGUILayout.HelpBox("Select UI components to generate and edit their field names.", MessageType.Info);
        previewScroll = EditorGUILayout.BeginScrollView(previewScroll, GUILayout.Height(220f));
        PMR_UIKitGenerator.DrawComponentRows(foundComponents);
        EditorGUILayout.EndScrollView();
    }

    private void DrawLegacyPreview()
    {
        EditorGUILayout.LabelField($"<color=#4CAF50>扫描到 {foundComponents.Count} 个组件:</color>", TitleStyle);

        previewScroll = EditorGUILayout.BeginScrollView(previewScroll, GUILayout.Height(180f));

        foreach (var info in foundComponents)
        {
            string shortType = info.componentType;
            int dotIdx = shortType.LastIndexOf('.');
            if (dotIdx >= 0) shortType = shortType.Substring(dotIdx + 1);

            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"[{shortType}]", EditorStyles.miniLabel, GUILayout.Width(120f));
            EditorGUILayout.LabelField(info.generatedFieldName, EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField(info.gameObjectPath, EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndScrollView();
    }

    #region 代码生成

    private void GenerateScript()
    {
        if (!PMR_UIKitGenerator.TryWriteScript(
            className,
            namespaceName,
            scriptOutputPath,
            foundComponents,
            true,
            true,
            out string scriptAssetPath,
            out string error))
        {
            if (!string.IsNullOrEmpty(error))
                EditorUtility.DisplayDialog("错误", error, "确定");
            return;
        }

        EditorUtility.DisplayDialog("完成", "脚本已生成:\n" + scriptAssetPath, "确定");
    }

    #endregion

    #region 工具方法

    private void PickOutputFolder()
    {
        if (PMR_UIKitGenerator.TryPickOutputFolder(scriptOutputPath, out string picked))
            scriptOutputPath = picked;
    }

    #endregion
}
