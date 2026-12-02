using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

#if UNITY_6000_0_OR_NEWER
using PMRTreeViewBase = UnityEditor.IMGUI.Controls.TreeView<int>;
using PMRTreeViewItem = UnityEditor.IMGUI.Controls.TreeViewItem<int>;
using PMRTreeViewState = UnityEditor.IMGUI.Controls.TreeViewState<int>;
#else
using PMRTreeViewBase = UnityEditor.IMGUI.Controls.TreeView;
using PMRTreeViewItem = UnityEditor.IMGUI.Controls.TreeViewItem;
using PMRTreeViewState = UnityEditor.IMGUI.Controls.TreeViewState;
#endif

namespace PMR.Editor
{
    internal sealed class PMR_SearchTreeView<T> : PMRTreeViewBase where T : class
    {
        private readonly Dictionary<int, PMR_SearchTreeNode<T>> nodesById =
            new Dictionary<int, PMR_SearchTreeNode<T>>();
        private readonly HashSet<int> usedIds = new HashSet<int>();
        private IReadOnlyList<PMR_SearchTreeNode<T>> roots = Array.Empty<PMR_SearchTreeNode<T>>();
        private GUIStyle statusStyle;

        public PMR_SearchTreeView(PMRTreeViewState state) : base(state)
        {
            rowHeight = 20f;
            showBorder = true;
            showAlternatingRowBackgrounds = true;
            Reload();
        }

        public event Action<PMR_SearchTreeNode<T>> NodeSelected;
        public event Action<PMR_SearchTreeNode<T>> NodeDoubleClicked;
        public event Action<PMR_SearchTreeNode<T>> NodeContextClicked;
        public Func<IReadOnlyList<PMR_SearchTreeNode<T>>, bool> CanDragNodes;
        public Action<IReadOnlyList<PMR_SearchTreeNode<T>>> StartNodeDrag;
        public Func<PMR_SearchTreeNode<T>, bool, DragAndDropVisualMode> DropOnNode;

        protected override bool CanStartDrag(CanStartDragArgs args) => CanDragNodes?.Invoke(GetSelectedNodes()) ?? false;

        protected override void SetupDragAndDrop(SetupDragAndDropArgs args)
        {
            var nodes = new List<PMR_SearchTreeNode<T>>();
            foreach (int id in args.draggedItemIDs)
            {
                var node = GetNode(id);
                if (node != null) nodes.Add(node);
            }
            if (CanDragNodes?.Invoke(nodes) == true) StartNodeDrag?.Invoke(nodes);
        }

        protected override DragAndDropVisualMode HandleDragAndDrop(DragAndDropArgs args)
        {
            if (args.dragAndDropPosition != DragAndDropPosition.UponItem || args.parentItem == null)
                return DragAndDropVisualMode.Rejected;
            return DropOnNode?.Invoke(GetNode(args.parentItem.id), args.performDrop) ?? DragAndDropVisualMode.Rejected;
        }

        public int NodeCount => nodesById.Count;

        public void SetRoots(IReadOnlyList<PMR_SearchTreeNode<T>> rootNodes)
        {
            roots = rootNodes ?? Array.Empty<PMR_SearchTreeNode<T>>();
            Reload();
        }

        public PMR_SearchTreeNode<T> GetNode(int id)
        {
            nodesById.TryGetValue(id, out PMR_SearchTreeNode<T> node);
            return node;
        }

        public List<PMR_SearchTreeNode<T>> GetSelectedNodes()
        {
            var result = new List<PMR_SearchTreeNode<T>>();
            IList<int> selectedIds = GetSelection();
            if (selectedIds == null) return result;

            for (int i = 0; i < selectedIds.Count; i++)
            {
                PMR_SearchTreeNode<T> node = GetNode(selectedIds[i]);
                if (node != null) result.Add(node);
            }

            return result;
        }

        public int FindId(T value)
        {
            if (ReferenceEquals(value, null)) return 0;

            foreach (KeyValuePair<int, PMR_SearchTreeNode<T>> pair in nodesById)
            {
                if (EqualityComparer<T>.Default.Equals(pair.Value.Value, value))
                    return pair.Key;
            }

            return 0;
        }

        protected override PMRTreeViewItem BuildRoot()
        {
            nodesById.Clear();
            usedIds.Clear();

            var root = new PMRTreeViewItem(0, -1, "Root")
            {
                children = new List<PMRTreeViewItem>()
            };

            for (int i = 0; i < roots.Count; i++)
            {
                PMR_SearchTreeNode<T> node = roots[i];
                if (node == null) continue;
                root.AddChild(BuildItem(node, 0, node.Key));
            }

            SetupDepthsFromParentsAndChildren(root);
            return root;
        }

        protected override bool DoesItemMatchSearch(PMRTreeViewItem item, string search)
        {
            if (string.IsNullOrWhiteSpace(search)) return true;
            if (!nodesById.TryGetValue(item.id, out PMR_SearchTreeNode<T> node)) return false;

            return Contains(node.DisplayName, search) ||
                   Contains(node.SearchText, search) ||
                   Contains(node.Key, search);
        }

        protected override void SelectionChanged(IList<int> selectedIds)
        {
            PMR_SearchTreeNode<T> node = selectedIds != null && selectedIds.Count > 0
                ? GetNode(selectedIds[0])
                : null;
            NodeSelected?.Invoke(node);
        }

        protected override void DoubleClickedItem(int id)
        {
            NodeDoubleClicked?.Invoke(GetNode(id));
        }

        protected override void ContextClickedItem(int id)
        {
            IList<int> selected = GetSelection();
            bool alreadySelected = false;
            if (selected != null)
            {
                for (int i = 0; i < selected.Count; i++)
                {
                    if (selected[i] == id)
                    {
                        alreadySelected = true;
                        break;
                    }
                }
            }

            if (!alreadySelected)
                SetSelection(new[] { id }, TreeViewSelectionOptions.FireSelectionChanged);
            // Otherwise TreeView's unused-event handler opens the background menu over this item's menu.
            if (Event.current != null && Event.current.type == EventType.ContextClick) Event.current.Use();
            NodeContextClicked?.Invoke(GetNode(id));
        }

        protected override void ContextClicked()
        {
            if (Event.current != null && Event.current.type == EventType.ContextClick) Event.current.Use();
            NodeContextClicked?.Invoke(null);
        }

        protected override void RowGUI(RowGUIArgs args)
        {
            if (args.item != null && nodesById.TryGetValue(args.item.id, out PMR_SearchTreeNode<T> rowNode) &&
                rowNode != null && rowNode.RowBackground.a > 0f)
            {
                EditorGUI.DrawRect(args.rowRect, rowNode.RowBackground);
            }

            base.RowGUI(args);

            if (args.item == null) return;
            if (!nodesById.TryGetValue(args.item.id, out PMR_SearchTreeNode<T> node)) return;
            if (node == null || string.IsNullOrWhiteSpace(node.StatusText)) return;

            GUIStyle style = StatusLabelStyle();
            Vector2 size = style.CalcSize(new GUIContent(node.StatusText));
            float width = Mathf.Min(size.x + 16f, Mathf.Max(72f, args.rowRect.width * 0.35f));
            Rect rect = new Rect(
                args.rowRect.xMax - width - 6f,
                args.rowRect.y + 1f,
                width,
                args.rowRect.height - 2f);

            Color background = node.StatusBackground.a > 0f
                ? node.StatusBackground
                : (EditorGUIUtility.isProSkin
                    ? new Color(0.24f, 0.25f, 0.27f, 1f)
                    : new Color(0.86f, 0.88f, 0.90f, 1f));
            EditorGUI.DrawRect(rect, background);
            GUI.Label(rect, node.StatusText, style);
        }

        protected override bool CanMultiSelect(PMRTreeViewItem item)
        {
            return true;
        }

        private PMRTreeViewItem BuildItem(PMR_SearchTreeNode<T> node, int depth, string path)
        {
            int id = CreateStableId(path);
            nodesById[id] = node;

            var item = new PMRTreeViewItem(id, depth, node.DisplayName)
            {
                icon = node.Icon != null
                    ? node.Icon
                    : node.IsGroup
                        ? EditorGUIUtility.FindTexture("Folder Icon")
                        : null
            };

            if (node.Children.Count == 0) return item;

            item.children = new List<PMRTreeViewItem>(node.Children.Count);
            for (int i = 0; i < node.Children.Count; i++)
            {
                PMR_SearchTreeNode<T> child = node.Children[i];
                if (child == null) continue;
                item.AddChild(BuildItem(child, depth + 1, path + "/" + child.Key));
            }

            return item;
        }

        private int CreateStableId(string key)
        {
            unchecked
            {
                const uint offset = 2166136261;
                const uint prime = 16777619;
                uint hash = offset;

                for (int i = 0; i < key.Length; i++)
                {
                    hash ^= key[i];
                    hash *= prime;
                }

                int id = (int)(hash & 0x7FFFFFFF);
                if (id == 0) id = 1;
                while (!usedIds.Add(id))
                {
                    id++;
                    if (id <= 0) id = 1;
                }

                return id;
            }
        }

        private static bool Contains(string source, string search)
        {
            return !string.IsNullOrEmpty(source) &&
                   source.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private GUIStyle StatusLabelStyle()
        {
            if (statusStyle == null)
            {
                statusStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(8, 8, 1, 1)
                };
            }

            statusStyle.normal.textColor = EditorGUIUtility.isProSkin
                ? new Color(0.94f, 0.96f, 0.98f, 1f)
                : new Color(0.16f, 0.17f, 0.18f, 1f);
            return statusStyle;
        }
    }
}
