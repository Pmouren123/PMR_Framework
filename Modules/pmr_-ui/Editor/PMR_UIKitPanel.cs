using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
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
    private List<ComponentInfo> foundComponents = new List<ComponentInfo>();

    #region 组件白名单 (类型名 -> C# 类型字符串)
    private static readonly Dictionary<string, string> ComponentMap = new Dictionary<string, string>
    {
        { "Button", "UnityEngine.UI.Button" },
        { "Text", "UnityEngine.UI.Text" },
        { "TextMeshProUGUI", "TMPro.TextMeshProUGUI" },
        { "Image", "UnityEngine.UI.Image" },
        { "RawImage", "UnityEngine.UI.RawImage" },
        { "Slider", "UnityEngine.UI.Slider" },
        { "Toggle", "UnityEngine.UI.Toggle" },
        { "InputField", "UnityEngine.UI.InputField" },
        { "TMP_InputField", "TMPro.TMP_InputField" },
        { "ScrollRect", "UnityEngine.UI.ScrollRect" },
        { "Scrollbar", "UnityEngine.UI.Scrollbar" },
        { "Dropdown", "UnityEngine.UI.Dropdown" },
        { "TMP_Dropdown", "TMPro.TMP_Dropdown" },
        { "ToggleGroup", "UnityEngine.UI.ToggleGroup" },
        { "CanvasGroup", "CanvasGroup" },
    };
    #endregion

    private struct ComponentInfo
    {
        public bool generate;
        public string generatedFieldName;
        public string componentType;
        public string gameObjectPath;
    }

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

        GUI.enabled = HasSelectedComponents() && !string.IsNullOrWhiteSpace(className);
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
        foundComponents.Clear();
        if (targetPrefab == null) return;

        var rawList = new List<ComponentInfo>();
        var allTransforms = targetPrefab.GetComponentsInChildren<Transform>(true);

        foreach (var t in allTransforms)
        {
            if (t.gameObject == targetPrefab) continue; // 跳过根节点

            var comps = t.GetComponents<Component>();
            foreach (var comp in comps)
            {
                if (comp == null) continue;
                string typeName = comp.GetType().Name;
                if (!ComponentMap.TryGetValue(typeName, out string fullType)) continue;

                string fieldName = ToCamelCase(t.gameObject.name) + "_" + ToCamelCase(typeName);
                rawList.Add(new ComponentInfo
                {
                    generate = true,
                    generatedFieldName = fieldName,
                    componentType = fullType,
                    gameObjectPath = GetGameObjectPath(t, targetPrefab),
                });
            }
        }

        // 去重: 重名则追加 1, 2, 3...
        var nameCount = new Dictionary<string, int>();
        foreach (var info in rawList)
        {
            string baseName = info.generatedFieldName;
            if (nameCount.TryGetValue(baseName, out int count))
            {
                nameCount[baseName] = count + 1;
                foundComponents.Add(new ComponentInfo
                {
                    generate = info.generate,
                    generatedFieldName = baseName + count,
                    componentType = info.componentType,
                    gameObjectPath = info.gameObjectPath,
                });
            }
            else
            {
                nameCount[baseName] = 1;
                foundComponents.Add(info);
            }
        }
    }

    #if false
    private void DrawPreviewLegacyBroken()
    {
        EditorGUILayout.LabelField($"<color=#4CAF50>UI预生产 ({foundComponents.Count})</color>", TitleStyle);
        EditorGUILayout.HelpBox("勾选要生成的 UI，并可直接修改生成字段名称。", MessageType.Info);
        EditorGUILayout.HelpBox("Select UI components to generate and edit their field names.", MessageType.Info);
        previewScroll = EditorGUILayout.BeginScrollView(previewScroll, GUILayout.Height(220f));

        for (int i = 0; i < foundComponents.Count; i++)
        {
            ComponentInfo info = foundComponents[i];
            string shortType = info.componentType;
            int dotIdx = shortType.LastIndexOf('.');
            if (dotIdx >= 0) shortType = shortType.Substring(dotIdx + 1);

            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            bool generate = EditorGUILayout.Toggle(info.generate, GUILayout.Width(18f));
            EditorGUILayout.LabelField($"[{shortType}]", EditorStyles.miniLabel, GUILayout.Width(120f));
            string fieldName = EditorGUILayout.TextField(info.generatedFieldName, GUILayout.MinWidth(120f));
            EditorGUILayout.LabelField(info.gameObjectPath, EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();

            if (generate != info.generate || fieldName != info.generatedFieldName)
            {
                info.generate = generate;
                info.generatedFieldName = fieldName;
                foundComponents[i] = info;
            }
        }
        EditorGUILayout.EndScrollView();
    }

    #endif

    private void DrawPreview()
    {
        EditorGUILayout.LabelField("UI Pre-production", TitleStyle);
        EditorGUILayout.HelpBox("Select UI components to generate and edit their field names.", MessageType.Info);
        previewScroll = EditorGUILayout.BeginScrollView(previewScroll, GUILayout.Height(220f));
        for (int i = 0; i < foundComponents.Count; i++)
        {
            ComponentInfo info = foundComponents[i];
            string shortType = info.componentType;
            int dotIdx = shortType.LastIndexOf('.');
            if (dotIdx >= 0) shortType = shortType.Substring(dotIdx + 1);
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            bool generate = EditorGUILayout.Toggle(info.generate, GUILayout.Width(18f));
            EditorGUILayout.LabelField("[" + shortType + "]", EditorStyles.miniLabel, GUILayout.Width(120f));
            string fieldName = EditorGUILayout.TextField(info.generatedFieldName, GUILayout.MinWidth(120f));
            EditorGUILayout.LabelField(info.gameObjectPath, EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
            if (generate != info.generate || fieldName != info.generatedFieldName)
            {
                info.generate = generate;
                info.generatedFieldName = fieldName;
                foundComponents[i] = info;
            }
        }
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
        string folderFullPath = EnsureFolderExists();
        if (folderFullPath == null) return;

        string filePath = Path.Combine(folderFullPath, $"{className}.cs");

        if (File.Exists(filePath))
        {
            bool overwrite = EditorUtility.DisplayDialog("文件已存在",
                $"{(className)}.cs 已存在, 是否覆盖?", "覆盖", "取消");
            if (!overwrite) return;
        }

        var sb = new StringBuilder();

        // using 指令
        var usingSet = new HashSet<string> { "UnityEngine" };
        foreach (var info in foundComponents)
        {
            if (!info.generate || string.IsNullOrWhiteSpace(info.generatedFieldName)) continue;
            int lastDot = info.componentType.LastIndexOf('.');
            if (lastDot > 0)
                usingSet.Add(info.componentType.Substring(0, lastDot));
        }
        foreach (var ns in usingSet)
            sb.AppendLine($"using {ns};");
        sb.AppendLine();

        // 命名空间
        string indent = "";
        if (!string.IsNullOrWhiteSpace(namespaceName))
        {
            sb.AppendLine($"namespace {namespaceName}");
            sb.AppendLine("{");
            indent = "    ";
        }

        sb.AppendLine($"{indent}/// <summary>由 PMR_UIKit 自动生成</summary>");
        sb.AppendLine($"{indent}public class {className} : PMR.PMR_BasePanel");
        sb.AppendLine($"{indent}{{");

        // SerializeField 字段
        foreach (var info in foundComponents)
        {
            if (!info.generate || string.IsNullOrWhiteSpace(info.generatedFieldName)) continue;
            string shortType = info.componentType;
            int dotIdx = shortType.LastIndexOf('.');
            if (dotIdx >= 0) shortType = shortType.Substring(dotIdx + 1);

            sb.AppendLine($"{indent}    [SerializeField]");
            sb.AppendLine($"{indent}    private {shortType} {info.generatedFieldName};");
        }

        sb.AppendLine();
        sb.AppendLine($"{indent}    public override void OnInit()");
        sb.AppendLine($"{indent}    {{");
        sb.AppendLine($"{indent}        base.OnInit();");
        sb.AppendLine($"{indent}        // TODO: 绑定事件, 初始化 UI 组件");
        sb.AppendLine($"{indent}    }}");
        sb.AppendLine();
        sb.AppendLine($"{indent}    public override void OnOpen(object userData)");
        sb.AppendLine($"{indent}    {{");
        sb.AppendLine($"{indent}        base.OnOpen(userData);");
        sb.AppendLine($"{indent}    }}");
        sb.AppendLine();
        sb.AppendLine($"{indent}    public override void Refresh(object userData)");
        sb.AppendLine($"{indent}    {{");
        sb.AppendLine($"{indent}        base.Refresh(userData);");
        sb.AppendLine($"{indent}        // TODO: 根据 userData 刷新 UI");
        sb.AppendLine($"{indent}    }}");

        sb.AppendLine($"{indent}}}");

        if (!string.IsNullOrWhiteSpace(namespaceName))
            sb.AppendLine("}");

        File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);

        AssetDatabase.Refresh();
        var obj = AssetDatabase.LoadAssetAtPath<MonoScript>($"{scriptOutputPath}/{className}.cs");
        if (obj != null)
        {
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
        }

        EditorUtility.DisplayDialog("完成", $"脚本已生成:\n{scriptOutputPath}/{className}.cs", "确定");
    }

    private bool HasSelectedComponents()
    {
        for (int i = 0; i < foundComponents.Count; i++)
        {
            ComponentInfo info = foundComponents[i];
            if (info.generate && !string.IsNullOrWhiteSpace(info.generatedFieldName)) return true;
        }
        return false;
    }

    private string EnsureFolderExists()
    {
        if (!AssetDatabase.IsValidFolder(scriptOutputPath))
        {
            string parent = Path.GetDirectoryName(scriptOutputPath);
            string folder = Path.GetFileName(scriptOutputPath);
            if (!AssetDatabase.IsValidFolder(parent))
            {
                EditorUtility.DisplayDialog("错误", $"输出路径无效: {scriptOutputPath}", "确定");
                return null;
            }
            AssetDatabase.CreateFolder(parent, folder);
        }
        return Path.Combine(Application.dataPath, scriptOutputPath.Substring("Assets/".Length));
    }

    #endregion

    #region 工具方法

    /// <summary>GameObject 名转小驼峰字段名</summary>
    private static string ToCamelCase(string goName)
    {
        // 移除特殊字符, 保留字母数字
        var sb = new StringBuilder();
        foreach (char c in goName)
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        string result = sb.ToString();
        if (result.Length == 0) return "_field";

        // 首字母小写
        if (result.Length == 1)
            result = result.ToLowerInvariant();
        else
            result = char.ToLowerInvariant(result[0]) + result.Substring(1);

        // 以数字开头则前加 _
        if (char.IsDigit(result[0])) result = "_" + result;

        return result;
    }

    private static string GetGameObjectPath(Transform t, GameObject root)
    {
        var parts = new List<string>();
        var cur = t;
        while (cur != null && cur.gameObject != root)
        {
            parts.Insert(0, cur.gameObject.name);
            cur = cur.parent;
        }
        return string.Join("/", parts);
    }

    private void PickOutputFolder()
    {
        string absPath = EditorUtility.OpenFolderPanel("选择输出目录", Application.dataPath, "");
        if (!string.IsNullOrEmpty(absPath))
        {
            if (absPath.StartsWith(Application.dataPath))
                scriptOutputPath = "Assets" + absPath.Substring(Application.dataPath.Length);
        }
    }

    #endregion
}
