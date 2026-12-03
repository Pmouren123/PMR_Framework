---
name: pmr-unity-mcp
description: Extend or maintain the installed PMR Unity MCP client configuration, tool registry, grouped schemas, dispatch, exposure profiles, and generated project guidance. For PMR framework/module updates themselves, use pmr-package-ai.
---

# PMR Unity MCP

Read the implementation under `Editor/` in this module. [README.md](../../README.md) and [README_CN.md](../../README_CN.md) describe the exported surface. The MCP module is editor-only and references `PMRFrameworkEditor`; package implementation remains framework-owned.

## Tool surface

- Built-in operations are discovered from `[ToolProvider]` classes and public static methods. `ToolRegistry.ToSnakeCase` defines their identities: use `PMRPackage`, not `PMR_Package`, to obtain `pmr_package`.
- `MCPToolGroups` maps built-in categories to `unity_*` entry points. Clients pass the original operation identity as `action`, with the operation's parameters as sibling fields. The group schema lists action-specific required fields in descriptions; the dispatcher validates required and unknown fields for the selected action.
- `execute_code`, `test_connection`, `editor_use`, PMR action tools, manual tools and third-party providers remain standalone. Do not group external providers merely because they reuse a built-in category.
- Exposure settings and enable/disable controls select original operations. Filter before grouping so disallowed actions and their parameters are absent from discovery. Enforce the same allowlist at invocation; a group never grants permission to its other actions. Legacy direct operation calls remain supported under the same exposure policy.
- Resolve a group call back to the original operation before scheduling. `MCPExecutionBridge` must classify and track that operation's read-only status, concurrent query eligibility, cancellation, and reload identity. Do not mark an entire mixed group read-only or retry a write after reload.
- `pmr_package` delegates to the framework package API and retains its `ok/code/message` JSON. `ToolResultFormatter.IsError` recognizes that protocol as well as the standard `success` contract. Use [pmr-package-ai](../../../../Skills/pmr-package-ai/SKILL.md) for package operations and overwrite semantics.
- `pmr_cli` delegates to framework-owned `PMR_CLIBridge`. Its `mapping_get/set/remove` actions edit the same EditorCommand mapping SOs used by the CLI; export `mapping_alias`, `mapping_path` and `expected_revision` unchanged. Use [pmr-cli-ai](../../../../Skills/pmr-cli-ai/SKILL.md) for revision-conflict merging and the separation between Unity config Undo and CLI command Undo.

## Verification and guidance

- Client configuration belongs to `PMRUnityMCPClientConfigPanel` and the Unity-independent `MCPClientConfiguration`. Resolve paths from the current user/environment; path overrides stay in local EditorPrefs per project/client. Export the current server port, never a developer's executable or project path. Generated project instructions must locate their root on the current machine.
- DeepSeek Harness uses native Cordis `cordis.patch.yml`, **not** `mcpServers` JSON or Codex TOML. Discover `DSH_HOME` (expand current-user `~`) then `~/.dsh`; custom/profile files can be selected in the panel. Insert a separate `@deepseek-ai/dsh-mcp-client` row with `serverName: pmr`, `transport: streamable-http` and the URL, leaving the manager's other servers intact. Preserve unrelated YAML verbatim and update only PMR's marker block; back up changed existing files. Refuse unsupported layouts instead of guessing; a copied standalone patch can be loaded with `dsh web --patch <file>`. Verify against the linked upstream format references in the READMEs when changing this integration.
- Harness project workflow skills use `.dsh/skills`, platform id `deepseek`. Its default filesystem provider resolves the nearest `.git` ancestor (otherwise cwd); when this differs from the Unity root, configure `customSkillDirs`. Tool names are `mcp__pmr__<exported_tool>`; grouped actions remain normal arguments.

Run `dotnet run --project Tests~/ClientConfiguration/ClientConfigurationChecks.csproj` from the module root for portable paths, native Harness config, merge/idempotence, backup and refusal checks. These use temporary files, never real user client configuration. Inspect a real Unity panel and generated skills to verify UI/Editor integration; do not claim end-to-end Harness model invocation from host tests alone.

Project guidance must connect PMR tasks, including business code outside the framework folder, to the framework's `AGENTS.md` and `Skills/skill-bus/SKILL.md`. Keep this routing and tool-selection policy shared across generated Codex/Claude instructions, workflow Skills and Cursor rules; do not duplicate the domain catalog into client folders. Put generated Skill platform information under frontmatter `metadata.platform`. Prefer exposed PMR domain tools, then dedicated Unity operations; `execute_code` is for uncovered operations or complex orchestration. Sort the final exported surface after grouping so Unity groups also precede code fallback. A missing/disabled tool is not permission to bypass its domain validation through snippets.

Keep module routing metadata in the bus catalog. Validate installed entry paths, names and example routes with `python Skills/skill-bus/scripts/validate_catalog.py` from the framework root.

Run `dotnet run --project Tests~/ToolSurface/ToolSurfaceChecks.csproj` from the module root for registry/export/dispatch integration checks. Host stubs do not prove Unity API compatibility or real package replacement; also compile against the project's Unity assemblies and inspect Editor compilation when available.

When changing the tool contract, update both READMEs and `Editor/MCP/Server/ProjectSkillsManager.cs`, which generates client guidance. New built-in categories need a deliberate grouping decision in `MCPToolGroups`; new operations in existing categories join their groups automatically.
