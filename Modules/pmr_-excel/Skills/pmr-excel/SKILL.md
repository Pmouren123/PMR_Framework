---
name: pmr-excel
description: Implement, debug, or use the installed PMR Excel editor module for ScriptableObject workbook export, preview, and safe write-back to existing assets.
---

# PMR Excel

This is an Editor-only module compiled by `PMRExcelEditor`. Treat `Editor/PMR_SOExcelReflection.cs`, `Editor/PMR_ExcelFile.cs`, and the two conversion panels as authoritative.

## Workbook Contract

- One Sheet represents one ScriptableObject. `$PMR`, `$SO`, `$CLASS`, `$LIST`, `$ITEM`, and `$TEMPLATE` rows define structure; two leading spaces equal one nesting level.
- `$SO` stores the existing asset path. Object references use `Assets/...` paths.
- `$TEMPLATE` describes an empty list element and is not imported. Actual list elements use `$ITEM` and are rebuilt in encounter order.
- Exported display names are for reading. Preserve default serialized property names when the workbook must round-trip.

## Mutation Rules

- Import writes only to an explicitly selected, existing ScriptableObject through `SerializedObject`, with Undo support.
- Do not generate C# types or create a new ScriptableObject as an implicit import side effect.
- Keep the workbook field paths aligned with the target's current serialized shape; report unresolved paths and unsupported values instead of silently inventing conversions.

## Verification

Round-trip scalar fields, nested classes, arrays/lists, empty-list templates, object references, and multiple Sheets. Confirm Undo restores the target and inspect warnings for every skipped field.
