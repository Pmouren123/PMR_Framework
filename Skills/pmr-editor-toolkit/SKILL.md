---
name: pmr-editor-toolkit
description: Build or refactor PMR Unity inspectors and editor windows with the shared PMR Inspector controls and searchable tree-detail window base. Use for Inspector tabs, hierarchical sections or breadcrumbs, and left-tree/right-editor tools; do not use for runtime UI or PMR panel-registry automation.
---

# PMR Editor Toolkit

Use the reusable APIs under `pmr_-framework/Editor/Toolkit` instead of rebuilding tabs, search fields, split panes, or tree selection in each window.

See [the Editor directory guide](../../Editor/README.md) for source ownership. Shared editor bases and tab interfaces live in `Editor/Toolkit`; module authoring lives in `Editor/Modules`, and debug consumers live in `Editor/Diagnostics`. Preserve existing type identities and script GUIDs when reorganizing files.

## Choose The Surface

- Use `PMR_InspectorGUI` for Inspector tabs, three-level foldout section bars, and hierarchy breadcrumbs.
- Derive from `PMR_SearchTreeEditorWindow<T>` for searchable left navigation with a resizable right editor.
- Use `PMR_SearchTreeNode<T>.Group` and `.Item` to describe the tree. A flat list is a sequence of root item nodes.
- Override `WindowHeaderHeight` and `DrawWindowHeader` for a full-width tab bar or similar header above the split panes.
- For event diagnostics, use `Editor/Diagnostics/PMR_EventRegister.cs` as the reference consumer: group the left tree by EventCenter or declaring script, assign the matching `MonoScript` icon to group nodes, and render the selected concrete event in the right detail pane.
- Runtime event test controls must be selected from the reflected generic argument type. Use typed controls for supported primitives, vectors, colors, and enums; do not accept an arbitrary string and call `Convert.ChangeType` for every event type. Unsupported custom types must remain non-invokable until a type-specific control is added.

Read [references/api.md](references/api.md) for signatures, examples, and extension hooks.
For the batch C# creator's base-class presets and generation rules, see [script creation](references/api.md#batch-c-script-creation).

## Invariants

- Keep these tools in the `PMRFrameworkEditor` assembly and `PMR.Editor` namespace. Never reference `UnityEditor` from runtime PMR code.
- Give every tree node a stable key derived from persistent identity such as an asset GUID or database ID. Display names are not identity.
- Keep `BuildTree` read-only. Perform asset creation, deletion, Undo, and saving only in explicit command hooks. Folder creation belongs in those command hooks, not in `BuildTree`.
- The default detail editor works for `UnityEngine.Object`. Override `DrawItemEditor` for plain C# data.
- Rebuilding tree nodes for the same selected value preserves its cached Inspector and transient operations. Changing or clearing the selected value destroys the old Inspector and triggers its cleanup; do not tie Inspector lifetime to navigation-node object identity.
- If a derived window overrides `OnEnable`, `OnDisable`, or `OnGUI`, it must call the base implementation.
- Use the built-in create/delete extension points; leave them disabled when the window is read-only.
- Consume item ContextClick events before dispatching their menu so Unity's unused-event handler cannot open a background menu over the item menu. Background menus remain opt-in for each consumer.
- Compile `PMRFrameworkEditor` and check the Unity Console after changing toolkit consumers.

Unity 6000.5 deprecates the untyped IMGUI TreeView API. The toolkit owns the required `TreeView<int>` implementation; consumers should not reach into it or recreate it with obsolete types.
