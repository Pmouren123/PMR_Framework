<p align="center">
  <img src="Branding/PMR_Logo.svg" alt="PMR Framework logo" width="128" height="128">
</p>

<h1 align="center">PMR Framework</h1>

<p align="center"><strong>v2.0.0</strong> · Unity core runtime framework</p>

<p align="center">
  <a href="./README.md">简体中文</a> · <a href="./README.en.md" aria-current="page">English</a>
</p>

PMR Framework manages Systems, Models, Commands, Events, and scene lifecycles. This README covers the core runtime, built-in CLI, and core editor tools.

## Navigation

| Task | Start here |
| --- | --- |
| Set up the framework | [Getting started](#getting-started) |
| Choose ownership and initialization/disposal boundaries | [Core objects and lifecycle](#lifecycle) |
| Choose a Command base and understand registration/Undo | [Commands](#commands) |
| Name and categorize System, Model, and Command panel items | [Panel names and folders](#panel-metadata) |
| Inspect and edit live Model data | [Model debugging](#model-debugging) |
| Implement and invoke CliCommand reversal | [Undoing a CliCommand](#cli-undo) |
| Register console commands and use tags/paged help | [CLI](#cli) |
| Use events, routing, services, and mailboxes | [Other core capabilities](#core-utilities) |
| Find debugging tools and source | [Core editor tools](#editor-tools), [Source and documentation](#source) |
| Diagnose lookup, CLI, and Undo failures | [FAQ](#faq) |

<a id="getting-started"></a>

## Getting started

### 1. Dependencies and entry point

Place the framework directory under your Unity project's `Assets`, preserving `.meta` files. The current [PMRFramework.asmdef](PMRFramework.asmdef) references `Unity.Addressables` and `Unity.ResourceManager`; install Addressables through Unity Package Manager first. Business assemblies reference `PMRFramework`; editor integrations reference `PMRFrameworkEditor`.

In the startup scene, choose `GameObject > PMR_Framework > MainFrameWork`. Keep one global entry point; it persists across scenes.

### 2. Define state and a business entry point

Save these as separate `PlayerModel.cs` and `PlayerSystem.cs` files in your project's business directory:

```csharp
using PMR;
using PMR_Model;

[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
}
```

```csharp
using PMR;

[RegisterSystem(FrameworkType.Main)]
public sealed class PlayerSystem : PMR_BaseSystem
{
    public bool TryAdjustCoins(int amount)
    {
        var model = MainFrameWork.GetModel<PlayerModel>();
        if (model == null) return false;

        long next = (long)model.Coins + amount;
        if (next < 0 || next > int.MaxValue) return false;
        model.Coins = (int)next;
        return true;
    }
}
```

The framework creates attributed types automatically. After initialization, query and call the System:

```csharp
var player = MainFrameWork.GetSystem<PlayerSystem>();
bool succeeded = player != null && player.TryAdjustCoins(100);
```

<a id="lifecycle"></a>

## Core objects and lifecycle

### Responsibilities

| Object | Responsibility | Usage |
| --- | --- | --- |
| `System` | Business entry points, orchestration, dependencies, Unity lifecycle | Derive from `PMR_BaseSystem` |
| `Model` | Business state | Derive from `PMR_BaseModel`; retain a public parameterless constructor |
| `Command` | One executable operation and its reversal receipts | Hosted by a System |
| `Event` | State-change notifications | Consumers read authoritative state from Models |

Systems may compose Commands. Models do not orchestrate workflows. Commands are plain C# objects; each host owns a separate instance.

### Global and Scene ownership

| Scope | Owner | Registration example | Disposal |
| --- | --- | --- | --- |
| Global | `MainFrameWork` | `[RegisterSystem(FrameworkType.Main)]` | Global framework shutdown |
| Scene | The scene's `ScenesFramework` | `[RegisterSystem(FrameworkType.Scene, "BattleRoom")]` | Owning scene exit |

Models use the matching `[RegisterModel(...)]`. For scene ownership, choose `GameObject > PMR_Framework > ScenesFramework` in that scene, set its `Framework Key`, and use the same key in registration attributes.

- `MainFrameWork.GetSystem/GetModel` defaults to Global; `scene.GetSystem/GetModel` queries only that owner's scene. Queries do not fall back across scopes.
- Each Unity Scene accepts at most one `ScenesFramework`. Additive scenes can each have one; concurrent entries should have unique Framework Keys.
- `ScenesFramework.Current` returns the first matching entry across loaded scenes, which need not belong to Unity's active scene. Select explicitly through `ScenesFramework.GetSceneFrameworks()` or `MainFrameWork.Current.SceneFrameworks`.

### Lookup, creation, and destruction

```csharp
var system = MainFrameWork.GetSystem<PlayerSystem>();
MainFrameWork.TryGetModel(out PlayerModel model);
bool registered = MainFrameWork.HasSystem<PlayerSystem>();

// Initializes only an existing match; does not create a missing object.
var ready = MainFrameWork.GetSystem<PlayerSystem>(initializeIfNeeded: true);
```

| Operation | Contract |
| --- | --- |
| `Get` / `TryGet` | Query by default; missing objects return `null` / `false` |
| `Has` | Check registration without initialization |
| `Create` / `TryCreate` | Explicitly create untagged types; fail if already present in the target scope |
| `DestroyModel<T>()` | Destroy through the owning `MainFrameWork` or `ScenesFramework` |

Do not `Create` types already tagged with `[RegisterSystem]` / `[RegisterModel]`. A Model constructed directly with `new` is unmanaged.

### Initialization and updates

System hooks are `OnRegisterSystem`, `OnInitSystem`, `OnDisposeSystem`, `OnUnregisterSystem`, and `OnSceneRuntimeDestroying`. Models can override `OnInitModel` and `OnDisposeModel`. Clean up subscriptions and owned resources at the matching disposal boundary.

| Interface | Callback |
| --- | --- |
| `IUpdateSystem` | `OnSystemUpdate()` |
| `ILateUpdateSystem` | `OnSystemLateUpdate()` |
| `IFixedUpdateSystem` | `OnSystemFixedUpdate()` |
| `IAsyncInitSystem` | `OnAsyncInit()` |

Lower `Priority` values run first; ties follow registration order. `MainFrameWork.Ready` means synchronous framework setup is complete. Check `PMR_SystemMgr.IsAsyncInitializing` / `AsyncInitProgress`, or a project readiness signal, for asynchronous initialization.

<a id="commands"></a>

## Commands

### Choosing BaseCommand or CliCommand

`CliCommand<TSystem, TParameter>` derives from `PMR_BaseCommand<TParameter>`, which derives from `BaseCommand<TParameter>`. It adds result tracking, host validation, and reversal receipts to a normal Command. Business code can call it directly too.

| Comparison | `BaseCommand` / `BaseCommand<T>` | `CliCommand<TSystem, TParameter>` |
| --- | --- | --- |
| Override | `void Execute()` / `void Execute(T)` | `bool OnExecute(TSystem, TParameter)` |
| Business success | Implement `ICliCommandStatus` yourself | Tracks `LastSucceeded` automatically |
| Host access | Cast/check `Owner` yourself | Supplies the typed System and checks initialization, registration, and ownership |
| Undo | Implement `Undo()` and add `[RegisterCommandUndo]` for shared history, or provide `ICliUndoSource` | Call `RegisterUndo(host => ...)` with this execution's reversal |
| Typical use | Internal operations or custom execution-state handling | Parameterized operations needing shared results, host checks, and reversal receipts |

Use `BaseCommand` for parameterless operations and `BaseCommand<T>` for ordinary parameterized operations. For tracked async work, use `AsyncCliCommand<TSystem, TParameter>` and implement `Task<bool> OnExecuteAsync(...)`. `PMR_BaseCommand` and `PMR_BaseCommand<T>` are naming aliases for the ordinary bases.

**Inheritance determines capabilities. Registration attributes determine hosting and CLI exposure.**

| Registration | Result |
| --- | --- |
| `[RegisterCommand(typeof(PlayerSystem))]` | Hosted by the System; callable by business code and System Panel |
| `[RegisterCLICommand(typeof(PlayerSystem), "coins", "<amount>")]` | Hosted by the System and exposed to CLI |

`BaseCommand` can also carry `[RegisterCLICommand]`. Deriving from `CliCommand` does not expose a command automatically. `[RegisterCLICommand]` includes host registration; do not add a second `[RegisterCommand]`. Text-to-parameter conversion belongs to the CLI invoker, not exclusively to the `CliCommand` base.

### Hosting and business calls

Declare each Command in its own same-named `.cs` file and retain a public parameterless constructor. The framework constructs one instance per host; a System holds one instance per concrete Command type. `[RegisterCommand(typeof(FirstSystem), typeof(SecondSystem))]` can target multiple hosts.

Inside the hosting System, call the registered instance:

```csharp
ExecuteCommand<AdjustCoinsCommand, int>(10);
UndoCommand<AdjustCoinsCommand>();
```

The next section provides `AdjustCoinsCommand`. Lookup and execution do not create missing Commands. Call `RegisterCommand<TCommand>()` explicitly only for on-demand creation of untagged Commands; do not construct a temporary instance for every execution.

Parameterized Commands require `Execute(T)`; their parameterless `Execute()` throws. Direct business calls do not automatically enter CLI/editor Undo history.

### Undo and asynchronous boundaries

- `BaseCommand.Undo()` owns its reversal behavior, state, and repeated-call protection. Systems do not maintain an Undo stack.
- Ordinary `BaseCommand` / `PMR_BaseCommand` classes can add `[RegisterCommandUndo]`. Successful CLI/editor execution captures a shallow copy of the Command and history invokes that copy's `Undo()`, without an explicit `RegisterUndo` call. Save this operation's reversal parameters during `Execute`. Reference-type data remains shared; capture separate copies of mutable lists/dictionaries when needed. Direct business calls do not enter history.
- After successful mutation, `CliCommand` calls `RegisterUndo(...)` capturing the exact targets and actual deltas. Reversal is not automatic when no operation is registered.
- CLI/editor history takes ownership of independent receipts through `ICliUndoSource.TakeUndo()`. Once handed over, undo through that channel; direct `UndoCommand` and channel history are separate reversal paths.
- `AsyncCliCommand` tracks the whole async operation and rejects concurrent execution of the same instance. Business code still owns cancellation, compensation, permissions, and target-validity conditions.

<a id="panel-metadata"></a>

### Panel names and folders

System, Command and Model use separate panel attributes; registration attributes control lifetime and hosting:

| Type | Item name | Folder path |
| --- | --- | --- |
| System | `[SystemAlias("Player system")]` | `[SystemTag("Game", "Player")]` |
| Model | `[ModelAlias("Round data")]` | `[ModelTag("Level", "Resources")]` |
| Command | `[CommandAlias("Adjust wood")]` | `[CommandTag("GM", "Resources")]` |

Place the attributes directly on the corresponding class:

```csharp
using PMR;
using PMR_Model;

[RegisterModel(FrameworkType.Main)]
[ModelAlias("Round data")]
[ModelTag("Level", "Resources")]
public sealed class RoundModel : PMR_BaseModel
{
    public int Wood { get; set; } = 100;
}
```

The Model Panel displays `Level / Resources / Round data` under the Global owner group. The two display attributes alone never create or initialize a Model.

`XXAlias("Name")` names the panel item/file-style node. `XXTag("Outer", "Inner")` defines its folder path, for example `GM / Resources / Adjust wood`. These attributes do not rename files on disk. Without an alias, panels show the type name; without tags, items sit directly under their framework owner. Search includes both. The Model Panel lists live instances and reads current values on selection and expansion.

CLI `Aliases` still supplies executable alternate command names, and `RegisterCLICommand.Tag` still groups CLI help. Both are independent of panel attributes.

These specialized attributes are in `PMR`:

| Attribute | Purpose |
| --- | --- |
| `[CommandInstruction("Instructions")]` | Command instructions; `CommandAlias` names the panel item |
| `[HideCommandInPanel]` | Hide the card without changing runtime invocation |
| `[CommandParameter("Target")]` | Expose writable instance fields, including private/inherited fields, as panel inputs |

`CommandParameter` edits affect the current instance, not saved scenes/assets. Alias and folder path independently use the nearest nonblank declaration in the type hierarchy. Folder order and repeated levels are preserved; blank entries are skipped. The two-argument `CommandInstruction` title remains a fallback when no `CommandAlias` is set.

<a id="cli"></a>

## CLI

### Register a command

Save this as `AdjustCoinsCommand.cs`, reusing the quick-start `PlayerSystem`:

```csharp
using PMR;

[RegisterCLICommand(typeof(PlayerSystem), "coins", "<amount>", Tag = "Player",
    Aliases = new[] { "金币" })]
public sealed class AdjustCoinsCommand : CliCommand<PlayerSystem, int>
{
    protected override bool OnExecute(PlayerSystem system, int amount)
    {
        var target = MainFrameWork.GetModel<PlayerModel>();
        if (!system.TryAdjustCoins(amount)) return false;

        // Register this execution's reversal; the callback does not run yet.
        RegisterUndo(host =>
        {
            // Check that the original Model is still the target when undoing.
            if (!ReferenceEquals(MainFrameWork.GetModel<PlayerModel>(), target))
                return false;

            // Reverse this delta without overwriting changes made afterward.
            return host.TryAdjustCoins(-amount);
        });
        return true;
    }
}
```

The example reverses this execution's delta and checks that the same Model still exists. Real operations should also validate their round, target, and permission conditions.

The three required registration arguments are host type, command name, and hint. The optional `Tag` (also accepted as the fourth positional argument) groups CLI help; the query panel's folders use the separate `CommandTag` attribute. `Aliases` provides alternate invocation names. Names omit `/`; CLI tags use one token without whitespace or a leading slash, and cannot be numeric page tokens.

<a id="cli-undo"></a>

### Undoing a CliCommand

**After a successful mutation in `OnExecute`, register the reversal with `RegisterUndo(...)`, then invoke Undo through the original calling channel.** In the example, `host.TryAdjustCoins(-amount)` performs the reversal; the base does not infer it automatically.

#### 1. Implement the reversal

`RegisterUndo` accepts a `Func<TSystem, bool>` callback. `host` is the original host, validated at Undo time. Captured `target` and `amount` identify this execution's target and delta.

- Register after successful mutation, then return `true` from `OnExecute`. Returning `false` or throwing clears this execution's receipt.
- Callback returns `true`: reversal completed; the receipt is consumed, preventing repeated application.
- Callback returns `false`: current conditions reject reversal, such as coins already spent or a replaced target. CLI keeps the record for a later retry.
- One execution has one pending receipt. Calling `RegisterUndo` again replaces the earlier callback. Put multiple reversal steps in one callback and ensure a failed attempt cannot leave a partial reversal.

The base seals the `Execute` and `Undo` entry points. Normally, implement `OnExecute` and register the callback without overriding `Undo()`.

#### 2. Undo from CLI or the editor

In the same CLI console, enter:

```text
/gm -1
/coins 10
/undo
```

After `/coins 10` succeeds, CLI takes ownership of its receipt. `/undo` invokes the registered callback and removes the 10 coins added by that operation. The console and System Panel also offer latest-operation Undo buttons using the same editor history.

For the default runtime CLI's code entry point, undo through the same core:

```csharp
var cli = PMR_Framework.Instance.CLI;
cli.Dispatch("/gm -1"); // Requires authority on the current runtime channel.
CliExecutionResult execution = cli.Dispatch("/coins 10");
if (execution.Succeeded)
{
    CliExecutionResult reversal = cli.Undo();
}
```

This is a synchronous example. Wait for asynchronous execution to finish before undoing it. The default runtime channel's `cli.Undo()` does not reverse editor-channel commands.

#### 3. Undo from direct business calls

When bypassing CLI/editor history, use paired System calls after the framework and host are ready:

```csharp
var system = MainFrameWork.GetSystem<PlayerSystem>();
system.ExecuteCommand<AdjustCoinsCommand, int>(10);
system.UndoCommand<AdjustCoinsCommand>();
```

The default `OnUndo` invokes the callback still held by the Command. This path retains only the current receipt that has not been transferred, without multi-step history; the next execution clears or replaces it. If CLI/editor history executed the operation, that channel already owns the receipt, so undo through that channel.

Override `protected override bool OnUndo(PlayerSystem system)` when extending direct-call reversal. However, **CLI history invokes the receipt created by `RegisterUndo` directly, bypassing `OnUndo`**. Overriding only `OnUndo` without registering a receipt does not enable `/undo`.

### Query and execute

Enter Play Mode and open `PMR_Framework > Debug > PMR CLI`:

```text
/gm -1
/help
/Player Help
/coins 10
/undo
```

| Input | Purpose |
| --- | --- |
| `/help`, `/help 2` | Top-level menu/page; 10 entries per page |
| `/Player Help`, `/Player Help 2` | Expand the Player folder/page |
| `/help Player 2` | Equivalent category query |
| `/gm -1`, `/gm 0` | Enable/disable this channel's privileged dispatch |
| `/undo` | Reverse this channel's latest successful operation |
| `/clear` | Clear the current console transcript |

Help, Tab completion, and query panels show only registered, initialized hosts in scope and hide empty folders. Help and completion additionally apply session authority filtering. Tags do not change invocation names: use `/coins 10`. Direct invocation of an unavailable command never creates its host.

The default scope includes Global Systems and Scene Systems in Unity's active scene. Runtime authority defaults to `Debug.isDebugBuild` and can be changed through `RuntimeAuthority`; `/gm -1` enables dispatch only when that predicate permits it. Business permission checks and argument validation remain the Command/System's responsibility.

### Core API and results

The framework creates and owns `PMR_Framework.Instance.CLI`, disposing it before Systems. Reuse that instance:

```csharp
var cli = PMR_Framework.Instance.CLI;
CliExecutionResult result = cli.Dispatch("/help");
string[] suggestions = cli.Suggestions("/co");
```

`Output` delivers text; `Logged` delivers typed logs. Business operations can call `CliOutput.TryWrite(message, level)` to route feedback to the invoking CLI channel; `true` means the channel accepted it.

`Dispatch` returns a stable result object that async execution updates in place. Check `Completed` before `Code`, `HasBusinessResult`, and `BusinessSucceeded`:

- `SUCCEEDED`: the Command reports business success.
- `INVOKED`: invocation completed without business status; this does not prove business success.
- `HOST_UNAVAILABLE`, `AUTHORITY_REQUIRED`, `INVALID_ARGUMENT`: host, authority, or parameter requirements failed.
- `BUSY`: an operation is still running.

The default invoker supports one primitive numeric, bool, char, enum, or string parameter, or one writable `CommandParameter` field on a parameterless Command. Implement `ICliArgumentCommand` for custom syntax; inside `CliCommand`, route it through `ExecuteWith(...)` to retain validation and result tracking.

Each channel retains up to 200 output entries and five successful operations. Undo targets only the latest record. Failures and help do not enter history. A successful operation without a receipt returns `UNDO_UNSUPPORTED` and cannot be skipped to reach older entries. Undo is rejected during async execution; failed reversal keeps the record.

Editor CLI and System Panel share `CLIEditorCore.Shared`; the default runtime channel is separate. Reset/disposal invalidates stale feedback without rolling back committed business changes. See the [CLI reference](Skills/pmr-framework/references/cli.md) for advanced sessions and interfaces.

<a id="core-utilities"></a>

## Other core capabilities

### Events

```csharp
using PMR;

public static class PlayerEvents
{
    public static readonly PMR_Event<int> CoinsChanged = new PMR_Event<int>();
}
```

Subscribe with `Register(handler)` and unsubscribe with `UnRegister(handler)`. Events dispatch a snapshot and isolate individual listener exceptions. Ordinary C# listeners should explicitly unsubscribe at disposal. Models hold authoritative state; events carry notifications.

### Scene object routing

`SceneGameObjectRouter` registers with the accepted `ScenesFramework` in its own Unity Scene. Configure same-scene object routes/aliases in the Inspector, then query through `scene.Router(path)` or `scene.TryGetGameObject(path, out target)`.

Keys are case-sensitive. Duplicate keys, destroyed objects, and cross-scene targets resolve to null. Each scene owner accepts one Router. `RegisterGameObject`, `UpdateGameObject`, `UnregisterGameObject`, and `ClearGameObjects` change mappings only, without creating, moving, or destroying targets.

### Services and explicit registration

`PMR_ServiceContainer` provides service containers. `PMR_RuntimeRegistry` explicitly registers Systems, Models, services, injection, and flow metadata. Custom startup registrations must precede `MainFrameWork.Awake`.

Attribute bootstrapping in `AttributeRegistration/` writes declarations to the runtime registry. `Base/`, `Core/`, `Interfaces/`, and `Utilities/` keep core runtime code reflection-free; attribute discovery and CLI conversion live outside these directories.

### Model key/value data and mailboxes

Alongside business fields, Models offer `Set<T>`, `Get<T>`, `TryGet<T>`, `Remove`, and `ClearData`.

| Type | Purpose |
| --- | --- |
| `PMR_Mailbox<T>` | FIFO; at capacity `Post` drops the oldest item, while `TryPost` rejects the new item |
| `PMR_SingleSlotMailbox<T>` | Single slot; `Post` overwrites, while `TryPost` rejects an occupied slot |
| `PMR_ConcurrentMailbox<T>` | Thread-safe FIFO |
| `PMR_PooledMailbox` | Type-keyed pooled FIFOs, returning inner containers when empty |
| `PMR_ShareBox` | Objects indexed by type and id |

Callers own these containers; no framework registration is needed. See [Utilities](Utilities/) for APIs.

<a id="editor-tools"></a>

## Core editor tools

| Menu | Purpose |
| --- | --- |
| `PMR_Framework > Debug > System Panel` | Select a runtime System to inspect Commands, enter parameters, and execute |
| `PMR_Framework > Debug > Model Panel` | Inspect instantiated Models on demand and edit writable data |
| `PMR_Framework > Debug > 事件统计` | Inspect events and listeners |
| `PMR_Framework > Debug > PMR CLI` | Independent console: input, logs, detail copying, latest-operation Undo |
| `PMR_Framework > Debug > PMR CLI 命令查询` | Independent query window: CommandTag folders, search, usage, hosts, and script location |

The console and query panel are independent windows that can be docked/resized separately. “填入 CLI” and command double-click prepare console input without executing. Closing either window does not dispose the shared session.

System Panel loads Commands only after selecting a System. Commands use `CommandTag` folders, and their inputs are drawn only after expanding the folder. Systems expose Script/Object, Commands expose Script/Execute, and the top Undo button targets the shared editor history's latest operation. Script locates the source in Project.

System Panel command inputs support primitive numeric values, string, bool, enums, common Unity vector/geometry types, and `UnityEngine.Object` subclasses. Other types disable Execute with a diagnostic; runtime generic calls still accept their parameter type.

<a id="model-debugging"></a>

### Model debugging

Enter Play Mode and open `PMR_Framework > Debug > Model Panel`. The tree lists only framework-owned Model instances, grouped by Global / Scene ownership and `ModelTag` folders, with `ModelAlias` item names.

- Select a Model to inspect current data. Rows show only type, name, and value.
- Class objects, lists, and dictionaries start collapsed. Their getters and contents are read on expansion, including each nested level.
- While focused, the window refreshes the selected Model's visible data every 0.5 seconds, without reading all Models every frame.
- Edit writable scalar fields, properties, list elements, dictionary values, and Data entries directly. Class and collection references cannot be replaced; writable data inside them can be edited. Read-only members remain read-only.

Edits immediately affect the live instance. Saving to disk still requires the application's persistence flow.

For Debugger API queries, list instances first, then use a returned `id` to read the target's current data:

```json
{"action":"list_models","registeredOnly":true,"includeState":false}
```

```json
{"action":"get_model","id":"RoundModel@Global"}
```

Call `PMR.Editor.PMR_DebugAI.Execute(requestJson)`. Lists return summaries by default; `includeState:true` reads matching results' data. `get_model` always reads the target's current fields, public readable properties, and Data entries. Queries select by identity, filters, and limit before reading state, and never create or initialize a Model. This API is read-only; edit values through the Model Panel. See the [Debug AI API](Skills/pmr-debug-ai/references/api.md) for the full protocol.

<a id="source"></a>

## Source and documentation

| Directory | Contents |
| --- | --- |
| [Base](Base/) | System, Model, Command, Event, and related bases |
| [Core](Core/) | Global/scene entry points, lifecycle, registration, and services |
| [Interfaces](Interfaces/) | Object, update, and invocation contracts |
| [Utilities](Utilities/) | Pools, collections, mailboxes, math, and diagnostics |
| [AttributeRegistration](AttributeRegistration/) | Attribute registration bootstrap |
| [CLIRunTimeCore](CLIRunTimeCore/) | CLI metadata, parsing, sessions, results, and reversal receipts |
| [Editor](Editor/) | Core editor tools and CLI editor adapter |
| [Skills](Skills/) | Task-oriented architecture and workflow references |

Runtime code belongs to `PMRFramework`; core editor code belongs to `PMRFrameworkEditor`. Read the [core architecture](Skills/pmr-framework/references/architecture.md), [development workflows](Skills/pmr-framework/references/workflows.md), and [CLI reference](Skills/pmr-framework/references/cli.md) for details. AI entry points are [AGENTS.md](AGENTS.md) and [Skill Bus](Skills/skill-bus/SKILL.md).

<a id="faq"></a>

## FAQ

**Why does `GetSystem` / `GetModel` return null?** Check the entry point, registration, and matching Global/Scene owner. Queries never create missing objects or fall back across scopes.

**Why is async initialization still running after `Ready`?** `Ready` covers synchronous setup. Check async progress or a project readiness signal.

**Why is a command missing from CLI?** Check `[RegisterCLICommand]`, host registration/initialization, the active scene, and session authority. Deriving from `CliCommand` alone does not expose it. Unavailable hosts and empty folders are hidden.

**Why is Undo unsupported when `Undo()` is implemented?** Add `[RegisterCommandUndo]` to an ordinary `BaseCommand` class to create per-execution receipts automatically. `CliCommand` / `AsyncCliCommand` still use `RegisterUndo`; existing `ICliUndoSource` providers take precedence and never fall back to the attribute.

**Why does an object survive scene unload?** Global objects persist across scenes. Only objects registered with the scene owner follow its disposal boundary; unmanaged MonoBehaviours are outside PMR ownership.

## License

See [LICENSE](LICENSE).
