---
name: pmr-ui
description: Implement, configure, debug, or review the installed PMR UI runtime and editor module, including panel databases, lightweight UI, UIKit lifecycle, layers, modal behavior, pooling, sorting, and scene transitions.
---

# PMR UI

Treat the code in this module's `Runtime` and `Editor` directories as authoritative. Load the adjacent `pmr-ui-ai` Skill when the task uses the structured panel-database API.

## Choose One Owner

- `PMR_UIMgr` provides registry lookup, Show/Hide, fades, scene lookup, and an overlay Canvas. Panels do not need to inherit `PMR_BasePanel`.
- `PMR_UIKitMgr` provides Normal/Popup/TopMost canvases, stacks, modal masks, transitions, `PMR_BasePanel` lifecycle, and per-panel LRU pools.
- Both are concrete Global Systems when their types are loaded. Do not let both managers own the same runtime panel instance.

## Configuration

- Both managers read `PMR_Panel`. An auto-created manager has no database, so pre-place the chosen manager and assign the asset before framework initialization.
- Keep Panel ID stable. `PanelName` and Prefab name are lookup aliases, not safe replacements for the ID contract.
- UIKit layer/modal settings exist in the database entry and panel component behavior; keep them coherent.
- Open and close UIKit panels through the manager so stacks, masks, pooling, and lifecycle callbacks remain synchronized.

## Verification

Check registration and duplicate IDs, missing Prefabs, Show/Hide or Open/Close, fade interruption, modal masks, layer order, pool reuse/eviction, overlay behavior, scene changes, manager disposal, and missing-database startup.
