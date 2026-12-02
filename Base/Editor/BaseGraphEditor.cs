using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace PMR.Editor
{
    [Serializable]
    public sealed class BaseGraphEditorState
    {
        public string selectedNodeId;
        public string selectedConnectId;
        public Vector3 pan;
        public Vector3 zoom = Vector3.one;
        public Rect blackboardRect = new Rect(12, 12, 250, 320);
    }

    /// <summary>Reusable graph authoring surface hosted in a window, detail pane or another VisualElement.</summary>
    public class BaseGraphEditor<TGraph> : VisualElement, IBaseGraphEditorHost, IDisposable where TGraph : BaseGraphAsset
    {
        private TGraph graph;
        [SerializeField] private string selectedNodeId;
        [SerializeField] private string selectedConnectId;
        private BaseGraphRuntime runtime;
        private VisualElement canvas;
        private IMGUIContainer details;
        [SerializeField] private Vector3 pan;
        [SerializeField] private Vector3 zoom = Vector3.one;
        [SerializeField] private Rect blackboardRect = new Rect(12, 12, 250, 320);
        public BaseGraphView GraphView { get; private set; }
        public TGraph Graph => graph;
        protected virtual bool ShowGraphPicker => false;
        protected virtual string Usage => "图配置 · 右键创建业务节点，拖拽端口连线。执行方式由使用此图的模块决定。";
        protected virtual IEnumerable<Type> NodeTypes => TypeCache.GetTypesDerivedFrom<BaseGraphNode>()
            .Where(type => !type.IsAbstract && !type.ContainsGenericParameters
                && type.IsSerializable && type.GetConstructor(Type.EmptyTypes) != null);

        private bool subscribed;
        private bool disposed;

        public BaseGraphEditor()
        {
            style.flexGrow = 1;
            RegisterCallback<AttachToPanelEvent>(_ => Subscribe());
            RegisterCallback<DetachFromPanelEvent>(_ => Unsubscribe());
        }

        private void Subscribe()
        {
            if (disposed || subscribed) return;
            subscribed = true;
            Undo.undoRedoPerformed += Reload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            Reload();
        }

        private void Unsubscribe()
        {
            RememberViewLayout();
            if (subscribed)
            {
                Undo.undoRedoPerformed -= Reload;
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                subscribed = false;
            }
            BindRuntime(null);
            ReleaseView();
        }

        public void Dispose()
        {
            if (disposed) return;
            Unsubscribe();
            disposed = true;
            Clear();
        }

        public bool IsDisposed => disposed;

        public BaseGraphEditorState CaptureState()
        {
            RememberViewLayout();
            return new BaseGraphEditorState { selectedNodeId = selectedNodeId, selectedConnectId = selectedConnectId,
                pan = pan, zoom = zoom, blackboardRect = blackboardRect };
        }

        public void RestoreState(BaseGraphEditorState state)
        {
            if (state == null) return;
            selectedNodeId = state.selectedNodeId;
            selectedConnectId = state.selectedConnectId;
            pan = state.pan;
            zoom = state.zoom;
            blackboardRect = state.blackboardRect;
            ReleaseView();
            Reload();
        }

        public virtual void Build()
        {
            RememberViewLayout();
            ReleaseView();
            this.Clear();
            var toolbar = new Toolbar();
            var picker = new ObjectField { objectType = typeof(TGraph), allowSceneObjects = false, value = graph };
            picker.style.minWidth = 240;
            picker.RegisterValueChangedCallback(evt => OpenGraph(evt.newValue as TGraph));
            if (ShowGraphPicker) toolbar.Add(picker);
            toolbar.Add(new ToolbarButton(SaveGraph) { text = "校验并保存" });
            toolbar.Add(new ToolbarButton(() => GraphView?.FrameAll()) { text = "显示全部" });
            toolbar.Add(new ToolbarButton(() => { if (graph != null) EditorGUIUtility.PingObject(graph); }) { text = "定位资源" });
            this.Add(toolbar);
            this.Add(new Label(Usage) { style = { whiteSpace = WhiteSpace.Normal, marginBottom = 5, marginTop = 5 } });
            var body = new TwoPaneSplitView(1, 300, TwoPaneSplitViewOrientation.Horizontal)
            {
                viewDataKey = "module-graph-inspector-split",
                style = { flexGrow = 1 }
            };
            canvas = new VisualElement { style = { flexGrow = 1, minWidth = 300 } };
            var inspector = new ScrollView(ScrollViewMode.Vertical) { style = { minWidth = 220 } };
            details = new IMGUIContainer(DrawDetails) { style = { paddingLeft = 8, paddingRight = 8 } };
            inspector.Add(details);
            body.Add(canvas);
            body.Add(inspector);
            this.Add(body);
            Reload();
        }

        public void OpenGraph(TGraph asset)
        {
            if (disposed) throw new ObjectDisposedException(GetType().Name);
            if (graph != asset)
            {
                BindRuntime(null);
                graph = asset;
                selectedNodeId = null;
                selectedConnectId = null;
                pan = Vector3.zero;
                zoom = Vector3.one;
                ReleaseView();
            }
            if (canvas == null) Build(); else Reload();
            // Keep the picker synchronized when opened programmatically by a module.
            this.Q<ObjectField>()?.SetValueWithoutNotify(graph);
        }

        /// <summary>Optional debugger attachment. The host still owns and drives the runtime.</summary>
        public void BindRuntime(BaseGraphRuntime value)
        {
            if (value != null && value.Graph != graph) throw new ArgumentException("Runtime belongs to another graph.");
            if (runtime != null) runtime.NodeVisited -= OnNodeVisited;
            runtime = value;
            if (runtime != null) runtime.NodeVisited += OnNodeVisited;
            GraphView?.HighlightNode(null);
        }

        private void OnNodeVisited(string id)
        {
            // Runtime notifications may originate outside an editor GUI callback.
            this.schedule.Execute(() => GraphView?.HighlightNode(id));
        }

        protected virtual BaseGraphNodeView CreateNodeView(BaseGraphNode node) => new BaseGraphNodeView(node);
        protected virtual BaseGraphBlackboardView CreateBlackboardView(BaseGraphView view) => null;
        protected virtual BaseGraphView CreateGraphView() => new BaseGraphView(this, blackboardRect);
        protected virtual string ValidateGraph(TGraph asset) => asset.Validate();

        // PropertyField also honors a node type's CustomPropertyDrawer. Modules can replace the entire inspector here.
        protected virtual void DrawNodeInspector(BaseGraphNode node, SerializedProperty property)
        {
            property.isExpanded = true;
            EditorGUILayout.PropertyField(property, new GUIContent(node.title), true);
            DrawPortSettings(property.FindPropertyRelative("inputPorts"), "输入端口");
            DrawPortSettings(property.FindPropertyRelative("outputPorts"), "输出端口");
        }

        private static void DrawPortSettings(SerializedProperty ports, string title)
        {
            if (ports == null || ports.arraySize == 0) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            for (int i = 0; i < ports.arraySize; i++)
            {
                var port = ports.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.PropertyField(port.FindPropertyRelative("label"), new GUIContent("名称 " + (i + 1)));
                }
            }
        }

        protected virtual void DrawConnectInspector(BaseGraphConnect connect, SerializedProperty property)
        {
            var end = property.GetEndProperty();
            bool enter = true;
            while (property.NextVisible(enter) && !SerializedProperty.EqualContents(property, end))
            {
                using (new EditorGUI.DisabledScope(property.depth == 2
                    && (property.name == "fromNodeId" || property.name == "fromPortId" || property.name == "toNodeId" || property.name == "toPortId")))
                    EditorGUILayout.PropertyField(property, true);
                enter = false;
            }
        }

        private void RememberViewLayout()
        {
            if (GraphView == null || GraphView.panel == null || float.IsNaN(GraphView.layout.width)) return;
            var transform = GraphView.contentViewContainer.resolvedStyle;
            pan = transform.translate;
            zoom = transform.scale.value;
            var rect = GraphView.BlackboardRect;
            if (GraphView.HasBlackboard && rect.width >= 200 && rect.height >= 160 && !float.IsNaN(rect.x) && !float.IsNaN(rect.y)) blackboardRect = rect;
        }

        private void ReleaseView()
        {
            if (GraphView == null) return;
            GraphView.graphViewChanged = null;
            GraphView = null;
        }

        protected void Reload()
        {
            if (canvas == null) return;
            RememberViewLayout();
            ReleaseView();
            canvas.Clear();
            if (graph == null)
            {
                canvas.Add(new HelpBox("选择或新建一个图配置资源。", HelpBoxMessageType.Info));
                return;
            }
            GraphView = CreateGraphView();
            GraphView.StretchToParentSize();
            canvas.Add(GraphView);
            GraphView.UpdateViewTransform(pan, zoom);
            GraphView.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
        }

        protected void EditGraph(string label, Action change)
        {
            if (graph == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            Undo.RecordObject(graph, label);
            change();
            EditorUtility.SetDirty(graph);
            details.MarkDirtyRepaint();
        }

        BaseGraphAsset IBaseGraphEditorHost.Graph => graph;
        IEnumerable<Type> IBaseGraphEditorHost.NodeTypes => NodeTypes;
        BaseGraphNodeView IBaseGraphEditorHost.CreateNodeView(BaseGraphNode node) => CreateNodeView(node);
        BaseGraphBlackboardView IBaseGraphEditorHost.CreateBlackboardView(BaseGraphView view) => CreateBlackboardView(view);
        void IBaseGraphEditorHost.EditGraph(string label, Action change) => EditGraph(label, change);
        void IBaseGraphEditorHost.SelectNode(BaseGraphNode node)
        {
            selectedNodeId = node.id;
            selectedConnectId = null;
            details.MarkDirtyRepaint();
        }
        void IBaseGraphEditorHost.SelectConnect(BaseGraphConnect connect)
        {
            selectedConnectId = connect.id;
            selectedNodeId = null;
            details.MarkDirtyRepaint();
        }
        void IBaseGraphEditorHost.RebuildGraph() => Reload();

        private void DrawDetails()
        {
            if (graph == null) return;
            EditorGUILayout.LabelField(selectedConnectId == null ? "节点配置" : "连接配置", EditorStyles.boldLabel);
            var node = graph.FindNode(selectedNodeId);
            var connect = graph.connects.Find(item => item != null && item.id == selectedConnectId);
            if (node == null && connect == null)
            {
                EditorGUILayout.HelpBox("选择节点编辑字段。扩展节点的序列化字段会显示在这里。", MessageType.Info);
                return;
            }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                var serialized = new SerializedObject(graph);
                serialized.Update();
                var property = node != null
                    ? serialized.FindProperty("nodes").GetArrayElementAtIndex(graph.nodes.IndexOf(node))
                    : serialized.FindProperty("connects").GetArrayElementAtIndex(graph.connects.IndexOf(connect));
                if (node != null) DrawNodeInspector(node, property);
                else DrawConnectInspector(connect, property);
                int undoGroup = Undo.GetCurrentGroup();
                if (serialized.hasModifiedProperties) Undo.RecordObject(graph, "编辑图配置");
                if (serialized.ApplyModifiedProperties())
                {
                    if (node != null) graph.EditPorts(node.id, _ => { });
                    EditorUtility.SetDirty(graph);
                    Undo.FlushUndoRecordObjects();
                    Undo.CollapseUndoOperations(undoGroup);
                    // A node's fields can change its title or available ports.
                    canvas.schedule.Execute(Reload);
                }
            }
        }

        private void SaveGraph()
        {
            if (graph == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var error = ValidateGraph(graph);
            if (error != null) Debug.LogWarning(error, graph);
            else AssetDatabase.SaveAssetIfDirty(graph);
        }

        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            BindRuntime(null);
            Reload();
        }
    }

}
