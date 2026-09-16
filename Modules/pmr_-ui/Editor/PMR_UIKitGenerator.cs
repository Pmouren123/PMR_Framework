using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>UIKit 脚本生成：扫描 UGUI 组件并写出继承 PMR_BasePanel 的面板脚本。</summary>
internal static class PMR_UIKitGenerator
{
    public static readonly Dictionary<string, string> ComponentMap = new Dictionary<string, string>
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

    public struct ComponentInfo
    {
        public bool generate;
        public string generatedFieldName;
        public string componentType;
        public string gameObjectPath;
    }

    public static List<ComponentInfo> Scan(GameObject root)
    {
        var foundComponents = new List<ComponentInfo>();
        if (root == null)
            return foundComponents;

        var rawList = new List<ComponentInfo>();
        Transform[] allTransforms = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform t = allTransforms[i];
            if (t.gameObject == root)
                continue;

            Component[] comps = t.GetComponents<Component>();
            for (int c = 0; c < comps.Length; c++)
            {
                Component comp = comps[c];
                if (comp == null)
                    continue;

                string typeName = comp.GetType().Name;
                if (!ComponentMap.TryGetValue(typeName, out string fullType))
                    continue;

                rawList.Add(new ComponentInfo
                {
                    generate = true,
                    generatedFieldName = ToCamelCase(t.gameObject.name) + "_" + ToCamelCase(typeName),
                    componentType = fullType,
                    gameObjectPath = GetGameObjectPath(t, root),
                });
            }
        }

        var nameCount = new Dictionary<string, int>();
        for (int i = 0; i < rawList.Count; i++)
        {
            ComponentInfo info = rawList[i];
            string baseName = info.generatedFieldName;
            if (nameCount.TryGetValue(baseName, out int count))
            {
                nameCount[baseName] = count + 1;
                info.generatedFieldName = baseName + count;
                foundComponents.Add(info);
            }
            else
            {
                nameCount[baseName] = 1;
                foundComponents.Add(info);
            }
        }

        return foundComponents;
    }

    public static bool TryWriteScript(
        string className,
        string namespaceName,
        string scriptOutputPath,
        IReadOnlyList<ComponentInfo> components,
        bool promptOverwrite,
        bool refreshAndPing,
        out string scriptAssetPath,
        out string error)
    {
        scriptAssetPath = null;
        error = null;

        if (!IsValidClassName(className))
        {
            error = "类名无效，请使用合法的 C# 标识符。";
            return false;
        }

        if (string.IsNullOrWhiteSpace(scriptOutputPath))
        {
            error = "输出路径不能为空。";
            return false;
        }

        scriptOutputPath = scriptOutputPath.Replace('\\', '/').TrimEnd('/');
        if (!EnsureAssetFolder(scriptOutputPath, out error))
            return false;

        string assetPath = $"{scriptOutputPath}/{className}.cs";
        string folderFullPath = Path.Combine(Application.dataPath, scriptOutputPath.Substring("Assets/".Length));
        string filePath = Path.Combine(folderFullPath, className + ".cs");

        if (File.Exists(filePath) && promptOverwrite)
        {
            bool overwrite = EditorUtility.DisplayDialog(
                "文件已存在",
                className + ".cs 已存在, 是否覆盖?",
                "覆盖",
                "取消");
            if (!overwrite)
                return false;
        }

        File.WriteAllText(filePath, BuildScript(className, namespaceName, components), Encoding.UTF8);
        scriptAssetPath = assetPath;

        if (!refreshAndPing)
            return true;

        AssetDatabase.Refresh();
        MonoScript obj = AssetDatabase.LoadAssetAtPath<MonoScript>(assetPath);
        if (obj != null)
        {
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
        }

        return true;
    }

    public static string BuildScript(string className, string namespaceName, IReadOnlyList<ComponentInfo> components)
    {
        var sb = new StringBuilder();
        var usingSet = new SortedSet<string> { "UnityEngine" };
        if (components != null)
        {
            for (int i = 0; i < components.Count; i++)
            {
                ComponentInfo info = components[i];
                if (!info.generate || string.IsNullOrWhiteSpace(info.generatedFieldName))
                    continue;

                int lastDot = info.componentType.LastIndexOf('.');
                if (lastDot > 0)
                    usingSet.Add(info.componentType.Substring(0, lastDot));
            }
        }

        foreach (string ns in usingSet)
            sb.AppendLine("using " + ns + ";");
        sb.AppendLine();

        string indent = "";
        if (!string.IsNullOrWhiteSpace(namespaceName))
        {
            sb.AppendLine("namespace " + namespaceName.Trim());
            sb.AppendLine("{");
            indent = "    ";
        }

        sb.AppendLine(indent + "/// <summary>由 PMR_UIKit 自动生成。生命周期由 PMR_BasePanel 处理，子类仅声明 UI 引用。</summary>");
        sb.AppendLine(indent + "public class " + className + " : PMR.PMR_BasePanel");
        sb.AppendLine(indent + "{");

        bool wroteField = false;
        if (components != null)
        {
            for (int i = 0; i < components.Count; i++)
            {
                ComponentInfo info = components[i];
                if (!info.generate || string.IsNullOrWhiteSpace(info.generatedFieldName))
                    continue;

                string shortType = info.componentType;
                int dotIdx = shortType.LastIndexOf('.');
                if (dotIdx >= 0)
                    shortType = shortType.Substring(dotIdx + 1);

                sb.AppendLine(indent + "    [SerializeField]");
                sb.AppendLine(indent + "    private " + shortType + " " + info.generatedFieldName + ";");
                wroteField = true;
            }
        }

        if (!wroteField)
            sb.AppendLine(indent + "    // 按需在此声明 UI 引用，无需重写父类生命周期。");

        sb.AppendLine(indent + "}");

        if (!string.IsNullOrWhiteSpace(namespaceName))
            sb.AppendLine("}");

        return sb.ToString();
    }

    public static void DrawComponentRows(List<ComponentInfo> foundComponents)
    {
        if (foundComponents == null)
            return;

        for (int i = 0; i < foundComponents.Count; i++)
        {
            ComponentInfo info = foundComponents[i];
            string shortType = info.componentType;
            int dotIdx = shortType.LastIndexOf('.');
            if (dotIdx >= 0)
                shortType = shortType.Substring(dotIdx + 1);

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
    }

    public static bool IsValidClassName(string className)
    {
        if (string.IsNullOrWhiteSpace(className))
            return false;

        if (!char.IsLetter(className[0]) && className[0] != '_')
            return false;

        for (int i = 1; i < className.Length; i++)
        {
            if (!char.IsLetterOrDigit(className[i]) && className[i] != '_')
                return false;
        }

        return true;
    }

    public static string ToValidClassName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Panel";

        var sb = new StringBuilder();
        bool capNext = true;
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(capNext ? char.ToUpperInvariant(c) : c);
                capNext = false;
            }
            else
            {
                capNext = true;
            }
        }

        if (sb.Length == 0)
            return "Panel";

        if (char.IsDigit(sb[0]))
            return "Panel" + sb;

        return sb.ToString();
    }

    public static string ToCamelCase(string goName)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(goName))
        {
            for (int i = 0; i < goName.Length; i++)
            {
                if (char.IsLetterOrDigit(goName[i]))
                    sb.Append(goName[i]);
            }
        }

        string result = sb.ToString();
        if (result.Length == 0)
            return "_field";

        if (result.Length == 1)
            result = result.ToLowerInvariant();
        else
            result = char.ToLowerInvariant(result[0]) + result.Substring(1);

        if (char.IsDigit(result[0]))
            result = "_" + result;

        return result;
    }

    public static string GetGameObjectPath(Transform t, GameObject root)
    {
        var parts = new List<string>();
        Transform cur = t;
        while (cur != null && cur.gameObject != root)
        {
            parts.Insert(0, cur.gameObject.name);
            cur = cur.parent;
        }

        return string.Join("/", parts);
    }

    public static bool TryPickOutputFolder(string current, out string scriptOutputPath)
    {
        scriptOutputPath = current;
        string absPath = EditorUtility.OpenFolderPanel("选择输出目录", Application.dataPath, "");
        if (string.IsNullOrEmpty(absPath))
            return false;

        if (!absPath.StartsWith(Application.dataPath))
            return false;

        scriptOutputPath = "Assets" + absPath.Substring(Application.dataPath.Length).Replace('\\', '/');
        return true;
    }

    private static bool EnsureAssetFolder(string folderPath, out string error)
    {
        error = null;
        if (AssetDatabase.IsValidFolder(folderPath))
            return true;

        string[] parts = folderPath.Split('/');
        if (parts.Length == 0 || parts[0] != "Assets")
        {
            error = "输出路径必须位于 Assets 下: " + folderPath;
            return false;
        }

        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(parts[i]))
                continue;

            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }

        if (!AssetDatabase.IsValidFolder(folderPath))
        {
            error = "无法创建输出路径: " + folderPath;
            return false;
        }

        return true;
    }
}
