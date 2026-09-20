---
name: pmr-debug-ai
description: Inspect live or declared PMR Systems, events, and Models through the structured Unity Editor debug AI API. Use when AI needs machine-readable runtime diagnostics rather than Debug window scraping.
---

# PMR Debug AI

Use `PMR_DebugAI.Execute(string requestJson)` as the structured entry point. It always returns JSON; do not scrape the System, Event, or Model debug windows.

## Workflow

1. Confirm Unity is ready and scripts are compiled, then call `status`.
2. If Play Mode is required for live instances, enter Play Mode and wait until `frameworkInitialized` is true.
3. Use `snapshot` or `list_systems` / `list_events` / `list_models` with `query` and `scope` to locate records.
4. Call `get_system`, `get_event`, or `get_model` with the exact `id` (or unambiguous type/field name) to read fields, subscribers, or Model data.
5. Treat `present:false` as a declared type with no live instance. Live System/Model state exists only in Play Mode after the owner creates it.

Read [references/api.md](references/api.md) for fields, response codes, and examples. The request JSON Schema is [../../Schemas/pmr-debug-ai.schema.json](../../Schemas/pmr-debug-ai.schema.json).

## Safety

- The bridge is read-only. It does not register, create, destroy, or invoke Systems, events, or Models.
- `get_*` includes state automatically. `list_*` and `snapshot` omit fields and subscribers unless `includeState` is true.
- Prefer `query` plus `limit` before dumping a full snapshot. Large event scans walk loaded assemblies.
- Do not use this Skill to change lifecycle or registration behavior; load `pmr-framework` for those edits.
