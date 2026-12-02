using System;

namespace PMR
{
    [Serializable]
    public abstract class BaseGraphStartNode : BaseGraphNode
    {
        protected BaseGraphStartNode() { title = "开始"; InitializePorts(0, 1); }
        public override int MinimumInputs => 0;
        public override int MaximumInputs => 0;
    }

    [Serializable]
    public abstract class BaseGraphEndNode : BaseGraphNode
    {
        protected BaseGraphEndNode() { title = "结束"; InitializePorts(1, 0); }
        public override int MinimumOutputs => 0;
        public override int MaximumOutputs => 0;
    }

    [Serializable]
    public abstract class BaseGraphManyToManyNode : BaseGraphNode, IBaseGraphMultiInputNode, IBaseGraphMultiOutputNode
    {
        protected BaseGraphManyToManyNode() { title = "多对多"; }
        public BaseGraphPort AddInputPort(string label = null) => AddPort(true, label);
        public bool RemoveInputPort(string portId) => RemovePort(true, portId);
        public BaseGraphPort AddOutputPort(string label = null) => AddPort(false, label);
        public bool RemoveOutputPort(string portId) => RemovePort(false, portId);
    }
}
