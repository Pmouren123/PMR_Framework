---
name: pmr-framework
description: Read, extend, debug, or review core PMR Unity lifecycle, Model/System/Event, scenes, registration, configuration, and cross-module integration. Load an installed module's own Skill for module-specific behavior.
---

# PMR Framework

Work from the implementation in `pmr_-framework/`; treat `README.md` as orientation, not as the final authority. Some documentation names and examples lag behind the runtime code.

## Start Here

1. Locate the Unity project root, then identify the framework root by finding `pmr_-framework/PMRFramework.asmdef`. All paths in this skill are relative to the Unity `Assets` directory.
2. Read [references/architecture.md](references/architecture.md) before changing core lifecycle, registration, or configuration behavior.
3. Read [references/workflows.md](references/workflows.md) when adding or modifying a Model, System, Command, event center, cross-module flow, or assembly definition.
4. For an installed optional module, load the module-owned Skill selected by the Skill Bus. Read [references/modules.md](references/modules.md) only for core/module integration boundaries.
5. Inspect the named source files before editing. Search consumers outside the framework with `rg` because project code under `Scripts/` is part of the effective contract.

## Framework Boundaries

- System, Command and Model panel metadata uses separate `[SystemAlias]` / `[SystemTag]`, `[CommandAlias]` / `[CommandTag]`, and `[ModelAlias]` / `[ModelTag]` attributes. Alias names the item; Tag defines an ordered folder path (`[CommandTag("GM", "Resources")]`). Registration controls ownership only. CLI `Aliases` remains invocation names and `RegisterCLICommand.Tag` remains its independent help category. Editor consumers share `PMR_RegistrationMetadata`; see [registration metadata](references/workflows.md#registration-display-metadata).

- Keep the framework's Chinese and English README files focused on core runtime and core editor capabilities, with matching navigation and Command/CLI guidance. Module installation, integration, and APIs belong in each module's own README. Built-in CLI runtime and its core editor windows remain framework documentation.

- For reusable console commands and editor CLI work, read [PMR CLI](references/cli.md). Use `[RegisterCLICommand(typeof(HostSystem), "name", "hint")]` to combine hosting and CLI exposure. Obtain `CLIRunTimeCore` from the initialized framework; it owns creation and disposal. Keep registry resolution, invocation, session state and editor presentation separate.

- CLI registration accepts an optional fourth `tag` argument or named `Tag` for menu folders. `/help [page]` and `/Tag Help [page]` paginate at 10 entries. Help, completion, editor folders and MCP lists show only ready hosts and omit empty categories; command execution names stay unchanged. See [PMR CLI](references/cli.md).

- Prefer `CliCommand<TSystem, TParameter>` / `AsyncCliCommand<TSystem, TParameter>` for parameterized CLI business Commands: implement typed bool-returning execute hooks and register per-execution reversal with `RegisterUndo(host => ...)` and let the base track results, host validity and async completion. Business code retains authority checks, validation and Undo receipts. Existing Command interfaces remain supported; see [PMR CLI](references/cli.md).
- Ordinary `BaseCommand` / `PMR_BaseCommand` classes may add `[RegisterCommandUndo]` and implement `Undo()` to enter CLI/editor history without calling `RegisterUndo`. Successful execution captures a shallow Command snapshot; mutable referenced state requires explicit business copies. Existing `ICliUndoSource` providers take precedence, even when they return no receipt. See [automatic Undo](references/cli.md#automatic-undo-for-ordinary-commands).

- For UI input glue, attach `CLIRuntimeHelper` (PMR.UI.CLI) and assign its UI references. It owns submission, completion/history and direct core calls; presentation code never configures CLI sessions or network context. Ordinary text/output have separate optional UnityEvents. All slash input is consumed locally even on failure. See [runtime UI integration](references/cli.md#connect-a-runtime-ui).

- Prefer one Command class per same-named `.cs` file in the owning feature's `Commands/` directory. Avoid declaring Commands beside or inside a System or collecting concrete Commands in one file. Preserve namespaces, hosting, metadata, editor-only guards, and execution behavior when splitting; see [the Command workflow](references/workflows.md#add-a-command).
- Design and preferably implement `Undo` alongside each new or changed `Execute`. Reversible operations should include working Undo in the same delivery, with successful-execution receipts and explicit history semantics. For genuinely irreversible operations, document the reason and recovery path rather than leaving a silent stub or claiming reversal; see [the Command workflow](references/workflows.md#add-a-command).

- `Base/` contains only framework bases grouped by `Systems`, `Models`, `Commands`, `Events`, and `Singletons`. Registration scope/types belong in `Core/Registry`; generic pooling, collections, math, and diagnostics belong in the matching `Utilities` subfolder. Network codecs/protocols belong in RoomNet, UI sorting contracts in UI, and storage contracts in Storage. Move scripts with their `.meta` files and preserve GUIDs. Directory ownership does not imply an independent assembly: inspect asmdefs before making that claim.

- Runtime framework code belongs in `pmr_-framework/Base`, `Core`, `Interfaces`, `Modules/*/Runtime`, or `Utilities`. Unity editor-only code belongs below an `Editor` directory and must not leak into `PMRFramework.asmdef`.
- Game-specific data and behavior belong in the consuming project, not in `pmr_-framework`, unless the request explicitly changes the reusable framework.
- Prefer the public facade `MainFrameWork.GetSystem<T>()`, `TryGetSystem`, `HasSystem`, `GetModel`, `TryGetModel`, `HasModel`, `CreateModel`, `TryCreateModel`, `CreateSystem`, `TryCreateSystem`, and `DestroyModel` in consumers. Types with `[RegisterModel]` or `[RegisterSystem]` are auto-created by the matching owner; consumers `Get` them and do not call `Create`. `Get/TryGet` without a bool (or with `false`) only query; explicit `initializeIfNeeded: true` initializes only the matched existing instance. `Has` never initializes. Default MainFrameWork APIs stay Global and ScenesFramework APIs stay in that scene; never add implicit owner fallback or creation to lookup APIs; `CreateModel`/`CreateSystem` only create untagged types and fail if the instance already exists. Use `ScenesFramework` Model APIs for Scene-owned state; do not construct, register, or dispose managed Models directly.
- Recommend a System/Command business structure: System owns business entry points, orchestration, dependencies, and Unity lifecycle; Command owns one explicit executable operation and its Undo when reversal is meaningful; Model remains a state repository only. Compose multi-step flows in Systems from Commands, and keep scene references out of pure Models. Do not put business orchestration into Models or unrelated MonoBehaviours. Tag Commands with `[RegisterCommand(typeof(HostSystem))]`; the host System constructs them when it is generated. Consumers `ExecuteCommand<T>` / `GetCommand<T>` on that System.
- `MainFrameWork` owns the only internal `PMR_ModelMgr` for its lifetime. Consumer assemblies cannot construct or access the manager directly; use the MainFrameWork facade for Global Models and the owning `ScenesFramework` for Scene Models. Multiple loaded ScenesFramework instances may coexist, but only the first ScenesFramework in each Unity Scene is accepted; later ones are warned and ignored. `ActiveSceneRuntime`/`ScenesFramework.Current` return the first loaded-Scene match (registered owner preferred within each Scene, otherwise first hierarchy match) without warning, not an ownership limit. Use `ScenesFramework.GetSceneFrameworks()` or `MainFrameWork.SceneFrameworks` for explicit selection. Optional `SceneGameObjectRouter` auto-registration and target lookup stay strictly within the Router's own Unity Scene, never via `Current` or key matching. Model identity includes contract type, `Global`/`Scene` scope, and scene name, so concurrently loaded scenes should use unique names; ScenesFramework exit destroys only its Models, while MainFrameWork shutdown destroys all remaining Models.
- Runtime modules are selected by loaded assemblies and `PMR_RuntimeRegistry` entries, not by module JSON. `MainFrameWork` creates every missing registered Global System and Global Model; a matching `ScenesFramework` creates tagged Scene Systems and Models on enter. Pre-place a System component before framework initialization when it needs serialized project configuration.
- Core player runtime in `Base`, `Core`, `Interfaces`, and `Utilities` must remain reflection-free. Register System factories, services, injectors, flow metadata, network codecs, RPCs, and SyncVars explicitly; `PMR_BaseModel` subclasses are created directly by the framework and need no Model factory. `[RegisterModel]` / `[RegisterSystem]` discovery lives in `AttributeRegistration/` so those core folders stay reflection-free. Editor-only reflection stays below an `Editor` directory. `PMR_ZeroReflectionBuildValidator` fails the player build only for those core folders; optional module Runtime logs a warning and does not fail the build. `Type.IsAssignableFrom` and `Type.IsInstanceOfType` are allowed.
- Preserve Unity serialization compatibility when renaming serialized fields or types. Use `FormerlySerializedAs` or a migration where required.
- Check `.asmdef` references whenever code crosses assembly boundaries. The game runtime assembly currently references `PMRFramework`; editor assemblies must reference both their game/editor dependencies explicitly.

## Verification

For parameterized operations, use `BaseCommand<T>` and the host's `ExecuteCommand<TCommand, TParameter>(parameter)`; never invoke the generic base's parameterless Execute or assume execution registers a missing Command. Undo stays parameterless and uses state saved by the Command. See the [Command contract](references/architecture.md#command-contract) and [workflow](references/workflows.md#add-a-command).

The System Panel loads registered Commands only for the selected runtime System, never while building the tree. Unsupported editor parameter types disable Execute; Script and the global latest-operation Undo remain available; see the workflow for the supported inputs.

- Re-read changed lifecycle paths and all call sites found by `rg`.
- Check Unity console compilation after C# or `.asmdef` changes. If Unity MCP is available, refresh assets, inspect console errors, and run the relevant EditMode/PlayMode tests.
- For persistence changes, round-trip representative data through every affected backend.
- For UI changes, verify panel registration, open/close, pooling, and scene transitions.
- For networking changes, verify host and client paths separately; do not infer symmetry from one side.
- Update this skill when a framework change invalidates its lifecycle rules, source map, or recommended workflow.

