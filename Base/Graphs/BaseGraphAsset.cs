using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PMR
{
    /// <summary>Shared authoring data. Execution and transition rules belong to the consuming module.</summary>
    public abstract class BaseGraphAsset : ScriptableObject
    {
        [SerializeReference] public List<BaseGraphNode> nodes = new List<BaseGraphNode>();
        [SerializeReference] public List<BaseGraphConnect> connects = new List<BaseGraphConnect>();
        [SerializeReference, HideInInspector] public List<BaseGraphProperty> blackboard = new List<BaseGraphProperty>();
        public virtual bool EnableBlackboard => false;

        public BaseGraphNode FindNode(string id) => nodes.Find(node => node != null && node.id == id);

        public virtual BaseGraphConnect CreateConnect() => new BaseGraphConnect();

        // Override for a tree's single-parent rule, typed ports, or module-specific constraints.
        public virtual bool CanConnect(BaseGraphNode from, string output, BaseGraphNode to, string input) =>
            from != null && to != null && from.Outputs.Any(port => port.id == output && port.connectable)
                && to.Inputs.Any(port => port.id == input && port.connectable);

        // Unlike CanConnect (structural validation), this checks room for one additional edge.
        public bool CanAddConnect(BaseGraphNode from, string output, BaseGraphNode to, string input)
        {
            if (!CanConnect(from, output, to, input)) return false;
            if (connects.Any(link => link != null && link.fromNodeId == from.id && link.fromPortId == output
                && link.toNodeId == to.id && link.toPortId == input)) return false;
            return connects.Count(link => link != null && link.fromNodeId == from.id && link.fromPortId == output)
                    < from.GetConnectionLimit(from.Outputs.First(port => port.id == output), false)
                && connects.Count(link => link != null && link.toNodeId == to.id && link.toPortId == input)
                    < to.GetConnectionLimit(to.Inputs.First(port => port.id == input), true);
        }

        public void EditPorts(string nodeId, Action<BaseGraphNode> change)
        {
            var node = FindNode(nodeId) ?? throw new ArgumentException("Unknown node: " + nodeId);
            change(node);
            var inputs = new Dictionary<string, int>();
            var outputs = new Dictionary<string, int>();
            // Keep the earliest edges when reducing a limit, so cleanup is deterministic.
            connects.RemoveAll(connect =>
            {
                if (connect == null) return false;
                var output = connect.fromNodeId == nodeId ? node.Outputs.FirstOrDefault(port => port.id == connect.fromPortId) : null;
                var input = connect.toNodeId == nodeId ? node.Inputs.FirstOrDefault(port => port.id == connect.toPortId) : null;
                if ((connect.fromNodeId == nodeId && output == null) || (connect.toNodeId == nodeId && input == null)) return true;
                int inputCount = 0, outputCount = 0;
                if (input != null) inputs.TryGetValue(input.id, out inputCount);
                if (output != null) outputs.TryGetValue(output.id, out outputCount);
                if ((input != null && inputCount >= node.GetConnectionLimit(input, true)) ||
                    (output != null && outputCount >= node.GetConnectionLimit(output, false))) return true;
                if (input != null) inputs[input.id] = inputCount + 1;
                if (output != null) outputs[output.id] = outputCount + 1;
                return false;
            });
        }

        public virtual string Validate()
        {
            var ids = new HashSet<string>();
            foreach (var node in nodes)
            {
                if (node == null) return "存在丢失类型的节点。";
                if (string.IsNullOrWhiteSpace(node.id) || !ids.Add(node.id)) return "节点 ID 为空或重复。";
                if (!ValidPorts(node.Inputs) || !ValidPorts(node.Outputs)) return "节点端口为空或重复：" + node.title;
                if (node.Inputs.Count < node.MinimumInputs || node.Inputs.Count > node.MaximumInputs ||
                    node.Outputs.Count < node.MinimumOutputs || node.Outputs.Count > node.MaximumOutputs)
                    return "节点端口数量不符合节点类型：" + node.title;
            }
            var links = new HashSet<(string, string, string, string)>();
            var inputs = new Dictionary<(string, string), int>();
            var outputs = new Dictionary<(string, string), int>();
            ids.Clear();
            foreach (var connect in connects)
            {
                if (connect == null) return "存在空连接。";
                if (string.IsNullOrWhiteSpace(connect.id) || !ids.Add(connect.id)) return "连接 ID 为空或重复。";
                var from = FindNode(connect.fromNodeId);
                var to = FindNode(connect.toNodeId);
                if (!CanConnect(from, connect.fromPortId, to, connect.toPortId))
                    return "连接引用了不存在或已禁用的节点端口。";
                if (!links.Add((connect.fromNodeId, connect.fromPortId, connect.toNodeId, connect.toPortId)))
                    return "存在重复连接。";
                var inputKey = (connect.toNodeId, connect.toPortId);
                var outputKey = (connect.fromNodeId, connect.fromPortId);
                inputs.TryGetValue(inputKey, out var inputCount);
                outputs.TryGetValue(outputKey, out var outputCount);
                inputs[inputKey] = inputCount + 1;
                outputs[outputKey] = outputCount + 1;
                if (inputCount >= to.GetConnectionLimit(to.Inputs.First(port => port.id == connect.toPortId), true))
                    return "输入端口超过连线数量限制：" + to.title;
                if (outputCount >= from.GetConnectionLimit(from.Outputs.First(port => port.id == connect.fromPortId), false))
                    return "输出端口超过连线数量限制：" + from.title;
            }
            if (EnableBlackboard)
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in blackboard)
                {
                    if (property == null || string.IsNullOrWhiteSpace(property.key) || !keys.Add(property.key))
                        return "黑板变量名为空或重复。";
                    if (property.ValueType == null) return "黑板变量未提供类型。";
                }
            }
            return null;
        }

        private static bool ValidPorts(IEnumerable<BaseGraphPort> ports)
        {
            if (ports == null) return false;
            var ids = new HashSet<string>();
            return ports.All(port => port != null && !string.IsNullOrWhiteSpace(port.id) && ids.Add(port.id)
                && !string.IsNullOrWhiteSpace(port.label) && port.maxConnections >= -1);
        }
    }

    [Serializable]
    public abstract class BaseGraphNode
    {
        [HideInInspector] public string id = Guid.NewGuid().ToString("N");
        public string title = "Node";
        [HideInInspector] public Vector2 position;

        [SerializeField, HideInInspector] private List<BaseGraphPort> inputPorts = new List<BaseGraphPort> { new BaseGraphPort { id = "In", label = "输入 1" } };
        [SerializeField, HideInInspector] private List<BaseGraphPort> outputPorts = new List<BaseGraphPort> { new BaseGraphPort { id = "Out", label = "输出 1" } };
        public IReadOnlyList<BaseGraphPort> Inputs => inputPorts;
        public IReadOnlyList<BaseGraphPort> Outputs => outputPorts;
        public virtual int MinimumInputs => 1;
        public virtual int MaximumInputs => int.MaxValue;
        public virtual int MinimumOutputs => 1;
        public virtual int MaximumOutputs => int.MaxValue;
        public virtual bool AllowMultipleInputs => true;
        public virtual bool AllowMultipleOutputs => true;

        public int GetConnectionLimit(BaseGraphPort port, bool input)
        {
            if (!port.connectable) return 0;
            if (port.maxConnections == -1) return (input ? AllowMultipleInputs : AllowMultipleOutputs) ? int.MaxValue : 1;
            return port.maxConnections == 0 ? int.MaxValue : port.maxConnections;
        }

        protected void InitializePorts(int inputs, int outputs)
        {
            inputPorts.Clear();
            outputPorts.Clear();
            for (int i = 0; i < inputs; i++) inputPorts.Add(new BaseGraphPort { id = i == 0 ? "In" : Guid.NewGuid().ToString("N"), label = "输入 " + (i + 1) });
            for (int i = 0; i < outputs; i++) outputPorts.Add(new BaseGraphPort { id = i == 0 ? "Out" : Guid.NewGuid().ToString("N"), label = "输出 " + (i + 1) });
        }

        protected BaseGraphPort AddPort(bool input, string label)
        {
            var list = input ? inputPorts : outputPorts;
            if (list.Count >= (input ? MaximumInputs : MaximumOutputs)) throw new InvalidOperationException("Port limit reached.");
            var prefix = input ? "输入 " : "输出 ";
            int suffix = list.Count + 1;
            while (list.Any(port => port.label == prefix + suffix)) suffix++;
            var item = new BaseGraphPort { label = string.IsNullOrWhiteSpace(label) ? prefix + suffix : label };
            list.Add(item);
            return item;
        }

        protected bool RemovePort(bool input, string portId)
        {
            var list = input ? inputPorts : outputPorts;
            if (list.Count <= (input ? MinimumInputs : MinimumOutputs)) return false;
            return list.RemoveAll(port => port.id == portId) > 0;
        }
    }

    public interface IBaseGraphMultiInputNode
    {
        BaseGraphPort AddInputPort(string label = null);
        bool RemoveInputPort(string portId);
    }

    public interface IBaseGraphMultiOutputNode
    {
        BaseGraphPort AddOutputPort(string label = null);
        bool RemoveOutputPort(string portId);
    }

    [Serializable]
    public class BaseGraphPort
    {
        [HideInInspector] public string id = Guid.NewGuid().ToString("N");
        public string label;
        [HideInInspector] public bool connectable = true;
        // -1 inherits the node's bool; 0 is unlimited; positive values are explicit per-port limits.
        [HideInInspector, Min(-1)] public int maxConnections = -1;
    }

    [Serializable]
    public class BaseGraphConnect
    {
        [HideInInspector] public string id = Guid.NewGuid().ToString("N");
        public string fromNodeId;
        public string fromPortId;
        public string toNodeId;
        public string toPortId;
    }

    [Serializable]
    public abstract class BaseGraphProperty
    {
        public string key = "Variable";
        public abstract Type ValueType { get; }
        public abstract object DefaultValue { get; }
        // Override to copy mutable defaults instead of sharing a reference between runtime instances.
        public virtual object CreateRuntimeValue() => DefaultValue;
    }
}
