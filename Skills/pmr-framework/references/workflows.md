# PMR Development Workflows

## Add a Model

Use a serializable pure C# class when the state needs PMR lifecycle management:

```csharp
using PMR;
using PMR_Model;

[System.Serializable]
[RegisterModel(FrameworkType.Main)]
public sealed class PlayerProgressModel : PMR_BaseModel
{
    public int Level;

    protected override void OnInitModel() { }
    protected override void OnDisposeModel() { }
}
```

If the Model has `[RegisterModel(FrameworkType.Main)]` or `[RegisterModel(FrameworkType.Scene, key)]`, query it with `GetModel`/`TryGetModel`; the owner creates it during startup or scene enter. `CreateModel` is only for types without that attribute. Create untagged Global instances through `MainFrameWork.CreateModel<PlayerProgressModel>()`. Create untagged Scene state through the owning `ScenesFramework.CreateModel<T>()`; never use direct construction as a managed instance. Destroy explicitly through the same owner when its lifetime should end early, otherwise Scene exit or MainFrameWork shutdown performs cleanup. Prefer public serializable fields or confirm the chosen backend's property support. Keep Unity scene objects and transient subscriptions outside the Model.

Tagged Models must have a public parameterless constructor (the compiler-generated constructor is sufficient for a normal class). The Framework registers, initializes, owns, and later disposes the instance. `OnInitModel` may query other Models; if that lookup re-enters a Model already initializing, the manager returns the in-progress instance and logs a circular-initialization warning. For untagged Models, create both first, then wire cross-references after `CreateModel` returns.

For persistence convenience, wrap the Model with `new ModelStorageSkill(model)`. The skill implements `IModelSkill` and exposes `Save`/`Load` methods without changing the Model inheritance chain. The Storage System remains responsible for providers and serialization; use an explicit copy/migration step in the Model or storage workflow when the schema needs one.

Before changing persistence, inspect `PMR_StorageSystem.LoadModel` and the selected provider. Base-class fields, polymorphism, dictionaries, Unity objects, and schema evolution need explicit verification.

## Add a System

```csharp
using PMR;

[RegisterSystem(FrameworkType.Main)]
public sealed class CombatSystem : PMR_BaseSystem, IUpdateSystem
{
    private PlayerProgressModel model;

    protected override void OnInitSystem()
    {
        model = MainFrameWork.GetModel<PlayerProgressModel>();
        CombatEvents.Changed.Register(OnChanged);
    }

    public void OnSystemUpdate() { }

    protected override void OnDisposeSystem()
    {
        CombatEvents.Changed.UnRegister(OnChanged);
    }

    private void OnChanged() { }
}
```

Choose ownership deliberately:

- Scene System: place the component in a scene with a `ScenesFramework`, set its `FrameworkKey`, and call `PMR_Framework.RegisterSystem(FrameworkType.Scene, key, system)` explicitly, or add `[RegisterSystem(FrameworkType.Scene, "key")]` and `GetSystem`.
- Global placed System: place the component under `MainFrameWork` and call `PMR_Framework.RegisterSystem(FrameworkType.Main, system)` explicitly.
- Attribute shorthand: add `[RegisterSystem(FrameworkType.Main)]` or `[RegisterSystem(FrameworkType.Scene, "key")]` to a `PMR_BaseSystem` class. The framework creates the missing instance; `GetSystem` it and do not call `CreateSystem`.
- Model owner metadata: add `[RegisterModel(FrameworkType.Main)]` or `[RegisterModel(FrameworkType.Scene, "key")]` and `GetModel`; use `RegisterModel` for an existing instance. Do not `CreateModel` a tagged type.
- Persistent custom System: register it with `PMR_RuntimeRegistry.RegisterSystem<CombatSystem>()` from a Bootstrap component before the first MainFrameWork `Awake`. Pre-place and configure it instead when it needs serialized references or non-default values.
- Optional module System: keep its `BeforeSceneLoad` registration beside the module runtime source. Module JSON is editor package metadata and does not gate initialization.

Always unregister static/non-Unity subscriptions in `OnDisposeSystem`.

## Add a Command

For an ordinary `BaseCommand` / `PMR_BaseCommand` with user-implemented `Undo()`, add `[RegisterCommandUndo]` to the class to opt into CLI/editor history without an explicit receipt call. Save each execution's reversal parameters in Command fields. The history captures a shallow snapshot, so copy mutable referenced data explicitly when needed; direct System calls do not enter session history. See [automatic Undo](cli.md#automatic-undo-for-ordinary-commands).

For a Command exposed to PMR CLI, use `[RegisterCLICommand(typeof(HostSystem), "name", "hint")]` instead of a separate RegisterCommand annotation. It registers the same System-owned instance and its console metadata. Framework-owned core/session lifecycle, custom arguments and unavailable-host behavior are documented in [PMR CLI](cli.md).

For a parameterized CLI operation, prefer `CliCommand<TSystem, TParameter>` with bool-returning `OnExecute` and per-execution `RegisterUndo(host => ...)` receipts, or `AsyncCliCommand<TSystem, TParameter>` with `Task<bool> OnExecuteAsync`. These bases own result and async plumbing; keep business permissions and reversal receipts in the business layer. The original bases below remain available for other Command contracts.

Prefer a standalone `<CommandType>.cs` in the owning feature's `Commands/` directory, with one Command class per file. Do not normally append Commands to a System file, nest them inside a System, or group concrete Commands in an aggregate source file. Command base classes should also have their own named files. Splitting files should preserve full type identity, attributes, host registration, parameter fields, Execute/Undo behavior, and conditional compilation guards; retain existing System script GUIDs and move existing standalone scripts with their `.meta` files.

Use the System/Command split for business code: keep entry points and orchestration on the host System, keep one operation per Command, and keep persistent state on a Model. Do not move workflow logic into Models or unrelated MonoBehaviours.

Tag a `BaseCommand` subclass with `[RegisterCommand(typeof(HostSystem))]`. To bind the same Command type to multiple Systems, pass multiple types: `[RegisterCommand(typeof(CombatSystem), typeof(ReplaySystem))]`. Keep a public parameterless constructor. Each matching host System `new`s its own Command instance when that System instance is generated:

```csharp
using PMR;
using PMR_Command;
using PMR_Model;

[RegisterCommand(typeof(CombatSystem))]
public sealed class AddCoinsCommand : BaseCommand<int>
{
    private PlayerProgressModel executedModel;
    private int lastAmount;

    public override void Execute(int parameter)
    {
        PlayerProgressModel player = MainFrameWork.GetModel<PlayerProgressModel>();
        if (player == null)
            return;
        executedModel = player;
        lastAmount = parameter;
        player.Coins += parameter;
    }

    public override void Undo()
    {
        if (executedModel == null)
            return;
        executedModel.Coins -= lastAmount;
        executedModel = null;
    }
}
```

The Command owns its undo state, including the affected Model. Direct calls to this example reverse only the latest successful execution and clear that state after Undo. Add `[RegisterCommandUndo]` for bounded CLI/editor history using per-execution shallow snapshots, or provide exact receipts through `ICliUndoSource` / the CLI bases when deeper capture or custom reversal policy is needed. The System itself has no Undo stack.

Design and implement Execute/Undo together for reversible operations. Capture only successful execution receipts: affected targets, actual deltas, or the old state needed for reversal. Undo must reverse this Command's own effects without overwriting later unrelated changes; failed execution must not create a receipt and repeated Undo must not repeat a refund or restoration. State whether Undo reverses the latest success or pops a history. For asynchronous work, define cancellation or compensation when Undo is requested before completion, and reject stale receipts after target destruction, session restart, or scene exit. Genuinely irreversible effects must have an explicit reason, reversal limits, and any available recovery path in CommandInstruction and Undo feedback; do not substitute a silent stub or manual-opposite-operation hint for an implementable Undo. Verify success→Undo, failed execution→Undo, repeated Undo, and applicable history or asynchronous boundaries.

Execute it from the host System:

```csharp
public void GrantCoins()
{
    ExecuteCommand<AddCoinsCommand, int>(10);
}
```

`OnInitSystem` and later can call `GetCommand`/`ExecuteCommand`. System disposal unregisters remaining Commands.

For an intentionally untagged Command, use `RegisterCommand<T>()` as the lazy registration path. It reuses the existing instance and only constructs and registers one when missing:

```csharp
private AddCoinsCommand GetOrCreateAddCoinsCommand()
{
    return RegisterCommand<AddCoinsCommand>();
}

public void GrantCoins()
{
    GetOrCreateAddCoinsCommand()?.Execute(10);
}

public void UndoGrantCoins()
{
    GetOrCreateAddCoinsCommand()?.Undo();
}
```

Do not execute a raw `new AddCoinsCommand()` when the Command should belong to the System. An unmanaged instance has no `Owner`, is absent from `Commands`/`GetCommand`, does not receive registration callbacks, and is not cleaned up with the System. `RegisterCommand<T>()` requires a concrete `BaseCommand` with a public parameterless constructor. Tagged Commands are still created automatically by the registry and normally should not be registered again.

While playing, `PMR_Framework/Debug/System Panel` uses `PMR_SearchTreeEditorWindow`: select one runtime System in the left tree to read and draw only that System's registered Commands on the right. Building or refreshing the tree enumerates Systems without accessing their Commands; no System selection (including a selected category) means no Command loading. Keep Global/Scene groups, search, refresh, All/Global/Scene scope filtering, and the draggable divider. The selected System exposes Script/Object; each Command exposes Script/Execute. Execute goes through `CLIEditorCore.Shared`; the panel has one global latest-operation Undo control (maximum five), shared with Editor CLI and MCP. There is no per-command history skipping.

For generic Commands, the panel supports parameter inputs for `string`, `bool`, `int`, `long`, `float`, `double`, enums, `Vector2`, `Vector3`, `Vector4`, `Vector2Int`, `Vector3Int`, `Color`, `Rect`, `Bounds`, and `UnityEngine.Object` or derived types. Other types show an unsupported-input message and disable Execute only; Script and the global latest-operation Undo remain available. Runtime code can still pass any T through `ExecuteCommand<TCommand, TParameter>(parameter)`. Do not fall back to parameterless Execute for generic Commands.

### Registration display metadata

Use independent `[SystemAlias("Name")]` / `[SystemTag("Folder")]`, `[ModelAlias("Name")]` / `[ModelTag("Folder")]`, and `[CommandAlias("Name")]` / `[CommandTag("Folder")]` on the corresponding class. Keep `RegisterSystem`, `RegisterModel`, and `RegisterCommand` for ownership and construction. Alias names the panel item/file-style node; Tag defines its outer-to-inner folder path, e.g. `[CommandTag("GM", "Resources")]` plus `[CommandAlias("Adjust wood")]` displays `GM / Resources / Adjust wood`. No disk files are renamed.

Editor consumers share cached `Editor/PMR_RegistrationMetadata.cs`. Alias and path independently use the nearest nonblank declaration; paths preserve order and repeated levels, skipping blank entries. No Alias falls back to type name; no Tag places the item directly under its framework owner. System and Model searches and editor CLI queries include panel aliases/paths. Exact debug alias lookup still reports ambiguity for multiple matches. Keep stable runtime ids as tree keys.

`[CommandInstruction("instructions")]` supplies operational help; the two-string title remains a panel-name fallback. CLI `Aliases` retains only alternate invocation names, and `RegisterCLICommand.Tag` retains its own help category. Panel `CommandAlias` and `CommandTag` do not alter CLI invocation or help routing.

`[PMR.HideCommandInPanel]` is inherited Command metadata that hides the Command's entire card from the System Panel. Untagged Commands remain visible. It does not change hosting, runtime execution, Undo, or registration counts; the selected System reports visible/hidden counts and explains when all its Commands are hidden. Filter only while displaying the selected System's Commands, without loading Commands while building the System tree. Use this for internal flows; retain GM and testing operations as visible in consumers that follow that convention.

Every visible hosted Command has a Script button beside its title, including manually registered Commands. Script lookup first uses MonoScript class identity, then checks declarations in the type's compiled assembly source files for compatibility with existing shared files; prefer standalone same-named files for new or refactored Commands. Ambiguous source matches are rejected rather than selecting an arbitrary file. Clicking Script selects and pings the source asset in the Project window. After splitting Commands, verify that Script resolves each visible type to its own file.

For chat-driven Commands, put command name, aliases, usage, parameter shape, and cheat requirement on metadata owned by the Command type and let PMR CLI discover and dispatch it. CLIRuntimeHelper only binds UI and calls the core; it has no network/room-session configuration. Keep `/Clear` and `/GM -1` as local CLI commands; do not add a string switch to the UI. Chat text received from RoomNet is display-only and must never be fed back into the input helper or CLI. Re-check host authority and live System/Command registration at execution time. Generate help and completion from the same registry, and add chat exposure only for explicitly intended GM/test Commands.

When a chat Command targets a player, resolve the optional name through the live room register/display-name mapping and use the current session Model/player object; omit the name for the local player. Never encode player names or tokens in the chat UI or a command switch. Reject missing or stale targets before Execute and report the reason through the existing chat/system feedback path.

Mark writable instance fields with `[PMR.CommandParameter]` or `[PMR.CommandParameter("Target")]` to expose them in the System Panel, including private fields declared by base Commands. Supported field types match generic parameter inputs; `GameObject`, Component, and asset references use an ObjectField that accepts scene objects. Edits write directly to the hosted Command instance and parameterless `Execute()` can read those fields. Generic Commands still require their typed parameter. Readonly or unsupported marked fields disable Execute with a diagnostic. This is editor parameter binding, not Unity scene/asset persistence: values last only for the Command instance's lifetime and are lost when it is recreated or the domain reloads.

Command buttons defer invocation until after GUI drawing and recheck that the host and Command are still registered. Verify these boundaries in [the System panel](../../../Editor/PMR_SystemRegister.cs) and [the shared tree window](../../../Editor/Toolkit/PMR_SearchTreeEditorWindow.cs).

The selected System's summary shows its attached GameObject as a read-only object field and its full hierarchy path. The toolbar's Object button selects and pings that same GameObject; this display does not reassign or move the System component.

## Add a Mailbox

Use `PMR_Mailbox<T>` as an Actor-style FIFO inbox, and `PMR_SingleSlotMailbox<T>` when only the latest item should occupy the slot. Own the instance on a System or other caller.

```csharp
using PMR;

public sealed class CombatSystem : PMR_BaseSystem, IUpdateSystem
{
    private readonly PMR_Mailbox<int> hits = new PMR_Mailbox<int>();
    private readonly PMR_SingleSlotMailbox<int> focus = new PMR_SingleSlotMailbox<int>();

    public void ReportHit(int targetId)
    {
        hits.Post(targetId);
        focus.Post(targetId);
    }

    public void OnSystemUpdate()
    {
        while (hits.TryReceive(out int targetId))
            HandleHit(targetId);

        if (focus.TryPeek(out int current))
            Track(current);
    }

    private void HandleHit(int targetId) { }
    private void Track(int targetId) { }
}
```

`Post` always stores the item: a full FIFO mailbox drops the oldest entry, an occupied single slot overwrites. `TryPost` leaves the mailbox unchanged when it is full. `TryReceive` takes the item out; `TryPeek` leaves it in place. Cross-thread producers use `PMR_ConcurrentMailbox<T>`, which stores items in a `ConcurrentQueue<T>`.

`PMR_PooledMailbox` is a type-keyed hub of those FIFO mailboxes. `Put<T>` rents a `PMR_Mailbox<T>` from `PMR_ObjectPool` on first insert. `Take<T>` / `TryTake<T>` dequeue; when that type is empty the inner mailbox returns to the pool and later `Get<T>` returns null.

`PMR_ShareBox` looks up by id. `Put<T>(id, item)` stores `T` under that id; `Get<T>(id)` / `Take<T>(id)` read or remove that exact entry. An empty type bin returns to the pool and later id queries return null.

## Add an Event Center

```csharp
using PMR;

public static class CombatEvents
{
    public static readonly PMR_Event Changed = new PMR_Event();
    public static readonly PMR_Event<int> DamageApplied = new PMR_Event<int>();
}
```

Use events for notifications rather than as the authoritative state store. Name payload types when arguments become ambiguous or exceed the supported generic event shape.

## Add a Panel

For the PMR UI runtime:

1. Derive the prefab controller from `PMR_BasePanel` and ensure it has a `CanvasGroup`.
2. Give the panel a unique name and set its category.
3. Register the prefab in a `PMR_Panel` database and assign that database directly to the manager component used by the project.
4. Open and close through `PMR_UI.Open(name, userData, animate)` / `PMR_UI.Close(name)` so lifecycle callbacks and instance ownership remain consistent.
5. Treat `OnInit` as once per instantiated object, `OnOpen`/`OnShow` as repeatable, and `OnHide`/`OnClose` as repeatable.

The UIKit panel generator and registration menus are editor-only. Inspect `Modules/pmr_-ui/Runtime/PMR_UISystem.cs` for runtime behavior and do not introduce a second panel manager.

## Add Persistence

- Acquire `PMR_StorageSystem` from the framework. Pre-place the component only when its serialized path or PlayerPrefs prefix must differ from defaults.
- Choose `Json`, `Binary`, or `PlayerPrefs` per data shape and migration needs.
- Call `SaveModel(model, key, backend)` and `LoadModel(model, key, backend)` from Storage. If `key` is omitted, the concrete Model type name is used.
- Use explicit stable keys when a Model type may be renamed; Model classes do not own storage keys.
- Use `SetProvider` for a custom `IPMR_StorageProvider` rather than branching the manager at every call site.
- Test missing data, corrupt data, overwrite, delete, and round-trip behavior.

## Change Core Behavior

Before editing a manager or lifecycle base:

1. Search framework and game consumers for the affected API or type.
2. Trace initialization, lookup, disposal, scene reload, explicit registrations, and Scene-scope paths.
3. Preserve subtype lookup and cache invalidation behavior unless the change explicitly replaces it.
4. Check duplicate registration and repeated initialization/disposal.
5. Compile both `PMRFramework` and consuming assemblies; then exercise at least one real project flow.

## Assembly Placement

- `PMRFramework.asmdef`: reusable runtime code, no `UnityEditor` dependency.
- `Editor/PMRFrameworkEditor.asmdef`: core editor tooling.
- Module metadata types (`BaseModule`, module JSON protocol/path helpers, package manager, creator, and config modifier) belong in Editor assemblies and must not leak into `PMRFramework`.
- Tool-specific editor assemblies, such as Excel and UI editor tooling, remain under their tool's `Editor` folder.
- Consuming runtime code adds `PMRFramework` to its `.asmdef` references. Consuming editor code also references the relevant runtime assembly.

