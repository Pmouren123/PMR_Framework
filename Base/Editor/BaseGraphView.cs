using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;
using Node = UnityEditor.Experimental.GraphView.Node;

namespace PMR.Editor
{
    public class BaseGraphNodeView : Node
    {
        public BaseGraphNode Data { get; }
        public Action<BaseGraphNode> Selected;
        public Action<string, Action> PortsChanged;

        public BaseGraphNodeView(BaseGraphNode data)
        {
            Data = data;
            title = data.title;
            viewDataKey = data.id;
            SetPosition(new Rect(data.position, new Vector2(180, 120)));
            foreach (var port in data.Inputs) inputContainer.Add(CreatePortRow(port, Direction.Input));
            foreach (var port in data.Outputs) outputContainer.Add(CreatePortRow(port, Direction.Output));
            if (data is IBaseGraphMultiInputNode multiInput)
                extensionContainer.Add(new Button(() => PortsChanged?.Invoke("添加输入端口", () => multiInput.AddInputPort())) { text = "+ 输入端口" });
            if (data is IBaseGraphMultiOutputNode multiOutput)
                extensionContainer.Add(new Button(() => PortsChanged?.Invoke("添加输出端口", () => multiOutput.AddOutputPort())) { text = "+ 输出端口" });
            RefreshExpandedState();
            RefreshPorts();
        }

        private VisualElement CreatePortRow(BaseGraphPort data, Direction direction)
        {
            var port = CreatePort(data, direction);
            bool input = direction == Direction.Input;
            if ((input && Data is IBaseGraphMultiInputNode) || (!input && Data is IBaseGraphMultiOutputNode))
            {
                var remove = new Button(() => PortsChanged?.Invoke("删除端口", () =>
                {
                    if (input) ((IBaseGraphMultiInputNode)Data).RemoveInputPort(data.id);
                    else ((IBaseGraphMultiOutputNode)Data).RemoveOutputPort(data.id);
                })) { text = "−", tooltip = "删除此端口及相关连接" };
                remove.SetEnabled((input ? Data.Inputs.Count > Data.MinimumInputs : Data.Outputs.Count > Data.MinimumOutputs));
                port.Add(remove);
            }
            // GraphView's built-in node deletion expects ports directly under the input/output containers.
            return port;
        }

        protected virtual Port CreatePort(BaseGraphPort data, Direction direction)
        {
            int limit = Data.GetConnectionLimit(data, direction == Direction.Input);
            var port = Port.Create<BaseGraphEdgeView>(Orientation.Horizontal, direction,
                limit == 1 ? Port.Capacity.Single : Port.Capacity.Multi, typeof(BaseGraphConnect));
            port.portName = data.label;
            port.userData = data.id;
            port.tooltip = !data.connectable ? "禁止连线" : limit == int.MaxValue ? "连线数量不限" : "最多 " + limit + " 条连线";
            // Keep the port's settings/delete controls usable while disabling its connector.
            if (!data.connectable)
            {
                var connector = port.Q("connector");
                if (connector != null) connector.SetEnabled(false);
                port.style.opacity = 0.5f;
            }
            return port;
        }

        public override void OnSelected()
        {
            base.OnSelected();
            Selected?.Invoke(Data);
        }
    }

    public class BaseGraphEdgeView : Edge
    {
        public Action<BaseGraphConnect> Selected;

        public override void OnSelected()
        {
            base.OnSelected();
            if (userData is BaseGraphConnect connect) Selected?.Invoke(connect);
        }
    }

    public abstract class BaseGraphBlackboardView : Blackboard, IResizable
    {
        protected IBaseGraphEditorHost Host { get; }

        protected BaseGraphBlackboardView(BaseGraphView graphView, IBaseGraphEditorHost host) : base(graphView)
        {
            Host = host ?? throw new ArgumentNullException(nameof(host));
            scrollable = true;
            capabilities |= Capabilities.Resizable;
            style.position = Position.Absolute;
            style.minWidth = 200;
            style.minHeight = 160;
            hierarchy.Add(new ResizableElement());
        }

        public void OnStartResize() { }
        public void OnResized() { }
    }

    /// <summary>GraphView adaptation only; cycle, tree and transition policies belong to the module.</summary>
    public class BaseGraphView : GraphView
    {
        private readonly BaseGraphAsset graph;
        private readonly IBaseGraphEditorHost host;
        private readonly Action<string, Action> edit;
        private readonly Dictionary<string, BaseGraphNodeView> views = new Dictionary<string, BaseGraphNodeView>();
        private readonly IEnumerable<Type> nodeTypes;
        private readonly Blackboard blackboard;
        private readonly Action<BaseGraphConnect> connectSelected;
        public bool HasBlackboard => blackboard != null;
        public Rect BlackboardRect => blackboard != null ? blackboard.GetPosition() : default;

        public BaseGraphView(IBaseGraphEditorHost host, Rect blackboardRect)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            graph = host.Graph ?? throw new ArgumentException("The editor host must provide a graph.", nameof(host));
            edit = host.EditGraph;
            connectSelected = host.SelectConnect;
            nodeTypes = host.NodeTypes.ToArray();
            SetupZoom(ContentZoomer.DefaultMinScale, ContentZoomer.DefaultMaxScale);
            this.AddManipulator(new ContentDragger());
            this.AddManipulator(new SelectionDragger());
            this.AddManipulator(new RectangleSelector());
            Insert(0, new GridBackground());
            foreach (var node in graph.nodes)
            {
                if (node == null || string.IsNullOrEmpty(node.id) || views.ContainsKey(node.id)) continue;
                var view = host.CreateNodeView(node);
                view.Selected = host.SelectNode;
                view.PortsChanged = (label, change) => EditNodePorts(node, label, change);
                views.Add(node.id, view);
                AddElement(view);
            }
            foreach (var connect in graph.connects)
            {
                if (connect == null) continue;
                var output = FindPort(connect.fromNodeId, connect.fromPortId, Direction.Output);
                var input = FindPort(connect.toNodeId, connect.toPortId, Direction.Input);
                if (output == null || input == null) continue;
                var edge = new BaseGraphEdgeView { output = output, input = input, Selected = connectSelected };
                output.Connect(edge);
                input.Connect(edge);
                edge.userData = connect;
                AddElement(edge);
            }
            graphViewChanged = OnGraphChanged;
            if (graph.EnableBlackboard)
            {
                blackboard = host.CreateBlackboardView(this)
                    ?? throw new InvalidOperationException("Enabled blackboards require a module-owned BaseGraphBlackboardView factory.");
                blackboard.SetPosition(blackboardRect);
                Add(blackboard);
            }
        }

        public override List<Port> GetCompatiblePorts(Port start, NodeAdapter adapter)
        {
            return ports.Where(port => port != start && port.direction != start.direction && port.portType == start.portType
                && (start.direction == Direction.Output
                    ? graph.CanAddConnect(((BaseGraphNodeView)start.node).Data, (string)start.userData, ((BaseGraphNodeView)port.node).Data, (string)port.userData)
                    : graph.CanAddConnect(((BaseGraphNodeView)port.node).Data, (string)port.userData, ((BaseGraphNodeView)start.node).Data, (string)start.userData))).ToList();
        }

        public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            base.BuildContextualMenu(evt);
            if (evt.target != this && evt.target != contentViewContainer) return;
            var point = contentViewContainer.WorldToLocal(evt.mousePosition);
            foreach (var type in nodeTypes)
            {
                if (type.IsAbstract) continue;
                evt.menu.AppendAction("创建节点/" + type.Name, _ => AddNode(type, point));
            }
        }

        public void AddNode(Type type, Vector2 position)
        {
            if (type == null || type.IsAbstract || !nodeTypes.Contains(type)) throw new ArgumentException("Node type must be a registered concrete business node: " + type);
            var node = (BaseGraphNode)Activator.CreateInstance(type);
            node.id = Guid.NewGuid().ToString("N");
            node.position = position;
            edit("创建图节点", () => graph.nodes.Add(node));
            // Build through the owning window's factory on the next GUI update.
            RequestRebuild();
        }

        private void RequestRebuild() => schedule.Execute(host.RebuildGraph);

        public void EditNodePorts(BaseGraphNode node, string label, Action change)
        {
            edit(label, () => graph.EditPorts(node.id, _ => change()));
            RequestRebuild();
        }

        private Port FindPort(string nodeId, string portId, Direction direction)
        {
            if (nodeId == null || !views.TryGetValue(nodeId, out var view)) return null;
            return view.Query<Port>().ToList().FirstOrDefault(port => port.direction == direction && (string)port.userData == portId);
        }

        private GraphViewChange OnGraphChanged(GraphViewChange change)
        {
            if (change.elementsToRemove != null)
            {
                var removedNodes = new HashSet<Node>(change.elementsToRemove.OfType<BaseGraphNodeView>());
                var incidentEdges = edges.Where(edge => removedNodes.Contains(edge.input?.node) || removedNodes.Contains(edge.output?.node)).ToList();
                foreach (var edge in incidentEdges)
                    if (!change.elementsToRemove.Contains(edge)) change.elementsToRemove.Add(edge);
            }
            edit("修改图配置", () =>
            {
                if (change.elementsToRemove != null)
                {
                    var removed = new HashSet<string>(change.elementsToRemove.OfType<BaseGraphNodeView>().Select(view => view.Data.id));
                    graph.nodes.RemoveAll(node => node != null && removed.Contains(node.id));
                    graph.connects.RemoveAll(connect => connect != null && (removed.Contains(connect.fromNodeId) || removed.Contains(connect.toNodeId)));
                    foreach (var edge in change.elementsToRemove.OfType<Edge>())
                        graph.connects.Remove(edge.userData as BaseGraphConnect);
                    foreach (var id in removed) views.Remove(id);
                }
                if (change.movedElements != null)
                    foreach (var view in change.movedElements.OfType<BaseGraphNodeView>()) view.Data.position = view.GetPosition().position;
                if (change.edgesToCreate != null)
                {
                    var accepted = new List<Edge>();
                    foreach (var edge in change.edgesToCreate)
                    {
                        var from = ((BaseGraphNodeView)edge.output.node).Data.id;
                        var to = ((BaseGraphNodeView)edge.input.node).Data.id;
                        var fromPort = (string)edge.output.userData;
                        var toPort = (string)edge.input.userData;
                        if (graph.connects.Any(item => item != null && item.fromNodeId == from && item.toNodeId == to
                            && item.fromPortId == fromPort && item.toPortId == toPort)) continue;
                        if (!graph.CanAddConnect(graph.FindNode(from), fromPort, graph.FindNode(to), toPort)) continue;
                        var connect = graph.CreateConnect();
                        connect.id = Guid.NewGuid().ToString("N");
                        connect.fromNodeId = from;
                        connect.fromPortId = fromPort;
                        connect.toNodeId = to;
                        connect.toPortId = toPort;
                        graph.connects.Add(connect);
                        edge.userData = connect;
                        if (edge is BaseGraphEdgeView edgeView) edgeView.Selected = connectSelected;
                        accepted.Add(edge);
                    }
                    change.edgesToCreate = accepted;
                }
            });
            return change;
        }

        public void HighlightNode(string id)
        {
            foreach (var pair in views)
            {
                StyleColor color = pair.Key == id ? new StyleColor(new Color(0.3f, 0.85f, 0.45f)) : new StyleColor(StyleKeyword.Null);
                pair.Value.style.borderTopColor = color;
                pair.Value.style.borderBottomColor = color;
                pair.Value.style.borderLeftColor = color;
                pair.Value.style.borderRightColor = color;
            }
        }
    }
}
