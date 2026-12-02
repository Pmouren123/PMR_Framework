using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    /// <summary>Window adapter for the same graph component used by embedded detail panes.</summary>
    public abstract class BaseGraphWindow<TGraph> : EditorWindow, IBaseGraphEditorHost where TGraph : BaseGraphAsset
    {
        [SerializeField] private TGraph graph;
        [SerializeField] private BaseGraphEditorState editorState = new BaseGraphEditorState();
        private WindowGraphEditor editor;
        protected BaseGraphView GraphView => editor?.GraphView;
        protected TGraph Graph => editor != null ? editor.Graph : graph;
        protected virtual string Usage => "图配置 · 右键创建业务节点，拖拽端口连线。执行方式由使用此图的模块决定。";
        protected virtual IEnumerable<Type> NodeTypes => TypeCache.GetTypesDerivedFrom<BaseGraphNode>()
            .Where(type => !type.IsAbstract && !type.ContainsGenericParameters
                && type.IsSerializable && type.GetConstructor(Type.EmptyTypes) != null);

        protected virtual void OnEnable() => minSize = new Vector2(900, 600);

        protected virtual void OnDisable() => ReleaseEditor();

        private void ReleaseEditor()
        {
            if (editor == null) return;
            graph = editor.Graph;
            editorState = editor.CaptureState();
            editor.Dispose();
            editor.RemoveFromHierarchy();
            editor = null;
        }

        public virtual void CreateGUI()
        {
            ReleaseEditor();
            rootVisualElement.Clear();
            editor = new WindowGraphEditor(this) { viewDataKey = "base-graph-editor" };
            rootVisualElement.Add(editor);
            editor.OpenGraph(graph);
            editor.RestoreState(editorState);
        }

        public void OpenGraph(TGraph asset)
        {
            graph = asset;
            if (editor == null) CreateGUI();
            else editor.OpenGraph(asset);
        }

        public void BindRuntime(BaseGraphRuntime value) => editor?.BindRuntime(value);
        protected virtual BaseGraphNodeView CreateNodeView(BaseGraphNode node) => new BaseGraphNodeView(node);
        protected virtual BaseGraphBlackboardView CreateBlackboardView(BaseGraphView view) => null;
        protected virtual BaseGraphView CreateGraphView() => new BaseGraphView(this,
            editor != null ? editor.CaptureState().blackboardRect : editorState.blackboardRect);
        protected virtual string ValidateGraph(TGraph asset) => asset.Validate();
        protected virtual void DrawNodeInspector(BaseGraphNode node, SerializedProperty property) => editor.DrawDefaultNodeInspector(node, property);
        protected virtual void DrawConnectInspector(BaseGraphConnect connect, SerializedProperty property) => editor.DrawDefaultConnectInspector(connect, property);
        protected void Reload() => ((IBaseGraphEditorHost)editor)?.RebuildGraph();
        protected void EditGraph(string label, Action change) => ((IBaseGraphEditorHost)editor)?.EditGraph(label, change);

        BaseGraphAsset IBaseGraphEditorHost.Graph => Graph;
        IEnumerable<Type> IBaseGraphEditorHost.NodeTypes => NodeTypes;
        BaseGraphNodeView IBaseGraphEditorHost.CreateNodeView(BaseGraphNode node) => CreateNodeView(node);
        BaseGraphBlackboardView IBaseGraphEditorHost.CreateBlackboardView(BaseGraphView view) => CreateBlackboardView(view);
        void IBaseGraphEditorHost.EditGraph(string label, Action change) => EditGraph(label, change);
        void IBaseGraphEditorHost.SelectNode(BaseGraphNode node) => ((IBaseGraphEditorHost)editor).SelectNode(node);
        void IBaseGraphEditorHost.SelectConnect(BaseGraphConnect connect) => ((IBaseGraphEditorHost)editor).SelectConnect(connect);
        void IBaseGraphEditorHost.RebuildGraph() => Reload();

        private sealed class WindowGraphEditor : BaseGraphEditor<TGraph>
        {
            private readonly BaseGraphWindow<TGraph> owner;
            public WindowGraphEditor(BaseGraphWindow<TGraph> owner) { this.owner = owner; }
            protected override string Usage => owner.Usage;
            protected override bool ShowGraphPicker => true;
            protected override IEnumerable<Type> NodeTypes => owner.NodeTypes;
            protected override BaseGraphNodeView CreateNodeView(BaseGraphNode node) => owner.CreateNodeView(node);
            protected override BaseGraphBlackboardView CreateBlackboardView(BaseGraphView view) => owner.CreateBlackboardView(view);
            protected override BaseGraphView CreateGraphView() => owner.CreateGraphView();
            protected override string ValidateGraph(TGraph asset) => owner.ValidateGraph(asset);
            protected override void DrawNodeInspector(BaseGraphNode node, SerializedProperty property) => owner.DrawNodeInspector(node, property);
            protected override void DrawConnectInspector(BaseGraphConnect connect, SerializedProperty property) => owner.DrawConnectInspector(connect, property);
            public void DrawDefaultNodeInspector(BaseGraphNode node, SerializedProperty property) => base.DrawNodeInspector(node, property);
            public void DrawDefaultConnectInspector(BaseGraphConnect connect, SerializedProperty property) => base.DrawConnectInspector(connect, property);
        }
    }
}
