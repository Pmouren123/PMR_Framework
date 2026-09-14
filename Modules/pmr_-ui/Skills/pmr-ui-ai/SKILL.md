---
name: pmr-ui-ai
description: Inspect, validate, register, update, or unregister PMR UI panels through the structured Unity Editor AI API. Use when AI needs fast machine-readable PMR panel information or safe panel database mutations.
---

# PMR UI AI

Use `PMR_UIAI.Execute(string requestJson)` as the structured entry point. It returns JSON for every success and failure; do not scrape the PMR UI windows or edit the panel asset YAML directly.

## Workflow

1. Confirm Unity is ready and scripts are compiled.
2. Call `status`, then `list` or `get` before a mutation.
3. Use `upsert` for registration and field changes. Only fields explicitly supplied are changed.
4. Use `validate` after mutations and inspect `ok`, `message`, and `issues`.
5. Check the Unity Console for compilation or serialization errors.

Read [references/api.md](references/api.md) for request fields, operations, and examples.

## Safety

- The API changes only the external `PMR_Panel` database selected by `PMR_UIEditorPaths`.
- `unregister` removes only the registry entry. It never deletes a Prefab or scene object.
- Mutations use Unity Undo and save the database asset.
- A new panel requires an existing `prefabPath`; resolve the exact asset path before calling `upsert`.
- Preserve panel names unless the user explicitly requests identity changes. Renaming a panel is an unregister plus upsert and can break callers.
- Do not mutate while Unity is compiling, entering Play Mode, or reloading assemblies.
