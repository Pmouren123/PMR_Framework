---
name: pmr-framework
description: Read, extend, debug, or review the PMR Unity framework and game code built on it. Use for PMR Model/System/Event, UI, audio, storage, networking, framework configuration, lifecycle, and editor tooling work.
---

# PMR Framework

Work from the implementation in `pmr_-framework/`; treat `README.md` as orientation, not as the final authority. Some documentation names and examples lag behind the runtime code.

## Start Here

1. Locate the Unity project root, then identify the framework root by finding `pmr_-framework/PMRFramework.asmdef`. All paths in this skill are relative to the Unity `Assets` directory.
2. Read [references/architecture.md](references/architecture.md) before changing core lifecycle, registration, or configuration behavior.
3. Read [references/workflows.md](references/workflows.md) when adding or modifying a Model, System, event center, panel, persistence flow, or assembly definition.
4. Read only the relevant section of [references/modules.md](references/modules.md) for optional modules such as UI, audio, storage, network, LocalNet, Excel, or CLI.
5. Inspect the named source files before editing. Search consumers outside the framework with `rg` because project code under `Scripts/` is part of the effective contract.

## Framework Boundaries

- Runtime framework code belongs in `pmr_-framework/Base`, `Core`, `Interfaces`, `Modules/*/Runtime`, or `Utilities`. Unity editor-only code belongs below an `Editor` directory and must not leak into `PMRFramework.asmdef`.
- Game-specific data and behavior belong in the consuming project, not in `pmr_-framework`, unless the request explicitly changes the reusable framework.
- Prefer the public facade `PMR_Framework.GetSystem<T>()`, `TryGetSystem`, `GetModel`, `TryGetModel`, and `GetOrCreateModel` in consumers. Use manager singletons directly only for registration, diagnostics, or framework internals.
- Keep Model as state and persistence, System as behavior and Unity lifecycle, and static event-center classes as cross-module notifications. Do not put scene references into pure Models.
- Runtime modules are selected by loaded assemblies and concrete `PMR_BaseSystem` types, not by module JSON. `PMR_Framework.Initialize` creates every missing non-Scene System; pre-place a component before framework initialization when it needs serialized project configuration.
- Preserve Unity serialization compatibility when renaming serialized fields or types. Use `FormerlySerializedAs` or a migration where required.
- Check `.asmdef` references whenever code crosses assembly boundaries. The game runtime assembly currently references `PMRFramework`; editor assemblies must reference both their game/editor dependencies explicitly.

## Verification

- Re-read changed lifecycle paths and all call sites found by `rg`.
- Check Unity console compilation after C# or `.asmdef` changes. If Unity MCP is available, refresh assets, inspect console errors, and run the relevant EditMode/PlayMode tests.
- For persistence changes, round-trip representative data through every affected backend.
- For UI changes, verify panel registration, open/close, pooling, modal behavior, and scene transitions.
- For networking changes, verify host and client paths separately; do not infer symmetry from one side.
- Update this skill when a framework change invalidates its lifecycle rules, source map, or recommended workflow.

