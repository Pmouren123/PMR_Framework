using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using Object = UnityEngine.Object;

#if UNITY_6000_0_OR_NEWER
using PMRTreeViewState = UnityEditor.IMGUI.Controls.TreeViewState<int>;
#else
using PMRTreeViewState = UnityEditor.IMGUI.Controls.TreeViewState;
#endif

namespace PMR.Editor
{
    /// <summary>
    /// Base EditorWindow for searchable tree navigation on the left and item editing on the right.
    /// UnityEngine.Object items receive their normal Inspector automatically; override DrawItemEditor for other data.
    /// </summary>
    public abstract class PMR_SearchTreeEditorWindow<T> : EditorWindow where T : class
    {
        private const float ToolbarHeight = 22f;
        private const float SplitterWidth = 4f;
        private const float DefaultLeftPaneWidth = 260f;

        [SerializeField] private PMRTreeViewState treeState;
        [SerializeField] private string searchText = string.Empty;
        [SerializeField] private float leftPaneWidth = DefaultLeftPaneWidth;
        [SerializeField] private bool hasInitializedTree;

        private SearchField searchField;
        private PMR_SearchTreeView<T> treeView;
        private PMR_SearchTreeNode<T> selectedNode;
        private UnityEditor.Editor cachedEditor;
        private Object cachedEditorTarget;
        private Vector2 detailsScroll;
        private bool hasLoadedTree;

        protected PMR_SearchTreeNode<T> SelectedNode => selectedNode;
        protected T SelectedItem => selectedNode != null ? selectedNode.Value : null;

        protected IReadOnlyList<PMR_SearchTreeNode<T>> SelectedNodes =>
            treeView != null ? treeView.GetSelectedNodes() : Array.Empty<PMR_SearchTreeNode<T>>();

        protected IReadOnlyList<T> SelectedItems
        {
            get
            {
                var result = new List<T>();
                IReadOnlyList<PMR_SearchTreeNode<T>> nodes = SelectedNodes;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (nodes[i] != null && nodes[i].Value != null)
                        result.Add(nodes[i].Value);
                }

                return result;
            }
        }

        protected virtual float MinimumLeftPaneWidth => 170f;
        protected virtual float MinimumRightPaneWidth => 260f;
        protected virtual bool AutoReloadOnProjectChange => true;
        protected virtual bool ExpandTreeOnFirstLoad => true;
        protected virtual bool ShowPingButton => true;
        protected virtual bool ShowCreateButton => true;
        protected virtual bool ShowDeleteButton => true;
        protected virtual bool ShowDefaultContextItems => true;
        protected virtual bool EnableBackgroundContextMenu => false;
        protected virtual bool ShowDeleteForMultiSelection => false;
        protected virtual bool ShowDefaultContextItemsForMultiSelection => true;
        protected virtual float WindowHeaderHeight => 0f;

        /// <summary>Builds root nodes. Keys must remain stable to preserve selection across reloads.</summary>
        protected abstract IEnumerable<PMR_SearchTreeNode<T>> BuildTree();

        /// <summary>Optional full-width header above the split panes, such as a tab bar.</summary>
        protected virtual void DrawWindowHeader(Rect rect) { }

        /// <summary>Apply a query from a detail-pane shortcut using the normal tree search.</summary>
        protected void SetSearchText(string query)
        {
            EnsureTree();
            searchText = query ?? string.Empty;
            treeView.searchString = searchText;
            Repaint();
        }

        protected virtual void OnEnable()
        {
            minSize = new Vector2(480f, 280f);
            EnsureTree();
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.projectChanged += OnProjectChanged;
            ReloadTree();
        }

        protected virtual void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.projectChanged -= OnProjectChanged;
            DestroyCachedEditor();
        }

        protected virtual void OnGUI()
        {
            EnsureTree();
            if (!hasLoadedTree) ReloadTree();

            float headerHeight = Mathf.Max(0f, WindowHeaderHeight);
            float contentY = headerHeight;
            float contentHeight = Mathf.Max(0f, position.height - contentY);

            float maxLeft = Mathf.Max(MinimumLeftPaneWidth, position.width - MinimumRightPaneWidth - SplitterWidth);
            leftPaneWidth = Mathf.Clamp(leftPaneWidth, MinimumLeftPaneWidth, maxLeft);

            if (headerHeight > 0f)
                DrawWindowHeader(new Rect(0f, 0f, position.width, headerHeight));

            Rect leftToolbarRect = new Rect(0f, contentY, leftPaneWidth, ToolbarHeight);
            Rect rightToolbarRect = new Rect(
                leftPaneWidth + SplitterWidth,
                contentY,
                Mathf.Max(0f, position.width - leftPaneWidth - SplitterWidth),
                ToolbarHeight);
            Rect treeRect = new Rect(
                0f,
                contentY + ToolbarHeight,
                leftPaneWidth,
                Mathf.Max(0f, contentHeight - ToolbarHeight));
            Rect splitterRect = new Rect(
                leftPaneWidth,
                contentY,
                SplitterWidth,
                contentHeight);
            Rect detailsRect = new Rect(
                leftPaneWidth + SplitterWidth,
                contentY + ToolbarHeight,
                Mathf.Max(0f, position.width - leftPaneWidth - SplitterWidth),
                Mathf.Max(0f, contentHeight - ToolbarHeight));

            DrawLeftToolbar(leftToolbarRect);
            DrawRightToolbar(rightToolbarRect);
            treeView.OnGUI(treeRect);
            DrawDetails(detailsRect);
            DrawSplitter(splitterRect);
        }

        /// <summary>Rebuilds the tree while preserving selection when node keys stay unchanged.</summary>
        public void ReloadTree()
        {
            EnsureTree();

            int selectedId = treeView.GetSelection().FirstOrDefault();
            var nodes = new List<PMR_SearchTreeNode<T>>();

            try
            {
                IEnumerable<PMR_SearchTreeNode<T>> built = BuildTree();
                if (built != null) nodes.AddRange(built.Where(node => node != null));
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

            treeView.SetRoots(nodes);
            treeView.searchString = searchText ?? string.Empty;

            if (!hasInitializedTree && ExpandTreeOnFirstLoad)
                treeView.ExpandAll();

            hasInitializedTree = true;
            hasLoadedTree = true;

            PMR_SearchTreeNode<T> restoredNode = selectedId != 0 ? treeView.GetNode(selectedId) : null;
            if (restoredNode != null)
            {
                treeView.SetSelection(new[] { selectedId }, TreeViewSelectionOptions.RevealAndFrame);
                SetSelectedNode(restoredNode);
            }
            else
            {
                treeView.SetSelection(Array.Empty<int>());
                SetSelectedNode(null);
            }

            Repaint();
        }

        /// <summary>Selects and reveals an item if it exists in the current tree.</summary>
        protected bool SelectItem(T item)
        {
            EnsureTree();
            int id = treeView.FindId(item);
            if (id == 0) return false;

            treeView.SetSelection(new[] { id }, TreeViewSelectionOptions.FireSelectionChanged | TreeViewSelectionOptions.RevealAndFrame);
            treeView.FrameItem(id);
            return true;
        }

        /// <summary>Override to add controls between the detail title and built-in action buttons.</summary>
        protected virtual void DrawDetailsToolbar(PMR_SearchTreeNode<T> node) { }

        /// <summary>Override to draw a custom editor. The default handles UnityEngine.Object values.</summary>
        protected virtual void DrawItemEditor(T item)
        {
            Object unityObject = item as Object;
            if (unityObject == null)
            {
                EditorGUILayout.HelpBox(
                    "Override DrawItemEditor to edit non-Unity object data.",
                    MessageType.Info);
                return;
            }

            if (cachedEditorTarget != unityObject || cachedEditor == null)
            {
                DestroyCachedEditor();
                cachedEditorTarget = unityObject;
                UnityEditor.Editor.CreateCachedEditor(unityObject, null, ref cachedEditor);
            }

            cachedEditor?.OnInspectorGUI();
        }

        /// <summary>Override to show group metadata instead of the default child count.</summary>
        protected virtual void DrawGroupEditor(PMR_SearchTreeNode<T> group)
        {
            EditorGUILayout.LabelField(group.DisplayName, EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"{group.Children.Count} items", EditorStyles.miniLabel);
        }

        protected virtual void OnNodeSelected(PMR_SearchTreeNode<T> node) { }

        protected virtual void OnItemDoubleClicked(T item)
        {
            Object unityObject = item as Object;
            if (unityObject == null) return;

            Selection.activeObject = unityObject;
            EditorGUIUtility.PingObject(unityObject);
        }

        protected virtual bool CanCreateItem(PMR_SearchTreeNode<T> contextNode) => false;
        protected virtual void CreateItem(PMR_SearchTreeNode<T> contextNode) { }
        protected virtual bool CanDeleteItem(T item) => false;
        protected virtual void DeleteItem(T item) { }

        /// <summary>Add custom entries to an item's context menu.</summary>
        protected virtual void BuildItemContextMenu(GenericMenu menu, PMR_SearchTreeNode<T> node) { }
        protected virtual bool CanStartItemDrag(IReadOnlyList<PMR_SearchTreeNode<T>> nodes) => false;
        protected virtual void StartItemDrag(IReadOnlyList<PMR_SearchTreeNode<T>> nodes) { }
        protected virtual DragAndDropVisualMode HandleItemDrop(PMR_SearchTreeNode<T> target, bool performDrop) => DragAndDropVisualMode.Rejected;

        protected virtual bool ConfirmDeleteItem(T item)
        {
            return EditorUtility.DisplayDialog(
                "Delete item",
                "Delete the selected item? This action is handled by the derived window.",
                "Delete",
                "Cancel");
        }

        private void EnsureTree()
        {
            if (treeState == null) treeState = new PMRTreeViewState();
            if (searchField == null) searchField = new SearchField();
            if (treeView != null) return;

            treeView = new PMR_SearchTreeView<T>(treeState);
            treeView.NodeSelected += SetSelectedNode;
            treeView.NodeDoubleClicked += HandleNodeDoubleClicked;
            treeView.NodeContextClicked += ShowNodeContextMenu;
            treeView.CanDragNodes = CanStartItemDrag;
            treeView.StartNodeDrag = StartItemDrag;
            treeView.DropOnNode = HandleItemDrop;
        }

        private void DrawLeftToolbar(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.toolbar);

            const float buttonWidth = 24f;
            float xMax = rect.xMax;

            Rect refreshRect = new Rect(xMax - buttonWidth, rect.y, buttonWidth, rect.height);
            xMax -= buttonWidth;

            bool canCreate = ShowCreateButton && CanCreateItem(selectedNode);
            Rect addRect = default;
            if (canCreate)
            {
                addRect = new Rect(xMax - buttonWidth, rect.y, buttonWidth, rect.height);
                xMax -= buttonWidth;
            }

            Rect searchRect = new Rect(rect.x + 3f, rect.y + 1f, Mathf.Max(30f, xMax - rect.x - 5f), rect.height - 2f);
            string nextSearch = searchField.OnToolbarGUI(searchRect, searchText ?? string.Empty);
            if (!string.Equals(nextSearch, searchText, StringComparison.Ordinal))
            {
                searchText = nextSearch;
                treeView.searchString = searchText;
            }

            if (canCreate)
            {
                GUIContent addContent = EditorGUIUtility.IconContent("Toolbar Plus");
                addContent.tooltip = "Create item";
                if (GUI.Button(addRect, addContent, EditorStyles.toolbarButton))
                    RequestCreate();
            }

            GUIContent refreshContent = EditorGUIUtility.IconContent("Refresh");
            refreshContent.tooltip = "Refresh tree";
            if (GUI.Button(refreshRect, refreshContent, EditorStyles.toolbarButton))
                ReloadTree();
        }

        private void DrawRightToolbar(Rect rect)
        {
            GUILayout.BeginArea(rect);
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar, GUILayout.Height(ToolbarHeight));

            string title = selectedNode != null ? selectedNode.DisplayName : "No selection";
            GUILayout.Label(title, EditorStyles.boldLabel, GUILayout.MinWidth(60f));
            GUILayout.FlexibleSpace();

            DrawDetailsToolbar(selectedNode);

            if (ShowPingButton)
            {
                Object selectedObject = SelectedItem as Object;
                using (new EditorGUI.DisabledScope(selectedObject == null))
                {
                    var pingContent = new GUIContent("Ping", "Locate object");
                    if (GUILayout.Button(pingContent, EditorStyles.toolbarButton, GUILayout.Width(42f)))
                    {
                        Selection.activeObject = selectedObject;
                        EditorGUIUtility.PingObject(selectedObject);
                    }
                }
            }

            if (ShowDeleteButton)
            {
                bool canDelete = SelectedItem != null && CanDeleteItem(SelectedItem);
                using (new EditorGUI.DisabledScope(!canDelete))
                {
                    GUIContent deleteContent = EditorGUIUtility.IconContent("TreeEditor.Trash");
                    deleteContent.tooltip = "Delete item";
                    if (GUILayout.Button(deleteContent, EditorStyles.toolbarButton, GUILayout.Width(26f)))
                        RequestDelete();
                }
            }

            EditorGUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        protected virtual void DrawDetails(Rect rect)
        {
            GUILayout.BeginArea(rect, EditorStyles.inspectorDefaultMargins);
            detailsScroll = EditorGUILayout.BeginScrollView(detailsScroll);

            if (selectedNode == null)
            {
                GUILayout.FlexibleSpace();
                EditorGUILayout.LabelField("No selection", EditorStyles.centeredGreyMiniLabel);
                GUILayout.FlexibleSpace();
            }
            else if (selectedNode.IsGroup)
            {
                DrawGroupEditor(selectedNode);
            }
            else if (selectedNode.Value != null)
            {
                DrawItemEditor(selectedNode.Value);
            }

            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawSplitter(Rect rect)
        {
            EditorGUI.DrawRect(rect, EditorGUIUtility.isProSkin
                ? new Color(0.10f, 0.10f, 0.10f, 1f)
                : new Color(0.62f, 0.62f, 0.62f, 1f));
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.ResizeHorizontal);

            int controlId = GUIUtility.GetControlID("PMR_SearchTreeSplitter".GetHashCode(), FocusType.Passive, rect);
            Event current = Event.current;

            switch (current.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                    if (current.button == 0 && rect.Contains(current.mousePosition))
                    {
                        GUIUtility.hotControl = controlId;
                        current.Use();
                    }
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == controlId)
                    {
                        float maxLeft = Mathf.Max(MinimumLeftPaneWidth, position.width - MinimumRightPaneWidth - SplitterWidth);
                        leftPaneWidth = Mathf.Clamp(current.mousePosition.x, MinimumLeftPaneWidth, maxLeft);
                        Repaint();
                        current.Use();
                    }
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl == controlId)
                    {
                        GUIUtility.hotControl = 0;
                        current.Use();
                    }
                    break;
            }
        }

        private void SetSelectedNode(PMR_SearchTreeNode<T> node)
        {
            if (ReferenceEquals(selectedNode, node)) return;

            // Rebuilding navigation nodes must not dispose an Inspector still editing the same object.
            if (!ReferenceEquals(selectedNode?.Value, node?.Value)) DestroyCachedEditor();
            selectedNode = node;
            detailsScroll = Vector2.zero;
            OnNodeSelected(node);
            Repaint();
        }

        private void HandleNodeDoubleClicked(PMR_SearchTreeNode<T> node)
        {
            if (node == null || node.IsGroup || node.Value == null) return;
            OnItemDoubleClicked(node.Value);
        }

        private void ShowNodeContextMenu(PMR_SearchTreeNode<T> node)
        {
            var menu = new GenericMenu();
            if (node == null)
            {
                if (!EnableBackgroundContextMenu) return;
                BuildItemContextMenu(menu, null);
                if (menu.GetItemCount() > 0) menu.ShowAsContext();
                return;
            }
            bool hasMultiSelection = SelectedNodes.Count > 1;
            bool showDefaultItems = ShowDefaultContextItems && (!hasMultiSelection || ShowDefaultContextItemsForMultiSelection);
            if (showDefaultItems && !node.IsGroup && node.Value is Object unityObject && unityObject != null)
            {
                menu.AddItem(new GUIContent("Locate"), false, () =>
                {
                    Selection.activeObject = unityObject;
                    EditorGUIUtility.PingObject(unityObject);
                });
            }
            else if (showDefaultItems)
            {
                menu.AddDisabledItem(new GUIContent("Locate"));
            }

            if (showDefaultItems)
            {
                if (CanCreateItem(node))
                    menu.AddItem(new GUIContent("Create"), false, RequestCreate);
                else
                    menu.AddDisabledItem(new GUIContent("Create"));

                if (!node.IsGroup && node.Value != null && CanDeleteItem(node.Value) &&
                    (!hasMultiSelection || ShowDeleteForMultiSelection))
                    menu.AddItem(new GUIContent("Delete"), false, RequestDelete);
                else
                    menu.AddDisabledItem(new GUIContent("Delete"));
            }

            BuildItemContextMenu(menu, node);
            menu.ShowAsContext();
        }

        private void RequestCreate()
        {
            if (!CanCreateItem(selectedNode)) return;
            CreateItem(selectedNode);
            ReloadTree();
        }

        private void RequestDelete()
        {
            T item = SelectedItem;
            if (item == null || !CanDeleteItem(item) || !ConfirmDeleteItem(item)) return;

            DeleteItem(item);
            ReloadTree();
        }

        private void OnUndoRedo()
        {
            ReloadTree();
        }

        private void OnProjectChanged()
        {
            if (AutoReloadOnProjectChange) ReloadTree();
        }

        private void DestroyCachedEditor()
        {
            if (cachedEditor != null) DestroyImmediate(cachedEditor);
            cachedEditor = null;
            cachedEditorTarget = null;
        }
    }
}
