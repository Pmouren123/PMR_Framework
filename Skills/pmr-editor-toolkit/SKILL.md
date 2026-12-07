---
name: pmr-editor-toolkit
description: Build or refactor PMR inspectors, data windows and GraphView editor bases, including node/port contracts, optional custom blackboards and editor host APIs. Use for Inspector tabs, tree-detail tools and BaseGraph authoring; not runtime UI or PMR panel-registry automation.
---

# PMR Editor Toolkit

Use the reusable APIs under `pmr_-framework/Editor/Toolkit` instead of rebuilding tabs, search fields, split panes, or tree selection in each window.

For game data authoring, build separate functional editors owned by the game's system modules (levels, combat, inventory, etc.), not by installable PMR packages. Follow [data authoring delivery](../pmr-framework/references/game-development-workflow.md#4-按游戏系统模块交付数据与编辑器). A shared base or launcher is appropriate; a single all-game config form is not. Provide domain operations and validation beyond a raw default Inspector. Put game consumers in their own module's Editor directory/assembly; keep the shared toolkit itself in PMRFrameworkEditor. Persist edits with SerializedObject or Undo, save only affected assets, and state when runtime reads them.

See [the Editor directory guide](../../Editor/README.md) for source ownership. Inspector controls, search-tree infrastructure and tab interfaces live in `Editor/Toolkit`; `BaseDataWindow`, `BaseGraphWindow`, GraphView and editor host contracts live in `Base/Editor`, sharing `PMRFrameworkEditor` via `.asmref`. Runtime graph bases live in `Base/Graphs` and `PMRFramework`. Module authoring lives in `Editor/Modules`, and debug consumers live in `Editor/Diagnostics`. Preserve existing type identities and script GUIDs when reorganizing files.

## Choose The Surface

- Use `PMR_InspectorGUI` for Inspector tabs, three-level foldout section bars, and hierarchy breadcrumbs.
- Derive from `PMR_SearchTreeEditorWindow<T>` for searchable left navigation with a resizable right editor.
- Use `BaseDataWindow<T>` for reusable data authoring. Framework compatibility adapters `ModuleWindow<T> : BaseDataWindow<T>` and `ModuleDataWindow<T> : ModuleWindow<T>` also live in `Base/Editor` under `PMR.Editor`, so existing consumers keep their class names. Put game folder conventions in concrete business windows by overriding `SearchRoot`; do not move reusable adapters into game code.
- To embed a graph in a data window's right pane, override `CreateItemEditorElement(item)` and return a module-specific `BaseGraphEditor<TGraph>` after `OpenGraph`; return null for the existing Inspector. This reusable VisualElement is also used by `BaseGraphWindow`. Do not embed or instantiate an EditorWindow. Same-object navigation reload preserves the component; target changes and window disposal release IDisposable views. Embedded graph pickers are hidden by default so the selected data remains authoritative.
- Use abstract `BaseGraphWindow<TGraph>` and `BaseGraphAsset` for visual flow authoring; read [the BaseGraph contract](../../Base/Editor/BaseGraph.md). The base supplies no standalone menu, window instance or SO creation. Nodes and blackboards are extension bases; create only concrete business nodes. Port connectability/limits are code APIs, and only port names appear in their Inspector section. Blackboard is disabled by default; enabling it requires module-supplied property types, runtime blackboard and editor view. Upper layers supply APIs through `IBaseGraphEditorHost` and the runtime host type, rather than views/drivers locating concrete windows, Systems or Models.
- Use `PMR_SearchTreeNode<T>.Group` and `.Item` to describe the tree. A flat list is a sequence of root item nodes.
- Override `WindowHeaderHeight` and `DrawWindowHeader` for a full-width tab bar or similar header above the split panes.
- For event diagnostics, use `Editor/Diagnostics/PMR_EventRegister.cs`: group only registered EventCenters by owner, center and event. Edit Mode reads CreateEvent/OwnEvent named definitions and shows center-API or instance Invoke callers and Register callbacks without constructing centers or executing getters. Public event fields are not required; do not list unowned fields as managed definitions. Build the bounded code index on a worker; poll completion from Editor update, never block GUI drawing. Keep code relationships separate from actual instance subscriptions.
- Keep this window observational; do not inject parameters, invoke events or clear subscriptions. Recording defaults off and starts only with the Record button. Only owned events of currently registered centers record; Stop/close stops counting, Release clears history and disables eligibility. Diagnostics and their fields/interfaces use UNITY_EDITOR guards; the PMR_EVENT_DIAGNOSTICS alternative is for test harnesses only. Code location selects/pings the script in Project and displays its path/method location, without opening an IDE.

Read [references/api.md](references/api.md) for signatures, examples, and extension hooks.
For the batch C# creator's base-class presets and generation rules, see [script creation](references/api.md#batch-c-script-creation).

## Invariants

- Keep these tools in the `PMRFrameworkEditor` assembly and `PMR.Editor` namespace. Never reference `UnityEditor` from runtime PMR code.
- Give every tree node a stable key derived from persistent identity such as an asset GUID or database ID. Display names are not identity.
- Keep `BuildTree` read-only. Perform asset creation, deletion, Undo, and saving only in explicit command hooks. Folder creation belongs in those command hooks, not in `BuildTree`.
- Model diagnostics list actual Slot Positions without reading Model fields. Read only the selected Slot's `ReadData()` output for live details; keep it read-only and route fill through the owning Model's `FillSlot`, deferred outside GUI drawing. Use Position identity, not Slot type/display name, and revalidate before actions. See [Slot contracts](../../Base/Models/Slots.md).
- The default detail editor works for `UnityEngine.Object`. Override `DrawItemEditor` for plain C# data.
- Rebuilding tree nodes for the same selected value preserves its cached Inspector and transient operations. Changing or clearing the selected value destroys the old Inspector and triggers its cleanup; do not tie Inspector lifetime to navigation-node object identity.
- If a derived window overrides `OnEnable`, `OnDisable`, or `OnGUI`, it must call the base implementation.
- Use the built-in create/delete extension points; leave them disabled when the window is read-only.
- Consume item ContextClick events before dispatching their menu so Unity's unused-event handler cannot open a background menu over the item menu. Background menus remain opt-in for each consumer.
- Compile `PMRFrameworkEditor` and check the Unity Console after changing toolkit consumers.

Unity 6000.5 deprecates the untyped IMGUI TreeView API. The toolkit owns the required `TreeView<int>` implementation; consumers should not reach into it or recreate it with obsolete types.
