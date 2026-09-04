---
name: pmr-package-ai
description: Inspect, install, import, synchronize, or safely uninstall PMR module packages through the structured Unity Editor AI API. Use when AI needs machine-readable package inventory or confirmed package-manager mutations.
---

# PMR Package AI

Use `PMR_ModulePackageAI.Execute(string requestJson)` as the structured entry point. It always returns JSON; do not scrape the package manager window, edit the derived module catalog, or delete module directories directly.

## Workflow

1. Confirm Unity is ready and scripts are compiled, then call `status`.
2. Use `list` or `get` to resolve exact package IDs and installation state.
3. Use `check_updates` to fetch Git-backed packages and compare local and remote versions. This does not replace local workspaces.
4. Send a mutation without `confirm` to obtain its preflight response.
5. After checking the returned target and paths, repeat the request with `confirm:true`.
6. Treat `overwrite_required` as a separate decision. Set `overwrite:true` only when replacing the listed conflicts is intended. `update` additionally requires this explicit overwrite acknowledgement.
7. When `refreshQueued` is true, wait for Unity asset refresh and compilation before the next package-dependent action.

Read [references/api.md](references/api.md) for fields, response codes, and examples. The request JSON Schema is [../../Schemas/pmr-package-ai.schema.json](../../Schemas/pmr-package-ai.schema.json).

## Safety

- `install`, `import`, `update`, `uninstall`, and `sync` require explicit confirmation.
- `uninstall` accepts only workspaces recorded as external package imports and located directly below the PMR `Modules` root.
- A confirmed uninstall must include the exact `workspacePath` returned by preflight.
- Never convert an unrelated local or creator workspace into an external import merely to make it removable.
- Do not mutate while Unity is compiling, entering Play Mode, or reloading assemblies.
