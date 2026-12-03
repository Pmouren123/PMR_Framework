# PMR CLI

PMR CLI, including its attachable input Helper, belongs to the framework. Its runtime implementation stays in `CLIRunTimeCore/` and the `PMRFramework` assembly; optional modules must not own, copy, or relocate it. It has no project chat or networking dependency.

## Ownership and responsibilities

- `PMR_Framework.Initialize` constructs `CLIRunTimeCore` before initializing Systems and exposes it as `PMR_Framework.Instance.CLI`. Shutdown disposes its sessions before Systems. Consumers never construct another runtime core.
- `CLIRunTimeCore` owns session creation and release; `CliCommandCatalog` stores declarations supplied by the attribute bootstrap.
- `CliCommandRegistry` resolves declarations against the current registered System instances. It never creates Systems or Commands.
- `ICliCommandInvoker` handles argument conversion and invocation; pass an alternative to `CreateSession` to extend invocation without editing the session or UI.
- `PMR_CliSession` owns local authority state, history, async execution and output. Independent consoles have independent sessions but call the same hosted business Command instances.
- `CLIRuntimeHelper` is the framework-owned attachable input UI glue in `CLIRunTimeCore/UI/CLIRuntimeHelper.cs` (`PMRFramework` assembly). It owns input/button subscriptions, completion, input history and focus after submit. It calls CLIRunTimeCore directly and has no network, room or session configuration.
- `CLIEditorCore` owns a shared local session offline and attaches to the existing framework core when available. `PMR_CliWindow` is the console at `PMR_Framework/Debug/PMR CLI`; `PMR_CliCommandWindow` is the query window at `PMR_Framework/Debug/PMR CLI 命令查询`. CommandTag controls folders and CommandAlias controls display names; CLI Tag independently groups textual help. “填入 CLI” and double-click prefill input without executing. Both windows and the AI bridge share `CLIEditorCore.Shared`; closing either window never disposes it. EditorCommand types need no System registration; individual commands may require Play Mode. They appear under the fixed `EditorCommand` folder, with optional CommandTag subfolders. They require no `/gm -1`; that gate remains for hosted System commands. Runtime attachment, scene changes and Play transitions reset authorization and Undo history.
- `PMR_CLIBridge` provides structured editor responses; the MCP module exports it as `pmr_cli` in its default Core tool profile. The bridge uses `CLIEditorCore.Shared`, sharing Editor history with the CLI window and System panel; runtime UI has separate output and Undo history. See [AI workflow](../../pmr-cli-ai/SKILL.md).

The query window places a “常用” group first. Right-click any command to add/remove it. Favorites use assembly-name/type-name identity, independent of runtime host instances, and persist in project-scoped local `EditorPrefs`. Keep favorites when a host is unavailable; only ready catalog entries appear, so they return when the host is ready again. Favorites do not change execution, authority or registration.

The query window's “新建” menu and tree/background context menus create local custom folders (including subfolders) and generate CLICommand/EditorCommand scripts from editable TextAsset templates in `Editor/CLIEditorCore/Templates/`. Custom folders store shortcuts: right-click a command to add it to a folder, or remove its shortcut there. Deleting a custom folder removes its descendants and shortcuts, preserving scripts, CommandTag groups and favorites. Layout persists in project-scoped local `EditorPrefs`; these folders are navigation, not directories on disk. Unavailable commands retain their shortcuts and return when ready.

The command creation window previews the selected template, validates names and destinations, refuses overwrites and checks known target-assembly dependencies. The invocation name defaults to `Test`. For CLICommand, type the host System name directly (simple name when unique, otherwise the fully qualified name); the window resolves a compiled public concrete System and generates `CliCommand<TSystem, string>` plus `RegisterCLICommand`. It becomes queryable when the host is ready. EditorCommand is generated under an Editor directory with full `EditorCommandAttribute` naming, an optional path-mapping marker and no System registration. Creation from a custom folder stores a pending type shortcut before import/recompilation. Templates leave business execution explicitly unfinished with `NotImplementedException`; generated code does not advertise working Undo. Implement the operation and its per-execution `RegisterUndo` as appropriate.

Runtime CLI source is under `CLIRunTimeCore/`; editor source is under `Editor/CLIEditorCore/`. Both belong to the existing framework assemblies. Attribute and parameter reflection stays outside `Base/`, `Core/`, `Interfaces/` and `Utilities/`.

Keep `CLIRunTimeCore.cs` at the runtime directory root as the service entry point. Group supporting scripts by responsibility:

| Directory | Responsibility |
| --- | --- |
| `Base/` | Synchronous, asynchronous and session-local CLI Command bases |
| `Commands/` | Built-in authority, help, clear and Undo Commands |
| `Registration/` | Registration attribute, declaration catalog, host resolution, metadata and AOT processor |
| `Execution/` | Argument parsing, invocation contracts/implementation and execution results |
| `Session/` | Session state, input context, output routing and log entries |
| `UI/` | Framework-owned `CLIRuntimeHelper` input integration |

These subdirectories all compile into `PMRFramework`; do not add separate asmdefs. Move scripts with their `.meta` files, and update the ownership build validator and explicit test-project source paths when changing this layout.

Define a test command in an Editor assembly by deriving from `PMR.Editor.EditorCommand` and adding `[EditorCommandAttribute("name", "<args>", "description")]`. Implement `Execute(CliContext)` and use `context.Arguments` to parse the CLI text. The Editor-only base inherits the session-local CLI command contract, so the type is not registered to a System or included in player builds. `EditorCommand` commands do not require cheat authority; keep privileged checks on hosted business commands.

Place consuming code under an Editor-only asmdef referencing `PMRFrameworkEditor` and `PMRFramework`. Use the full `EditorCommandAttribute` name because the base class is also named `EditorCommand`. Mark queries `IsReadOnly => true`; mutations use the same per-execution `RegisterUndo(() => ...)` receipts as other Commands. The built-in `/editor.echo [text]` tests output without modifying state. AI uses `PMR_CLIBridge.Execute("list", query: "EditorCommand")` and `Execute("execute", "/editor.echo test")`, or the existing `pmr_cli` MCP tool. Catalog records include `group` and `requiresAuthority`; status reports `editorReady` separately from `runtimeReady`.

Basic EditorCommands live in `Editor/CLIEditorCore/Commands/`: `/ToolBarUse <menu path>` calls `EditorApplication.ExecuteMenuItem`, `/AssetPing <Assets/... or Packages/...>` pings a resource without changing selection, and `/SelectionInfo` reads selected object metadata. Paths retain spaces and accept matching outer quotes. ToolBarUse reports `ICommandStatus` success only when Unity accepts the menu item; it does not await work launched by the menu. Arbitrary menus cannot provide a generic CLI Undo receipt, so ToolBarUse never enters the CLI Undo stack; use Unity `Edit/Undo` only when the invoked operation supports it. AssetPing and SelectionInfo are read-only and leave Undo history intact. AI calls these through the same bridge after discovery, without GM or Play Mode.

Add `[EditorCommandPathMapping]` to concrete EditorCommands accepting one path argument. This marker enables a per-command Editor-only [EditorCommandPathMappingConfig](../../../Editor/CLIEditorCore/EditorCommandPathMappingConfig.cs) SO at `Assets/PMRProjectSettings/CLI/<EditorCommand name>PathMappings.asset`, managed by [EditorCommandPathMappingStore](../../../Editor/CLIEditorCore/EditorCommandPathMappingStore.cs). Optional attribute arguments declare alternating default alias/path pairs; ToolBarUse supplies Console/CLI defaults, while AssetPing starts empty. The tag does not imply System registration.

The CLI window's “EditorCommand 路径映射” section selects among tagged commands; each tagged command's query details also exposes its SO. Create missing folders/SO only through an explicit creation action, never during lookup or tree building. Both surfaces share the serialized-property editor with Unity Undo and saved edits. Config assets record their command owner; reject another command's asset rather than sharing it accidentally. Keep these project assets outside the framework and Resources; no runtime assembly references their Editor-only types.

`CLIEditorCore` installs an internal session argument resolver. Inside the managed execution boundary, before invoking the concrete command, it reads the tagged command's current SO, matches the entire argument text once (case-insensitive, optional outer quotes), and passes the mapped path in `CliContext.Arguments`. Do not map again inside concrete commands. Missing SO/unmatched input retains the original arguments; duplicate matching aliases and empty targets fail before command invocation. Untagged commands and runtime channels do not receive mapping. AI `list` marks `supportsPathMapping` and returns `pathMappingConfigs` with command, commandType, assetPath, exists and mappings (`alias`, `path`) for tagged commands in the result.

AI can edit these same SOs through `PMR_CLIBridge` / `pmr_cli`: `mapping_get` reads without creation, `mapping_set` upserts one alias (creating the SO when missing), and `mapping_remove` removes one alias without creating assets. Pass the command name/type in `command`, plus `mapping_alias` / `mapping_path` as appropriate. Each config record includes a content `revision`; passing it as `expected_revision` on writes prevents overwriting intervening human/AI edits (`MAPPING_CONFLICT` returns the current config without writing). Writes preserve other aliases, save the SO, repaint views and register Unity Editor Undo, leaving CLI Undo unchanged. See [AI mapping workflow](../../pmr-cli-ai/SKILL.md#edit-path-mappings).

## Register a business Command

```csharp
using PMR;

[RegisterCLICommand(typeof(InventorySystem), "coins", "<数量>，正数增加、负数减少", "Inventory",
    Aliases = new[] { "金币" })]
public sealed class AdjustCoinsCommand : CliCommand<InventorySystem, int>
{
    protected override bool OnExecute(InventorySystem system, int amount)
    {
        if (!system.TryAdjustCoins(amount)) return false;
        RegisterUndo(host => host.TryAdjustCoins(-amount));
        return true;
    }
}
```

The three required arguments are host System type, command name, and user-facing hint. Names omit the slash. `Aliases` supplies alternate invocation names; leave that CLI behavior independent of editor panel naming. The fourth `tag` constructor argument or named `Tag` sets the CLI help category, using one token without a leading slash (numeric page tokens are reserved). For panel names and folders, add `[CommandAlias("Adjust coins")]` and `[CommandTag("Inventory", "Resources")]` as separate attributes. `RegisterCLICommandAttribute` derives from `RegisterCommandAttribute`: the bootstrap hosts the same Command instance and records its CLI declaration. Do not add a second RegisterCommand or register another instance in OnInitSystem.

`/help` shows the first page of untagged commands and category entries, with 10 entries per page. `/help 2` opens the next page. `/Inventory Help` opens that category; `/Inventory Help 2` pages within it. `/help Inventory [page]` is an equivalent query. Help names and tags match without case sensitivity, and `/帮助` is also supported. Help and completion retain the session's authority filtering and include only commands with ready hosts, hiding empty categories. The editor tree and MCP `list` also show only ready commands. CLI Tag groups help; panel CommandTag controls editor folder paths. Execute `/coins 10` as before. Tab completion includes category help entries. Editor search and MCP `list` records include `tag`.

Use `[RegisterCommand(typeof(HostSystem))]` for Commands that should not be exposed to CLI, with separate `[CommandAlias("Display name")]` and `[CommandTag("Category")]` panel attributes. `CommandInstruction("instructions")` supplies help, and `HideCommandInPanel` controls visibility.

`CliCommand<TSystem, TParameter>` only adds typed host access and `ICommandStatus.LastSucceeded`; its `RegisterUndo(host => ...)` forwards to the ordinary BaseCommand receipt mechanism. Use the same host type in registration and the base. `AsyncCliCommand` adds `Task<bool> OnExecuteAsync`, `Completion`, `LastExecution` and `IsRunning`; business callers await the host's `ExecuteCommandAsync` API. CLI awaits the same `IAsyncCommand.Completion` through the common executor. Exceptions and cancellation propagate to the caller, and pending work blocks Undo. Business code owns cancellation and compensation.

The default invoker supports one primitive, enum or string `ICommand<T>` parameter, or one writable `CommandParameter` field on a parameterless Command. Implement `ICliArgumentCommand.ExecuteCli(string)` for custom syntax; in `CliCommand`, call protected `ExecuteWith(system => ...)` for result tracking. Ordinary Commands can implement `ICommandStatus` and `IAsyncCommand` from `PMR_Command` without depending on CLI contracts.

The bundled compiler generator emits CLI metadata and typed invokers for attributed source Commands, including decimal arguments. These calls still pass through the common executor and Undo history. For IL2CPP, registration types must be accessible within their assembly; private/protected `CommandParameter` fields require an `ICliArgumentCommand` implementation or an accessible field. `PMRAOT001` reports unsupported cases during Player compilation. See [AOT registration and verification](aot.md) before modifying generated registration, stripping or invocation behavior.

`PMR_AotProcessor` is the unified AOT entry: it installs/replays providers and routes `RegisterCli` / `DeclareCli` to the internal `CLIRunTimeCore/Registration/CliAotProcessor`. Generated CLI code registers a concrete factory, metadata and typed invoker together through `RegisterCli`. IL2CPP excludes reflection fallback and reports missing declarations; Editor/Mono keep compatibility. Custom parsers retain precedence. See [processor ownership and explicit registration](aot.md#unified-aot-processor-and-cli-handler).

## Unified Undo

Play Mode EditorCommands `DigSlot` and `FillSlot` accept `<Model,Slot>` (comma or whitespace separated). Resolve exact live Model ownership and reject ambiguous names; fill accepts `#PositionId` for multiple same-type Slots. Dig Undo fills its exact Position. Fill requires `CaptureUndoState` before release, then Undo restores the original logical Position and state only in the same Model lifecycle. Slots without a restorable snapshot are rejected before mutation; ordinary Model Panel fill remains available. See [Slot contracts](../../../Base/Models/Slots.md).

Every BaseCommand, including parameterless and generic aliases, captures a per-execution reversal with `RegisterUndo(() => ...)`. Capture target and delta in locals, and return true only after successful reversal. No Undo override, attribute or shallow-copy policy is involved. Typed CLI helpers use the same receipt via `RegisterUndo(host => ...)`.

System, CLI and editor all invoke [CommandExecutor](../../../Core/Commands/CommandExecutor.cs) and retain results through [CommandHistory](../../../Core/Commands/CommandHistory.cs). Each channel retains five successful mutations with Undo receipts and can reverse only the latest recorded receipt. `IsReadOnly => true` excludes queries; mutations without receipts also stay out of history, leaving prior receipts and history capacity unchanged. Callback rejection or exceptions retain a receipt for retry. Unregister/re-register invalidates old receipts; failures, cancellation and stale completions discard receipts. The shared command guard rejects concurrent execution and reentry during Undo across channels.

Use System `ExecuteCommand` / `ExecuteCommandAsync` and `UndoCommand()` for business calls. `UndoCommand<T>()` only accepts a matching latest entry and never skips another type. CLI and editor use their own originating history. Raw command `Execute` is an implementation entry and cannot register Undo outside the executor. Custom integrations must transfer or dispose the `CommandExecution` result; it can enter one history only once.

## Connect a runtime UI

Ensure the framework dependencies Addressables, uGUI (`UnityEngine.UI`) and TextMeshPro (`Unity.TextMeshPro`) are installed; Unity 6 provides TMP through the uGUI package. No PMR UI module is required. Business code referencing `CLIRuntimeHelper` references `PMRFramework`; code directly using TMP or Button types also references their assemblies.

When upgrading from a module-owned Helper, move/preserve its `.meta` GUID with the core script, remove the obsolete `Modules/pmr_-ui/Runtime/CLI/CLIRuntimeHelper.cs` and its old `.meta`, remove `PMR.UI.CLI.asmdef` and its `.meta`, and remove `PMR.UI.CLI` from consumer asmdefs. Keep exactly one Helper script with the original GUID; the new core copy already carries it. Framework update preserves `Modules`, so it does not automatically remove an older module copy. Recompile, then verify existing scene/Prefab references and persistent UnityEvent bindings.

Add `PMR/CLI/CLI Runtime Helper` to the UI and assign its TMP Input, optional submit Button, hint Text and output Text. The helper automatically subscribes/unsubscribes, filters canceled submissions, dispatches slash commands, clears command input, restores focus, completes Tab and navigates input history with Up/Down. Do not add another input/button dispatch listener in the presentation controller.

The helper only handles input content. Ordinary text is forwarded unchanged through `On Text Input` and is not cleared; connect that optional event to existing text handling, which decides when a successful send should clear the input. Unknown, unauthorized and unavailable slash commands remain consumed locally. `On Output` is for local display/history. Never connect received network messages back into Submit. This is a reusable input component, independent of networking and room lifecycle. A local history owner may subscribe to core.Output and supply core.ClearExternalHistory / RestoreExternalHistory so outputs and /clear Undo remain available while the input UI is closed; these are transcript hooks, not a command/network-session binding.

`CLIRunTimeCore.Dispatch`, `Suggestions`, `Output`, `Changed`, `Pending` and `AuthorityEnabled` expose a default local runtime channel. The core privately owns its state; UI never creates/binds/resets/disposes a session. Hiding or destroying UI only removes its listeners, so it does not interrupt business work. `ResetRuntimeInput()` is an explicit framework/business lifecycle operation. Advanced non-UI integrations may still request independent sessions with CreateSession.

The default runtime channel allows the `/gm -1` gate in development builds (`Debug.isDebugBuild`). Business owners can set core.RuntimeAuthority to another live predicate; null denies authority. Commands still enforce their own business authorization. This policy has no network/session dependency and is not configured by the presentation layer.

`CLIRuntimeHelper.TryHandle(text)` is the optional boolean entry: true consumes any slash input, including failures; false means ordinary text. Its `LastExecution` is a stable async result and `Pending` follows the core's operation. A missing/disposed framework reports RUNTIME_UNAVAILABLE without creating another framework; disabled TryHandle reports HELPER_DISABLED and publishes nothing. The core itself has Dispatch, but no TryHandle, TryHandleInput, LastExecution or ReleaseSession; retain the Dispatch result and dispose explicit sessions with session.Dispose(). `Suggestions` returns slash-prefixed names. In this project RoomChatPanel only handles normal chat, output display, layout and opening focus; its prefab wires the normal text event and UI references. It contains no CLI/session setup or command branches.

For integrations without a MonoBehaviour, the session API remains available:

```csharp
var cli = PMR_Framework.Instance.CLI.CreateSession(
    isAuthority: () => currentUserHasDebugAuthority);
cli.Output += ShowLocalConsoleMessage;
bool handled = cli.TryHandle(text);
// false means ordinary text; a chat adapter may send it as chat.
// Never feed received network chat back into TryHandle.
// On room/session authority changes:
cli.Reset();
// On UI/session owner disposal:
cli.Dispose();
```

Default host scope includes initialized Global Systems and Scene Systems whose registration SceneName equals SceneManager.GetActiveScene().name. Scene registration stores FrameworkKey in SceneName, so a custom key differing from the Unity scene name is omitted by this default provider. An explicit host provider can select the desired registered, initialized hosts; it never registers or creates them. `isAuthority` defaults to false. `/gm -1` enables privileged dispatch only while that authority predicate is true; `/gm 0` disables it. The editor uses a separate developer session. Game Commands must still enforce game-specific authority themselves.

Built-ins are session-local `/help [page]` (or `/help [Tag] [page]`), `/undo`, `/clear`, and `/gm <-1|0>`. Input always starts with `/`; the editor window may add it for convenience. Help and Tab completion read metadata. Optional ClearExternalHistory/RestoreExternalHistory delegates bridge a surrounding chat transcript; CLI has no game/UI reference.

`Dispatch(text)` returns a stable `CliExecutionResult` with structured code, completion state and optional business status. Async completion updates that same object. Reset/disposal invalidates its feedback; it does not implicitly reverse committed business work. `TryHandle` remains the boolean adapter for chat text.

The editor Script button selects and pings the script asset in Project; it does not open an external code editor.

## Lifecycle and failure behavior

- `GetCommands()` retains declarations for resolution/inspection, while `GetAvailableCommands()` filters by current host validity. Help, completion, the editor tree and MCP list exclude unavailable hosts; direct execution still reports the unavailable host and does not create one.
- Resolve and revalidate the current host for Execute and Undo. Unregistered, destroyed, uninitialized or out-of-scope hosts are not invoked; re-registration uses the currently hosted Command.
- Duplicate names or aliases report ambiguity for that command. Other commands, including help, remain usable.
- Async execution blocks another operation, including Undo, until completion. Recheck host and authority after completion. A completion from before Reset cannot clear a later operation's busy state or publish stale feedback.
- Framework shutdown and explicit session disposal invalidate pending feedback and release callbacks. Reset session-local authorization and built-in Undo history at the consuming session's lifecycle boundary.
- Object identity uses GetEntityId on UNITY_6000_3_OR_NEWER and GetInstanceID on earlier Unity versions, including 2022. Keep UnityEditor APIs out of runtime source.

## Undo history

System, runtime CLI and Editor each retain at most five successful, non-read-only operations that registered `RegisterUndo`, in strict receipt order. `/undo` and the Editor global Undo button reverse only the latest entry; a named target is rejected. Successful Undo removes one entry; rejected or failed Undo retains it for retry. Eviction/reset releases receipts without reversing business state. Failed calls, read-only queries and executions without receipts do not enter history. Commands without receipts do not change the stack, its capacity or the next Undo target. Clear and authority changes have their own exact receipts.

`CLIEditorCore.Shared` is shared by the CLI window, System panel Execute and MCP bridge. The game UI uses the core's separate default runtime channel. Shared hosted Commands transfer per-execution receipts, so one channel never reverses another channel's amount. The host must remain alive, registered, in scope and authorized; business code must also check target identity, round/generation and resources required by reversal.

## Categorized output and channel isolation

`PMR_CliSession.Logs` / `Logged` provide `CliLogEntry` with `Info`, `Warning` or `Error`; `History` / `Output` remain string-compatible. Each channel retains 200 output entries, independently of its five Undo entries. The Editor console supports severity counts/filtering, full selectable multiline details and copying the complete selected message. Toolbar Clear only clears output. Runtime Helper exposes `OnLog`, `LastLog` and `CopyLastOutput()` in addition to string output. MCP history includes `data.logs` with `level` and `message`.

Business notification entry points should first call `CliOutput.TryWrite(message, level)`. If true, CLI consumed the feedback: do not also append it to game chat or publish it to another console. Only fall back to ordinary business notification when false. The execution scope follows awaited work and Undo, and suppresses feedback from expired executions after reset/disposal. Do not capture all Unity Console messages or forward Editor session output into `CLIRunTimeCore.Output`. Editor execution writes only Editor logs; runtime execution writes only runtime logs. UI visibility does not choose the destination; the originating invocation does.
