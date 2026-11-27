# PMR CLI

PMR CLI belongs to the framework, independent of project chat, networking and UI.

## Ownership and responsibilities

- `PMR_Framework.Initialize` constructs `CLIRunTimeCore` before initializing Systems and exposes it as `PMR_Framework.Instance.CLI`. Shutdown disposes its sessions before Systems. Consumers never construct another runtime core.
- `CLIRunTimeCore` owns session creation and release; `CliCommandCatalog` stores declarations supplied by the attribute bootstrap.
- `CliCommandRegistry` resolves declarations against the current registered System instances. It never creates Systems or Commands.
- `ICliCommandInvoker` handles argument conversion and invocation; pass an alternative to `CreateSession` to extend invocation without editing the session or UI.
- `PMR_CliSession` owns local authority state, history, async execution and output. Independent consoles have independent sessions but call the same hosted business Command instances.
- `CLIRuntimeHelper` is the attachable input UI glue in `Modules/pmr_-ui/Runtime/CLI` (`PMR.UI.CLI` assembly). It owns input/button subscriptions, completion, input history and focus after submit. It calls CLIRunTimeCore directly and has no network, room or session configuration.
- `CLIEditorCore` attaches to the existing framework core and supplies commands with ready hosts. `PMR_CliWindow` is the independent console at `PMR_Framework/Debug/PMR CLI`; its output expands with the window and owns input, logs and Undo controls. `PMR_CliCommandWindow` is the independent query window at `PMR_Framework/Debug/PMR CLI 命令查询`, using the shared searchable tree with folders grouped by CLI Tag. Its “填入 CLI” button and command double-click open/focus the console and prefill input without executing. Both windows share `CLIEditorCore.Shared`; closing either window never disposes the shared session. An offline editor has no executable catalog.
- `PMR_CLIBridge` provides structured editor responses; the MCP module exports it as `pmr_cli` in its default Core tool profile. The bridge uses `CLIEditorCore.Shared`, sharing Editor history with the CLI window and System panel; runtime UI has separate output and Undo history. See [AI workflow](../../pmr-cli-ai/SKILL.md).

Runtime CLI source is under `CLIRunTimeCore/`; editor source is under `Editor/CLIEditorCore/`. Both belong to the existing framework assemblies. Attribute and parameter reflection stays outside `Base/`, `Core/`, `Interfaces/` and `Utilities/`.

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

Prefer `CliCommand<TSystem, TParameter>` for parameterized business Commands. Implement `OnExecute(system, parameter)` returning business success; after a successful mutation call `RegisterUndo(host => ...)` with a receipt capturing that execution's exact targets and delta. The default `OnUndo` handles direct business calls; CLI takes ownership through `ICliUndoSource.TakeUndo`. Do not retain an additional unbounded per-command stack. The base supplies typed host access, guarded Execute/Undo and `ICliCommandStatus.LastSucceeded`; it clears previous success before each attempt, including exceptions. It requires an initialized, registered host that still owns this Command, including calls made directly from runtime code. Use the matching System type in both the tag and the base. Call through the host's existing `ExecuteCommand<TCommand, TParameter>` API; no separate registration or CLI adapter is needed.

For asynchronous operations, derive from `AsyncCliCommand<TSystem, TParameter>` and implement `Task<bool> OnExecuteAsync(system, parameter)` and call `RegisterUndo(host => ...)` after the whole operation succeeds. The base supplies `ExecuteAsync`, `LastExecution`, `Completion`, `IsRunning` and `LastSucceeded`. Completion covers the entire override, including post-await business work and compensation. Concurrent calls to the same hosted instance are rejected (CLI code `BUSY`), even from different sessions. `ExecuteAsync` propagates exceptions/cancellation to awaiters; the ICommand Execute adapter observes and logs failures without async void. Business code still owns cancellation/compensation and receipt validity. CLI Undo returns `BUSY` until the operation completes. A Command unregistered during execution cannot report stale success, even if that same instance is registered again. If overriding `OnUnRegisterCommand`, call the base implementation.

The default invoker supports one primitive, enum or string `ICommand<T>` parameter, or one writable `CommandParameter` field on a parameterless Command. Implement `ICliArgumentCommand.ExecuteCli(string)` for custom syntax; inside `CliCommand`, route it through protected `ExecuteWith(system => ...)` to retain host checks and result tracking. Existing `PMR_BaseCommand` implementations remain supported: implement `ICliCommandStatus` for success reporting and `IAsyncCliCommand.Completion` for asynchronous completion as needed. Preserve business authorization, validation and Undo behavior inside the Command/System. The bases do not assume a game, UI, network role or universal rollback policy.

## Automatic Undo for ordinary Commands

Use `[RegisterCommandUndo]` on an ordinary `BaseCommand` / `PMR_BaseCommand` class when users implement `Undo()` themselves:

```csharp
[RegisterCLICommand(typeof(InventorySystem), "coins", "amount")]
[RegisterCommandUndo]
public sealed class AddCoinsCommand : PMR_Command.PMR_BaseCommand<int>
{
    private int amount;
    public override void Execute(int value)
    {
        amount = value;
        ((InventorySystem)Owner).AddCoins(value);
    }
    public override void Undo() => ((InventorySystem)Owner).AddCoins(-amount);
}
```

After successful CLI/editor execution, `CliCommandUndo` captures a shallow Command copy; history calls that copy's `Undo()`. Scalar fields such as `amount` remain independent across executions and sessions. Reference fields still point to shared objects: capture independent copies of mutable collections or state explicitly when reversal requires them. The snapshot keeps `Owner` but is not registered as another hosted Command; do not use snapshot identity to query `Owner.HasCommand(this)` in Undo. The label does not generate business reversal or infer whether a void method silently rejected an operation. Throw on failure or implement `ICliCommandStatus`; rejected execution adds no entry, and rejected/throwing Undo keeps the receipt for retry.

Both parameterless and parameterized Commands work, including inherited labels and `IAsyncCliCommand` operations after successful completion. Unregistering/re-registering the original Command invalidates its old automatic receipts. Direct System execution does not enter session history. `[RegisterCommand]` plus this label also supports System Panel execution without exposing a CLI command. `ICliUndoSource` providers always take precedence, including a null receipt; keep `RegisterUndo` for `CliCommand` / `AsyncCliCommand`.

## Connect a runtime UI

Add `PMR/CLI/CLI Runtime Helper` to the UI and assign its TMP Input, optional submit Button, hint Text and output Text. The helper automatically subscribes/unsubscribes, filters canceled submissions, dispatches slash commands, clears command input, restores focus, completes Tab and navigates input history with Up/Down. Do not add another input/button dispatch listener in the presentation controller.

The helper only handles input content. Ordinary text is forwarded unchanged through `On Text Input` and is not cleared; connect that optional event to existing text handling, which decides when a successful send should clear the input. Unknown, unauthorized and unavailable slash commands remain consumed locally. `On Output` is for local display/history. Never connect received network messages back into Submit. This is a reusable input component, independent of networking and room lifecycle. A local history owner may subscribe to core.Output and supply core.ClearExternalHistory / RestoreExternalHistory so outputs and /clear Undo remain available while the input UI is closed; these are transcript hooks, not a command/network-session binding.

`CLIRunTimeCore.Dispatch`, `Suggestions`, `Output`, `Changed`, `Pending` and `AuthorityEnabled` expose a default local runtime channel. The core privately owns its state; UI never creates/binds/resets/disposes a session. Hiding or destroying UI only removes its listeners, so it does not interrupt business work. `ResetRuntimeInput()` is an explicit framework/business lifecycle operation. Advanced non-UI integrations may still request independent sessions with CreateSession.

The default runtime channel allows the `/gm -1` gate in development builds (`Debug.isDebugBuild`). Business owners can set core.RuntimeAuthority to another live predicate; null denies authority. Commands still enforce their own business authorization. This policy has no network/session dependency and is not configured by the presentation layer.

`TryHandle(text)` is the optional boolean entry: true consumes any slash input, including failures; false means ordinary text. `LastExecution` is a stable async result and `Pending` follows the core's operation. A missing/disposed framework reports RUNTIME_UNAVAILABLE without creating another framework; disabled TryHandle reports HELPER_DISABLED and publishes nothing. `Suggestions` returns slash-prefixed names. In this project RoomChatPanel only handles normal chat, output display, layout and opening focus; its prefab wires the normal text event and UI references. It contains no CLI/session setup or command branches.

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

Default host scope includes initialized Global Systems and initialized Systems in the active Unity Scene. An explicit host provider can narrow it; hosts must still be registered with the owning framework. `isAuthority` defaults to false. `/gm -1` enables privileged dispatch only while that authority predicate is true; `/gm 0` disables it. The editor uses a separate developer session. Game Commands must still enforce game-specific authority themselves.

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

Runtime and Editor each retain at most five successful operations, in strict execution order. `/undo` and the Editor global Undo button reverse only the latest entry; a named target is rejected. Successful Undo removes one entry; rejected or failed Undo retains it for retry. Eviction/reset releases receipts without reversing business state. Failed calls and `/help` do not enter history. A successful operation without an explicit `ICliUndoSource` receipt or an automatic `[RegisterCommandUndo]` receipt is an irreversible barrier (`UNDO_UNSUPPORTED`); it cannot be skipped to undo older operations. Clear and authority changes have their own exact receipts.

`CLIEditorCore.Shared` is shared by the CLI window, System panel Execute and MCP bridge. The game UI uses the core's separate default runtime channel. Shared hosted Commands transfer per-execution receipts, so one channel never reverses another channel's amount. The host must remain alive, registered, in scope and authorized; business code must also check target identity, round/generation and resources required by reversal.

## Categorized output and channel isolation

`PMR_CliSession.Logs` / `Logged` provide `CliLogEntry` with `Info`, `Warning` or `Error`; `History` / `Output` remain string-compatible. Each channel retains 200 output entries, independently of its five Undo entries. The Editor console supports severity counts/filtering, full selectable multiline details and copying the complete selected message. Toolbar Clear only clears output. Runtime Helper exposes `OnLog`, `LastLog` and `CopyLastOutput()` in addition to string output. MCP history includes `data.logs` with `level` and `message`.

Business notification entry points should first call `CliOutput.TryWrite(message, level)`. If true, CLI consumed the feedback: do not also append it to game chat or publish it to another console. Only fall back to ordinary business notification when false. The execution scope follows awaited work and Undo, and suppresses feedback from expired executions after reset/disposal. Do not capture all Unity Console messages or forward Editor session output into `CLIRunTimeCore.Output`. Editor execution writes only Editor logs; runtime execution writes only runtime logs. UI visibility does not choose the destination; the originating invocation does.
