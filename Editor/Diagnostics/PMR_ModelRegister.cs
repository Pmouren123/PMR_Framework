using System;
using System.Collections.Generic;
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
    private SlotPosition selectedPosition;
    private readonly Dictionary<Type, MonoScript> scriptCache = new Dictionary<Type, MonoScript>();
    private string releaseError;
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
        selectedPosition = null;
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
        // Model discovery reads metadata only. Data snapshots belong exclusively to the selected Slot.
        valueRows = null;
        if (HasModelListChanged(current))
            ReloadTree();
        Repaint();
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        models.Clear();
        valueRows = null;
        selectedPosition = null;
        releaseError = null;
        EditorApplication.delayCall += () =>
        {
            if (this != null)
                ReloadTree();
        };
    }

    protected override void DrawWindowHeader(Rect rect)
    {
        string subtitle = Application.isPlaying
            ? "选择 Model 查看 Slots，选择 Slot 查看实时数据或填坑释放"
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
        {
            expandedPaths.Clear();
            selectedPosition = null;
            releaseError = null;
        }
        selectedModelId = id;
        valueRows = null;
    }

    protected override void DrawGroupEditor(PMR_SearchTreeNode<PMR_DebugModelItem> group)
    {
        EditorGUILayout.LabelField(group.Children.Count == 0 ? "暂无已实例化的 Model" : "选择 Model 查看 Slots");
    }

    protected override void DrawItemEditor(PMR_DebugModelItem summary)
    {
        PMR_BaseModel model = PMR_DebugInspector.FindLiveModel(summary.id);
        if (model == null)
        {
            valueRows = null;
            selectedPosition = null;
            EditorGUILayout.LabelField("Model 实例已释放");
            return;
        }

        using (new EditorGUILayout.VerticalScope(PMR_DebugPanelUtility.CardStyle))
        {
            EditorGUILayout.LabelField(string.IsNullOrEmpty(summary.alias) ? summary.typeName : summary.alias,
                PMR_DebugPanelUtility.HeadingStyle);
            EditorGUILayout.LabelField(summary.fullName, EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                PMR_DebugPanelUtility.DrawBadge(model.IsInitialized ? "Initialized" : "Not initialized", model.IsInitialized);
                PMR_DebugPanelUtility.DrawBadge(model.SlotCount + " Slots");
                GUILayout.FlexibleSpace();
                PMR_DebugPanelUtility.DrawScriptButton(model.GetType(), scriptCache, "PMR Model Panel");
            }
        }

        PMR_DebugPanelUtility.DrawSection("Slots", "Slot 为可选能力；选择一个槽位查看本次占用的实时数据。");
        if (!string.IsNullOrEmpty(releaseError)) EditorGUILayout.HelpBox(releaseError, MessageType.Error);
        if (model.SlotCount == 0)
        {
            valueRows = null;
            selectedPosition = null;
            EditorGUILayout.HelpBox("暂无 Slot。此 Model 可以继续使用普通字段和属性。", MessageType.Info);
            return;
        }

        foreach (SlotPosition position in model.Positions)
        {
            PMR_RegistrationMetadata metadata = PMR_RegistrationMetadata.Get(position.SlotType);
            using (new EditorGUILayout.HorizontalScope())
            {
                string title = metadata.DisplayName(position.SlotType) + "  #" + position.Id;
                if (metadata.Tags.Length > 0) title = string.Join(" / ", metadata.Tags) + " / " + title;
                if (GUILayout.Toggle(ReferenceEquals(selectedPosition, position), title, "Button") &&
                    !ReferenceEquals(selectedPosition, position))
                {
                    selectedPosition = position;
                    valueRows = null;
                    releaseError = null;
                    expandedPaths.Clear();
                    expandedPaths.Add(summary.id + "/slot:" + position.Id + "/Data");
                }
                if (GUILayout.Button("填坑（释放）", GUILayout.Width(100f))) QueueFill(summary.id, position);
            }
        }

        if (selectedPosition == null || !model.TryGetSlot(selectedPosition, out BaseSlot slot))
        {
            selectedPosition = null;
            valueRows = null;
            EditorGUILayout.HelpBox("选择 Slot 查看实时数据。", MessageType.Info);
            return;
        }

        EditorGUILayout.Space(8);
        PMR_DebugPanelUtility.DrawSection("Slot 实时数据", slot.GetType().FullName);
        using (new EditorGUILayout.HorizontalScope())
        {
            PMR_DebugPanelUtility.DrawBadge("Position #" + selectedPosition.Id, true);
            GUILayout.FlexibleSpace();
            PMR_DebugPanelUtility.DrawScriptButton(slot.GetType(), scriptCache, "PMR Slot Panel");
            if (GUILayout.Button("填坑（释放）", GUILayout.Width(100f))) QueueFill(summary.id, selectedPosition);
        }
        if (valueRows == null) valueRows = PMR_ModelValueNode.CreateSlotRows(slot);
        var ancestors = new List<object>();
        foreach (PMR_ModelValueNode row in valueRows)
            DrawValue(row, summary.id + "/slot:" + selectedPosition.Id + "/" + row.Name, ancestors);
    }

    private void QueueFill(string modelId, SlotPosition position)
    {
        EditorApplication.delayCall += () =>
        {
            if (this == null || !Application.isPlaying) return;
            PMR_BaseModel model = PMR_DebugInspector.FindLiveModel(modelId);
            if (model == null || !model.TryGetSlot(position, out BaseSlot _)) return;
            try { model.FillSlot(position); releaseError = null; }
            catch (Exception error) { releaseError = error.ToString(); Debug.LogException(error); }
            finally
            {
                valueRows = null;
                if (ReferenceEquals(selectedPosition, position)) selectedPosition = null;
                Repaint();
            }
        };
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
            else if (ancestors.Count >= 32) EditorGUILayout.LabelField("达到显示深度上限");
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
        EditorGUILayout.LabelField(content, new GUIContent(node.Error == null
            ? PMR_ModelValueNode.FormatSimple(current) : "读取失败", node.Error));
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
