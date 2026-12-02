using System;
using System.Collections.Generic;

namespace PMR
{
    /// <summary>Per-instance values; changing them never writes defaults back into the graph asset.</summary>
    public abstract class BaseGraphBlackboard
    {
        private readonly Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);
        private readonly Dictionary<string, Type> types = new Dictionary<string, Type>(StringComparer.Ordinal);

        public BaseGraphAsset Graph { get; }

        protected BaseGraphBlackboard(BaseGraphAsset graph)
        {
            Graph = graph ?? throw new ArgumentNullException(nameof(graph));
            Reset();
        }

        public void Reset()
        {
            var nextValues = new Dictionary<string, object>(StringComparer.Ordinal);
            var nextTypes = new Dictionary<string, Type>(StringComparer.Ordinal);
            foreach (var property in Graph.blackboard)
            {
                if (property == null || property.ValueType == null) throw new ArgumentException("Blackboard property must provide its type.");
                var value = property.CreateRuntimeValue();
                CheckValue(property.key, property.ValueType, value);
                nextValues.Add(property.key, value);
                nextTypes.Add(property.key, property.ValueType);
            }
            values.Clear();
            types.Clear();
            foreach (var pair in nextValues) values.Add(pair.Key, pair.Value);
            foreach (var pair in nextTypes) types.Add(pair.Key, pair.Value);
        }

        public T Get<T>(string key)
        {
            if (!values.TryGetValue(key, out var value)) throw new KeyNotFoundException(key);
            return (T)value;
        }

        public void Set<T>(string key, T value)
        {
            if (!types.TryGetValue(key, out var type)) throw new KeyNotFoundException(key);
            CheckValue(key, type, value);
            values[key] = value;
        }

        private static void CheckValue(string key, Type type, object value)
        {
            if ((value == null && type.IsValueType && Nullable.GetUnderlyingType(type) == null) || (value != null && !type.IsInstanceOfType(value)))
                throw new ArgumentException("Blackboard type mismatch: " + key);
        }
    }

    /// <summary>Execution context only; the consumer owns scheduling, traversal and completion semantics.</summary>
    public abstract class BaseGraphRuntime
    {
        public BaseGraphAsset Graph { get; }
        public BaseGraphBlackboard Blackboard { get; private set; }
        public event Action<string> NodeVisited;

        protected BaseGraphRuntime(BaseGraphAsset graph, BaseGraphBlackboard blackboard = null)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            var error = graph.Validate();
            if (error != null) throw new ArgumentException(error, nameof(graph));
            Graph = graph;
            if (graph.EnableBlackboard && (blackboard == null || blackboard.Graph != graph))
                throw new ArgumentException("Provide this graph's own blackboard implementation when EnableBlackboard is true.", nameof(blackboard));
            if (!graph.EnableBlackboard && blackboard != null)
                throw new ArgumentException("Blackboard is disabled for this graph.", nameof(blackboard));
            Blackboard = blackboard;
        }

        // A signal can represent a turn, story choice, external event or one-shot request.
        // Nothing calls this automatically. Modules may also expose their own typed/async entry points.
        public abstract void Execute(object input = null);

        public virtual void ResetBlackboard() => Blackboard?.Reset();

        protected void ReportNodeVisited(string id)
        {
            if (Graph.FindNode(id) == null) throw new ArgumentException("Unknown node: " + id);
            NodeVisited?.Invoke(id);
        }
    }

    /// <summary>The module defines THost (usually its System API); the driver consumes only that contract.</summary>
    public abstract class BaseGraphRuntime<THost> : BaseGraphRuntime where THost : class
    {
        protected THost Host { get; }

        protected BaseGraphRuntime(THost host, BaseGraphAsset graph, BaseGraphBlackboard blackboard = null)
            : base(graph, blackboard)
        {
            Host = host ?? throw new ArgumentNullException(nameof(host));
        }
    }
}
