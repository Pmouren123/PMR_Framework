---
name: pmr-package-ai
description: Discover and download official PMR packages, install, import, update, synchronize, or safely uninstall PMR module packages and update the framework through MCP or the structured Unity Editor AI API.
---

# PMR Package AI

When Unity MCP is installed, prefer the `pmr_package` tool (default `core` and `full` profiles). It delegates to the framework-owned `PMR_ModulePackageAI.Execute(string requestJson)` API. Both return package-ai JSON with `ok`/`code`/`message`, not the usual MCP `success`/`data` envelope. Do not scrape the package manager window, edit the derived module catalog, or delete module directories directly.

Use read-only discovery during new-game or substantial-feature planning even when the user has not named a package. Check both local installation state and relevant official packages before recommending a replacement implementation. Missing local module files mean "not installed", not "not offered". Present the applicable official module and any concrete reason for a fallback as part of the project/module choice in [game development workflow](../pmr-framework/references/game-development-workflow.md); this does not authorize an unrequested installation or overwrite.

## Workflow

1. Confirm Unity is ready and scripts are compiled, then call `status`.
2. Use `list` or `get` to resolve exact package IDs and installation state. Records do not expose dependencies; inspect the returned `configPath` JSON or the package window dependency plan. For official packages, use `list(scope="official", query="...")`, then `download(id="<returned id>")` to preview. `download` downloads and installs from the registered Git URL into `Modules`; `install` is a compatible alias. No caller-supplied URL is needed. It does not automatically install dependencies; use the package window dependency plan or install dependencies explicitly.
3. Use `check_updates` to fetch Git-backed packages and compare local and remote versions. This does not replace local workspaces.
4. Send a mutation without `confirm` to obtain its preflight response.
5. After checking the returned target and paths, repeat the request with `confirm:true`.
6. Treat `overwrite_required` as a separate decision. Set `overwrite:true` only when replacing the listed conflicts is intended. Both `update` and `update_framework` require this explicit overwrite acknowledgement. Framework updates preserve `Modules`.
7. When `refreshQueued` is true, wait for Unity asset refresh and compilation before the next package-dependent action.

Read [references/api.md](references/api.md) for fields, response codes, and examples. The request JSON Schema is [../../Schemas/pmr-package-ai.schema.json](../../Schemas/pmr-package-ai.schema.json).

## Safety

- `download`, `install`, `import`, `update`, `update_framework`, `uninstall`, and `sync` require explicit confirmation.
- `uninstall` accepts only workspaces recorded as external package imports and located directly below the PMR `Modules` root.
- A confirmed uninstall must include the exact `workspacePath` returned by preflight.
- Never convert an unrelated local or creator workspace into an external import merely to make it removable.
- Do not mutate while Unity is compiling, entering Play Mode, or reloading assemblies.
