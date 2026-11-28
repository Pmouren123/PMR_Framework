using System;
using System.Collections.Generic;
using System.Globalization;
using PMR.Editor;
using PMR_Model;
using UnityEditor;
using UnityEngine;

public class PMR_ModelRegister : PMR_SearchTreeEditorWindow<PMR_DebugModelItem>
{
    private const double RefreshInterval = 0.5d;
    private readonly HashSet<string> expandedPaths = new HashSet<string>();
    private List<PMR_DebugModelItem> models = new List<PMR_DebugModelItem>();
    private List<PMR_ModelValueNode> valueRows;
    private string selectedModelId;
    private double nextRefreshTime;

    [MenuItem("PMR_Framework/Debug/Model Panel")]
    public static void Open()
    {
        GetWindow<PMR_ModelRegister>("Model Panel").Show();
    }

    protected override float MinimumLeftPaneWidth => 220f;
    protected override float MinimumRightPaneWidth => 340f;
    protected override float WindowHeaderHeight => 64f;
    protected override bool ShowPingButton => false;
    protected override bool ShowDeleteButton => false;
    protected override bool ShowDefaultContextItemsForMultiSelection => false;

    protected override void OnEnable()
    {
        base.OnEnable();
        minSize = new Vector2(640f, 360f);
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    protected override void OnDisable()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        valueRows = null;
        base.OnDisable();
    }

    private void OnFocus()
    {
        ReloadTree();
    }

    private void OnInspectorUpdate()
    {
        if (focusedWindow != this || !Application.isPlaying ||
            EditorApplication.timeSinceStartup < nextRefreshTime)
            return;

        nextRefreshTime = EditorApplication.timeSinceStartup + RefreshInterval;
        List<PMR_DebugModelItem> current = CollectLiveModels();
        // Value changes invalidate only the selected snapshot; keep tree selection and scroll stable.
        valueRows = null;
        if (HasModelListChanged(current))
            ReloadTree();
        Repaint();
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        models.Clear();
        valueRows = null;
        EditorApplication.delayCall += () =>
        {
            if (this != null)
                ReloadTree();
        };
    }

    protected override void DrawWindowHeader(Rect rect)
    {
        string subtitle = Application.isPlaying
            ? "选择 Model 查看当前值，展开对象、列表或字典后读取内容"
            : "运行后显示已实例化的 Model";
        PMR_DebugPanelUtility.DrawHeader(rect, "Models", subtitle);
    }

    protected override IEnumerable<PMR_SearchTreeNode<PMR_DebugModelItem>> BuildTree()
    {
        models = CollectLiveModels();
        valueRows = null;
        nextRefreshTime = EditorApplication.timeSinceStartup + RefreshInterval;
        var groups = new SortedDictionary<string, PMR_SearchTreeNode<PMR_DebugModelItem>>(StringComparer.Ordinal);
        foreach (PMR_DebugModelItem model in models)
        {
            string key = model.scope == "scene" ? "scene:" + model.sceneName : "global";
            if (!groups.TryGetValue(key, out PMR_SearchTreeNode<PMR_DebugModelItem> group))
            {
                string label = PMR_DebugPanelUtility.GetScopeLabel(model.scope == "scene", model.sceneName);
                group = PMR_SearchTreeNode<PMR_DebugModelItem>.Group(key, label);
                groups.Add(key, group);
            }

            string displayName = string.IsNullOrEmpty(model.alias) ? model.typeName : model.alias;
            var node = PMR_SearchTreeNode<PMR_DebugModelItem>.Item(model.id, displayName, model);
            node.SearchText = model.alias + " " + string.Join(" ", model.tags) + " " + model.fullName + " " + model.sceneName;
            PMR_RegistrationMetadata.AddItem(group, model.tags, node);
        }

        if (groups.Count == 0)
            yield return PMR_SearchTreeNode<PMR_DebugModelItem>.Group("empty", "No live Models");
        foreach (var group in groups.Values)
            yield return group;
    }

    protected override void OnNodeSelected(PMR_SearchTreeNode<PMR_DebugModelItem> node)
    {
        string id = node?.Value?.id;
        if (selectedModelId != id)
            expandedPaths.Clear();
        selectedModelId = id;
        valueRows = null;
    }

    protected override void DrawGroupEditor(PMR_SearchTreeNode<PMR_DebugModelItem> group)
    {
        EditorGUILayout.LabelField(group.Children.Count == 0 ? "暂无已实例化的 Model" : "选择 Model 查看数据");
    }

    protected override void DrawItemEditor(PMR_DebugModelItem summary)
    {
        if (valueRows == null)
        {
            PMR_BaseModel model = PMR_DebugInspector.FindLiveModel(summary.id);
            if (model == null)
            {
                EditorGUILayout.LabelField("实例已释放");
                return;
            }
            valueRows = PMR_ModelValueNode.CreateModelRows(model);
        }
        var ancestors = new List<object>();
        foreach (PMR_ModelValueNode row in valueRows)
            DrawValue(row, summary.id + "/" + row.Name, ancestors);
    }

    private void DrawValue(PMR_ModelValueNode node, string path, List<object> ancestors)
    {
        string label = PMR_ModelValueNode.TypeLabel(node.ValueType) + " " + node.Name;
        var content = new GUIContent(label, node.Error ?? label);
        if (node.IsExpandable)
        {
            bool expanded = expandedPaths.Contains(path);
            bool next = EditorGUILayout.Foldout(expanded, content, true);
            if (next) expandedPaths.Add(path);
            else expandedPaths.Remove(path);
            if (!next) return;

            object target = node.GetValue();
            EditorGUI.indentLevel++;
            if (node.Error != null) EditorGUILayout.LabelField(new GUIContent("读取失败", node.Error));
            else if (target == null) EditorGUILayout.LabelField("null");
            else if (ancestors.Exists(parent => ReferenceEquals(parent, target))) EditorGUILayout.LabelField("↻");
            else
            {
                ancestors.Add(target);
                List<PMR_ModelValueNode> children = node.GetChildren();
                foreach (PMR_ModelValueNode child in children)
                    DrawValue(child, path + "/" + child.Name.Length + ":" + child.Name, ancestors);
                if (node.Error != null) EditorGUILayout.LabelField(new GUIContent("读取失败", node.Error));
                else if (children.Count == 0) EditorGUILayout.LabelField("空");
                ancestors.RemoveAt(ancestors.Count - 1);
            }
            EditorGUI.indentLevel--;
            return;
        }

        object current = node.GetValue();
        if (!node.IsEditable || node.Error != null)
        {
            EditorGUILayout.LabelField(content, new GUIContent(node.Error == null
                ? PMR_ModelValueNode.FormatSimple(current) : "读取失败", node.Error));
            return;
        }

        EditorGUI.BeginChangeCheck();
        object edited = DrawEditableValue(content, node.ValueType, current);
        if (EditorGUI.EndChangeCheck()) node.SetValue(edited);
    }

    private static object DrawEditableValue(GUIContent label, Type type, object value)
    {
        if (type == typeof(string)) return EditorGUILayout.TextField(label, (string)value ?? string.Empty);
        if (type == typeof(bool)) return EditorGUILayout.Toggle(label, (bool)value);
        if (type == typeof(int)) return EditorGUILayout.IntField(label, (int)value);
        if (type == typeof(long)) return EditorGUILayout.LongField(label, (long)value);
        if (type == typeof(float)) return EditorGUILayout.FloatField(label, (float)value);
        if (type == typeof(double)) return EditorGUILayout.DoubleField(label, (double)value);
        if (type.IsEnum) return type.IsDefined(typeof(FlagsAttribute), false)
            ? EditorGUILayout.EnumFlagsField(label, (Enum)value) : EditorGUILayout.EnumPopup(label, (Enum)value);
        if (type == typeof(Vector2)) return EditorGUILayout.Vector2Field(label, (Vector2)value);
        if (type == typeof(Vector3)) return EditorGUILayout.Vector3Field(label, (Vector3)value);
        if (type == typeof(Vector4)) return EditorGUILayout.Vector4Field(label, (Vector4)value);
        if (type == typeof(Vector2Int)) return EditorGUILayout.Vector2IntField(label, (Vector2Int)value);
        if (type == typeof(Vector3Int)) return EditorGUILayout.Vector3IntField(label, (Vector3Int)value);
        if (type == typeof(Color)) return EditorGUILayout.ColorField(label, (Color)value);
        string text = EditorGUILayout.DelayedTextField(label, PMR_ModelValueNode.FormatSimple(value));
        try { return Convert.ChangeType(text, type, CultureInfo.InvariantCulture); }
        catch (FormatException) { return value; }
        catch (OverflowException) { return value; }
    }
    private static List<PMR_DebugModelItem> CollectLiveModels()
    {
        return Application.isPlaying
            ? PMR_DebugInspector.CollectModels("all", null, null, false, true, PMR_DebugInspector.MaxLimit)
            : new List<PMR_DebugModelItem>();
    }

    private bool HasModelListChanged(List<PMR_DebugModelItem> current)
    {
        if (current.Count != models.Count)
            return true;
        for (int i = 0; i < current.Count; i++)
            if (current[i].id != models[i].id || current[i].initialized != models[i].initialized)
                return true;
        return false;
    }

}
