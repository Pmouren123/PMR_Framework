using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace PMR.Editor
{
    internal sealed class PMR_SearchTreeView<T> : TreeView<int> where T : class
    {
        private readonly Dictionary<int, PMR_SearchTreeNode<T>> nodesById =
            new Dictionary<int, PMR_SearchTreeNode<T>>();
        private readonly HashSet<int> usedIds = new HashSet<int>();
        private IReadOnlyList<PMR_SearchTreeNode<T>> roots = Array.Empty<PMR_SearchTreeNode<T>>();

        public PMR_SearchTreeView(TreeViewState<int> state) : base(state)
        {
            rowHeight = 20f;
            showBorder = true;
            showAlternatingRowBackgrounds = true;
            Reload();
        }

        public event Action<PMR_SearchTreeNode<T>> NodeSelected;
        public event Action<PMR_SearchTreeNode<T>> NodeDoubleClicked;
        public event Action<PMR_SearchTreeNode<T>> NodeContextClicked;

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

        protected override TreeViewItem<int> BuildRoot()
        {
            nodesById.Clear();
            usedIds.Clear();

            var root = new TreeViewItem<int>(0, -1, "Root")
            {
                children = new List<TreeViewItem<int>>()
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

        protected override bool DoesItemMatchSearch(TreeViewItem<int> item, string search)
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
            SetSelection(new[] { id }, TreeViewSelectionOptions.FireSelectionChanged);
            NodeContextClicked?.Invoke(GetNode(id));
        }

        protected override bool CanMultiSelect(TreeViewItem<int> item)
        {
            return false;
        }

        private TreeViewItem<int> BuildItem(PMR_SearchTreeNode<T> node, int depth, string path)
        {
            int id = CreateStableId(path);
            nodesById[id] = node;

            var item = new TreeViewItem<int>(id, depth, node.DisplayName)
            {
                icon = node.Icon != null
                    ? node.Icon
                    : node.IsGroup
                        ? EditorGUIUtility.FindTexture("Folder Icon")
                        : null
            };

            if (node.Children.Count == 0) return item;

            item.children = new List<TreeViewItem<int>>(node.Children.Count);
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
    }
}
