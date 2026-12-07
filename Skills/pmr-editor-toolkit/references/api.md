# PMR Editor Toolkit API

## Batch C# Script Creation

`Assets/Create/创建多个C#脚本` opens the existing batch creator in `Tools.Editor`. Its default Class base and individual Class rows offer Unity and core PMR presets while retaining manual type entry. The Command preset is consistently named `PMR_BaseCommand`; do not offer the equivalent `BaseCommand` as a separate choice. A blank row base uses the default; `none` or `-` explicitly removes inheritance. Interface, Enum and Struct rows ignore the Class default and do not offer Class presets.

Verify generation against [the planner](../../../Editor/CreateMultipleMonoScripts/MonoScriptCreator.cs), [the template](../../../Editor/CreateMultipleMonoScripts/MonoScriptTemplate.cs), and runtime bases before extending presets. `PMR_BaseSystem` is in the global namespace, Models and `BaseSlot` use `PMR_Model`, Commands use `PMR_Command`, and singletons use `PMR_Base`. The `BaseSlot` preset implements required `DataType`, `ReadData`, `ModifyData` and `OnFill` members with `NotImplementedException`; consumers supply their data contract and cleanup. Singleton presets use `{ClassName}`, expanded separately for each script in both planning and template generation. Non-generic `BaseCommand` and `PMR_BaseCommand` templates implement the required `Execute` override with `NotImplementedException`; consumers supply business behavior, `RegisterUndo` callbacks and registration ownership. Do not add module-specific presets as unconditional core dependencies.

For AI creation, use [CreateMultipleMonoScriptsAI](../../../Editor/CreateMultipleMonoScripts/CreateMultipleMonoScriptsAI.cs) directly rather than driving the window. `PreviewWithBase` and `CreateWithBase` share the planner/template behavior, including singleton placeholders.

Source is authoritative:

- [`PMR_InspectorGUI.cs`](../../../Editor/Toolkit/PMR_InspectorGUI.cs)
- [`PMR_SearchTreeNode.cs`](../../../Editor/Toolkit/PMR_SearchTreeNode.cs)
- [`PMR_SearchTreeEditorWindow.cs`](../../../Editor/Toolkit/PMR_SearchTreeEditorWindow.cs)

## Inspector Controls

Import `PMR.Editor` from an editor assembly.

```csharp
private int selectedTab;
private int breadcrumbLevel;
private bool primaryExpanded = true;

public override void OnInspectorGUI()
{
    selectedTab = PMR_InspectorGUI.TabBar(selectedTab, "General", "Advanced");
    breadcrumbLevel = PMR_InspectorGUI.BreadcrumbBar(
        breadcrumbLevel, "Database", "Category", "Item");

    primaryExpanded = PMR_InspectorGUI.SectionBar(
        primaryExpanded,
        "Settings",
        PMR_InspectorSectionLevel.Primary,
        "Ready");

    if (primaryExpanded)
        DrawDefaultInspector();
}
```

Use `PMR_InspectorTab` when a tab needs an icon, tooltip, or disabled state. `TabBar` also accepts an integer or enum `SerializedProperty`, and has a Rect overload for `PropertyDrawer.OnGUI`.

Section levels are `Primary`, `Secondary`, and `Tertiary`. They add indentation and distinct accent colors; callers own the content and expanded-state field.

## Search Tree Window

Drag and drop is opt-in: override `CanStartItemDrag(nodes)`, `StartItemDrag(nodes)` and `HandleItemDrop(target, performDrop)`. The shared tree forwards drag initiation and drops onto nodes; it rejects between-row/background drops. The consumer owns payloads, hover validation and mutation. Defer rebuilding the tree until after the drop event finishes. Default consumers remain unable to drag/drop.

The common case is a ScriptableObject asset browser. Asset GUIDs make stable node keys.

```csharp
using System.Collections.Generic;
using PMR.Editor;
using UnityEditor;

public sealed class WeaponDataWindow : PMR_SearchTreeEditorWindow<WeaponData>
{
    [MenuItem("PMR_Framework/Data/Weapons")]
    private static void Open() => GetWindow<WeaponDataWindow>("Weapons");

    protected override IEnumerable<PMR_SearchTreeNode<WeaponData>> BuildTree()
    {
        var root = PMR_SearchTreeNode<WeaponData>.Group("weapons", "Weapons");

        foreach (string guid in AssetDatabase.FindAssets("t:WeaponData"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            WeaponData asset = AssetDatabase.LoadAssetAtPath<WeaponData>(path);
            if (asset == null) continue;

            var node = PMR_SearchTreeNode<WeaponData>.Item(guid, asset.name, asset);
            node.SearchText = path;
            root.Add(node);
        }

        yield return root;
    }
}
```

The base window provides:

- toolbar search over display name, search text, and stable key;
- typed tree selection with expansion state;
- draggable left/right splitter;
- automatic normal Inspector rendering for `UnityEngine.Object` values;
- refresh, locate, double-click, context-menu, create, and delete hooks;
- project-change and Undo reload handling.

Override `WindowHeaderHeight` and `DrawWindowHeader(Rect)` to draw a full-width header above the split panes, such as `PMR_InspectorGUI.TabBar`. Keep the header height in pixels; `0` disables it.

## Extension Hooks

Override only the behavior the window owns:

- `DrawItemEditor(T item)` for non-Unity data or a specialized detail form.
- `DrawDetails(Rect)` to replace the full right content rectangle. `BaseDataWindow<T>.CreateItemEditorElement(item)` hosts UI Toolkit detail components without the IMGUI scroll wrapper; return a `BaseGraphEditor<TGraph>` for embedded graph editing. The data-window base caches by selected object and disposes views on target change/close.
- `DrawGroupEditor(node)` for group summaries.
- `DrawDetailsToolbar(node)` for right-toolbar actions.
- `OnNodeSelected(node)` and `OnItemDoubleClicked(item)` for navigation behavior.
- `CanCreateItem` plus `CreateItem` for creation.
- `CanDeleteItem`, `ConfirmDeleteItem`, and `DeleteItem` for deletion.
- `BuildItemContextMenu` for domain-specific commands.

For a context-only workflow, override `ShowCreateButton` and `ShowDeleteButton` to hide toolbar actions, and `ShowDefaultContextItems` to replace the standard Locate/Create/Delete entries. Keep the create/delete hooks for domain validation and execution. Set `EnableBackgroundContextMenu` to opt in to background clicks; `BuildItemContextMenu` then receives `null` for a right-click on the tree background, which must be handled explicitly (for example, use the module's root directory). Background menus are disabled by default so existing consumers can continue to assume a non-null node.

Creation and deletion hooks do not mutate anything by default. A derived asset window should use Unity Undo where supported, resolve exact asset paths, save through `AssetDatabase`, then rely on the base class reload.

## CLI Command Browser Consumer

[`PMR_CliCommandWindow.cs`](../../../Editor/CLIEditorCore/PMR_CliCommandWindow.cs) opts into background context menus and hides default asset actions. Its custom folders contain command shortcuts, persisted by project in local EditorPrefs; deleting a folder preserves source registrations and favorite entries. Keep folder edits outside `BuildTree`. The header and context menus open folder creation or `CliCommandCreateWindow`, which previews editable CLICommand/EditorCommand TextAsset templates and validates script destinations/dependencies before import. A folder-created command retains a pending type shortcut across the resulting domain reload.

## Package Manager Consumer

In [`PMR_ModulePackageManagerWindow.cs`](../../../Editor/PMR_PackageManager/PMR_ModulePackageManagerWindow.cs), the header Update action collects selected modules or the descendants of selected groups, confirms loss of local edits, then queues fresh-clone overwrite imports. It does not update the framework itself; that remains a separate maintenance action. The package AI `sync` action and internal `SyncCatalog` still rebuild the derived catalog, not remote code.

Integration-pack import entries belong to one `GenericMenu` submenu; defer the chosen import or file picker with `EditorApplication.delayCall` rather than opening another context menu from a menu callback. Bundle modules are queued in their declared dependency order and the asset refresh is deferred until the queue finishes.

The Explorer action resolves an existing installed workspace directory, including the local counterpart of an official registry row; it must not reveal the registry JSON as though it were a downloaded module.

## Lifecycle

`OnEnable`, `OnDisable`, and `OnGUI` are virtual Unity messages. When overriding one, call its base method so tree subscriptions, cached editors, project-change reloads, and drawing remain active.

Keep `BuildTree` deterministic and free of mutations. The base class hashes each full node-key path to an integer ID, so stable keys preserve selection even when labels or sort order change.
