---
name: pmr-ui
description: Implement, configure, debug, or review the installed PMR UI runtime and editor module, including BasePanel lifecycle, panel databases, fades, and editor-only UIKit tools.
---

# PMR UI

Treat the code in this module's `Runtime` and `Editor` directories as authoritative. Load the adjacent `pmr-ui-ai` Skill when the task uses the structured panel-database API.

## Runtime Owner

- `PMR_UISystem` is the single runtime Global System. It owns registry lookup, Show/Hide, scene lookup, overlay canvases, and `PMR_BasePanel` lifecycle.
- Application code should use the short `PMR_UI.Open`, `PMR_UI.Close`, `PMR_UI.Get`, and `PMR_UI.IsOpen` facade. `PMR_UISystem` is the configurable system component; do not expose or call `ShowPanel` / `ClosePanel` / `HidePanel` from game code.
- `PMR_UIFader` is a general-purpose CanvasGroup fader. Add it in the editor, then retrieve it with `GetComponent` only — never auto-add at runtime. Any UI object can use `Show` / `Hide` / `FadeIn` / `FadeOut` / `FadeTo`. `PMR_BasePanel` exposes an optional Fader slot; an empty slot is instant open/close. Do not `RequireComponent` the fader onto the panel.
- `Open(name, duration[, curve])` and `Close(name, duration[, curve])` override one transition without changing the fader's serialized settings.
- Every runtime panel prefab registered in `PMR_Panel` must contain a `PMR_BasePanel` component.
- Registering a panel opens the group picker with UIKit below it. UIKit writes a `PMR_BasePanel` subclass that only declares UI fields; do not stub parent lifecycle methods. If a panel script already exists, generation can be skipped. There is no second UIKit runtime manager.
- The panel viewer can create named editor groups to organize the database. Groups are editor-only; runtime lookup still uses `PanelName` only.

## Configuration

- `PMR_UISystem` reads `PMR_Panel`. An auto-created manager has no database, so pre-place the manager and assign the asset before framework initialization.
- Panels are identified only by `PanelName`. Keep names unique and stable; `PMR_UI.Open("LoginPanel")` looks up that name, not a separate ID.
- Panel `category` is `PMR_PanelCategory.Fullscreen` (全屏UI), `Popup` (弹窗UI), or `Floating` (悬浮窗). Each category has its own open stack.
- `PMR_UISystem` calls `Refresh(userData)` on open and then pushes the panel. Close pops it. Open and Close only affect the named panel; they never hide or restore another panel. Sibling order under the same parent follows the stacks: fullscreens, then popups, then floating panels, later entries drawn above earlier ones.
- Open and close panels through `PMR_UI` so lifecycle callbacks, fade state, stack order, and instance ownership remain synchronized.
- `PMR_Sorting` applies Canvas/Sprite sorting directly and keeps configured UGUI siblings in stable ascending order; equal orders retain their previous sibling order.

## Verification

Check registration and duplicate names, missing Prefabs or `PMR_BasePanel`, Show/Hide or Open/Close, `PMR_UIFader` on panels and non-panel UI, disabled/unchecked fader instant open-close, fade interruption, overlay behavior, stable sorting order, scene changes, manager disposal, and missing-database startup.
