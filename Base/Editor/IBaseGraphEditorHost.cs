using System;
using System.Collections.Generic;

namespace PMR.Editor
{
    /// <summary>The upper authoring layer supplies this API; views consume it without depending on a concrete window.</summary>
    public interface IBaseGraphEditorHost
    {
        BaseGraphAsset Graph { get; }
        IEnumerable<Type> NodeTypes { get; }
        BaseGraphNodeView CreateNodeView(BaseGraphNode node);
        BaseGraphBlackboardView CreateBlackboardView(BaseGraphView view);
        void EditGraph(string label, Action change);
        void SelectNode(BaseGraphNode node);
        void SelectConnect(BaseGraphConnect connect);
        void RebuildGraph();
    }
}
