using System;
using System.Collections.Generic;
using UnityEngine;

namespace PMR.Editor
{
    /// <summary>A stable, searchable node consumed by PMR_SearchTreeEditorWindow.</summary>
    public sealed class PMR_SearchTreeNode<T> where T : class
    {
        private readonly List<PMR_SearchTreeNode<T>> children = new List<PMR_SearchTreeNode<T>>();

        private PMR_SearchTreeNode(string key, string displayName, T value, bool isGroup)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A stable node key is required.", nameof(key));

            Key = key;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? key : displayName;
            Value = value;
            IsGroup = isGroup;
        }

        /// <summary>Stable key used to restore selection across reloads.</summary>
        public string Key { get; }

        public string DisplayName { get; set; }
        public string SearchText { get; set; }
        public string StatusText { get; set; }
        public Color StatusBackground { get; set; }
        public Color RowBackground { get; set; }
        public T Value { get; }
        public bool IsGroup { get; }
        public Texture2D Icon { get; set; }
        public IReadOnlyList<PMR_SearchTreeNode<T>> Children => children;

        public static PMR_SearchTreeNode<T> Group(string key, string displayName)
        {
            return new PMR_SearchTreeNode<T>(key, displayName, null, true);
        }

        public static PMR_SearchTreeNode<T> Item(string key, string displayName, T value)
        {
            if (ReferenceEquals(value, null)) throw new ArgumentNullException(nameof(value));
            return new PMR_SearchTreeNode<T>(key, displayName, value, false);
        }

        public PMR_SearchTreeNode<T> Add(PMR_SearchTreeNode<T> child)
        {
            if (child == null) throw new ArgumentNullException(nameof(child));
            children.Add(child);
            return this;
        }

        public PMR_SearchTreeNode<T> AddRange(IEnumerable<PMR_SearchTreeNode<T>> nodes)
        {
            if (nodes == null) return this;
            foreach (PMR_SearchTreeNode<T> node in nodes)
                Add(node);
            return this;
        }
    }
}
