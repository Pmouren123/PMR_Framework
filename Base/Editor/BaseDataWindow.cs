using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PMR.Editor
{
    // Shared navigation only. Each game module owns its data type, inspector and operations.
    public abstract class BaseDataWindow<T> : PMR_SearchTreeEditorWindow<T> where T : ScriptableObject
    {
        private VisualElement detailElement;
        private T detailTarget;

        /// <summary>Return a retained-mode detail view (including BaseGraphEditor), or null for the existing IMGUI Inspector.</summary>
        protected virtual VisualElement CreateItemEditorElement(T item) => null;

        public virtual void CreateGUI()
        {
            ReleaseDetailElement();
            rootVisualElement.Clear();
            var navigation = new IMGUIContainer(OnGUI);
            navigation.StretchToParentSize();
            rootVisualElement.Add(navigation);
            UpdateDetailElement(SelectedItem);
        }

        protected override void OnNodeSelected(PMR_SearchTreeNode<T> node)
        {
            base.OnNodeSelected(node);
            UpdateDetailElement(node != null && !node.IsGroup ? node.Value : null);
        }

        private void UpdateDetailElement(T item)
        {
            if (detailTarget == item) return;
            ReleaseDetailElement();
            detailTarget = item;
            if (item == null) return;
            detailElement = CreateItemEditorElement(item);
            if (detailElement == null) return;
            detailElement.style.position = Position.Absolute;
            // Stay hidden until the IMGUI host reports the exact right-hand rectangle.
            detailElement.style.display = DisplayStyle.None;
            rootVisualElement.Add(detailElement);
        }

        protected override void DrawDetails(Rect rect)
        {
            UpdateDetailElement(SelectedItem);
            if (detailElement == null) { base.DrawDetails(rect); return; }
            detailElement.style.left = rect.x;
            detailElement.style.top = rect.y;
            detailElement.style.width = rect.width;
            detailElement.style.height = rect.height;
            detailElement.style.display = DisplayStyle.Flex;
        }

        private void ReleaseDetailElement()
        {
            if (detailElement is IDisposable disposable) disposable.Dispose();
            detailElement?.RemoveFromHierarchy();
            detailElement = null;
            detailTarget = null;
        }

        protected override void OnDisable()
        {
            ReleaseDetailElement();
            base.OnDisable();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            minSize = new Vector2(800, 620);
        }
        protected virtual string SearchRoot => "Assets";
        protected abstract string Folder { get; }
        protected abstract string Usage { get; }
        protected abstract string Validate(T item);
        protected override bool ShowDeleteButton => false;
        protected override float WindowHeaderHeight => 48;
        protected override void DrawWindowHeader(Rect rect) => GUI.Label(rect, Usage, EditorStyles.wordWrappedLabel);
        protected override IEnumerable<PMR_SearchTreeNode<T>> BuildTree()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { SearchRoot }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset == null) continue;
                var node = PMR_SearchTreeNode<T>.Item(guid, asset.name, asset);
                node.SearchText = path;
                yield return node;
            }
        }
        protected override bool CanCreateItem(PMR_SearchTreeNode<T> node) => !EditorApplication.isPlayingOrWillChangePlaymode;
        protected override void CreateItem(PMR_SearchTreeNode<T> node)
        {
            EnsureFolder(Folder);
            var path = EditorUtility.SaveFilePanelInProject("新建模块数据", typeof(T).Name, "asset", "选择此模块的数据保存位置", Folder);
            if (string.IsNullOrEmpty(path)) return;
            var asset = CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            Undo.RegisterCreatedObjectUndo(asset, "新建模块数据");
            AssetDatabase.SaveAssetIfDirty(asset);
            Selection.activeObject = asset;
        }
        protected override void DrawDetailsToolbar(PMR_SearchTreeNode<T> node)
        {
            var item = node != null ? node.Value : null;
            using (new EditorGUI.DisabledScope(item == null || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("复制配置", EditorStyles.toolbarButton))
                {
                    var copy = Instantiate(item);
                    copy.name = item.name + " Copy";
                    var path = AssetDatabase.GenerateUniqueAssetPath(AssetDatabase.GetAssetPath(item));
                    AssetDatabase.CreateAsset(copy, path);
                    Undo.RegisterCreatedObjectUndo(copy, "复制模块配置");
                    AssetDatabase.SaveAssetIfDirty(copy);
                    ReloadTree();
                    Selection.activeObject = copy;
                }
                if (GUILayout.Button("保存", EditorStyles.toolbarButton))
                {
                    var error = Validate(item);
                    if (error != null) ShowNotification(new GUIContent(error));
                    else AssetDatabase.SaveAssetIfDirty(item);
                }
            }
        }
        protected override void DrawItemEditor(T item)
        {
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode)) base.DrawItemEditor(item);
        }
        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
        }
    }
}
