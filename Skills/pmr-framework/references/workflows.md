# PMR Development Workflows

For Unity module folders, scripts/assets, multiple Systems, scene placement, Inspector wiring, state ownership, cross-module flows, naming and class layout, follow [PMR Unity 项目结构与代码规范](code-structure.md). Use the workflows below for concrete framework APIs.

For a new game, a one-sentence brief or a substantial new feature, start with [game development workflow](game-development-workflow.md). It establishes the plan, official-module discovery and user decisions before these implementation recipes, and requires cleanup of task-only generators and verification menus before delivery.

## Recommended Business Loop

For new business notifications shared by Systems, modules or UI, prefer an owner-managed `PMR_EventCenter`. Choose the Model's state owner, the System/Command mutation entry and the center's Global/Scene owner before wiring subscribers. Keep local component callbacks local when framework ownership adds no value.

```text
UI / gameplay / CLI
    -> System business entry / hosted Command
    -> validate and update the authoritative Model
    -> owning EventCenter publishes the completed change
    -> active subscribers query current state and refresh / present effects

Successful Undo -> restore state -> publish the corresponding change
Panel open     -> subscribe -> query current state immediately
Panel close    -> unsubscribe from the same center instance
```

Required operations and results use direct System calls or hosted Commands. Events synchronously notify current listeners, do not replay history, and catch listener exceptions while continuing dispatch; they cannot establish completion of a required save/reward step or a transaction. Give each mutation one notification publisher, including its Undo path, so wrappers and views do not publish duplicates. A rejected operation must not emit a success notification.

Declare centers before owner startup and acquire them through `MainFrameWork.GetEventCenter<T>()` or an explicitly selected `ScenesFramework.GetEventCenter<T>()`. A missing required center is an ownership/startup error, not a reason to construct a replacement. Cache the subscribed instance for cleanup, reacquire Scene centers after re-entry, and pair System init/dispose, Panel open/close or View activation/pool boundaries. Subscribe before the initial state query so views also show changes that happened while closed.

Validate normal execution, rejection, CLI/Undo where applicable, repeated open/close, Scene exit/re-entry and isolation between loaded owners. Use the Event statistics window for actual subscribers; start Record explicitly for observed counts/callers. Edit Mode code relationships are not live subscriptions. See [event center setup](#add-an-event-center) and the [project workflow](game-development-workflow.md) for delivery checks.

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
    public int Coins;

    protected override void OnInitModel() { }
    protected override void OnDisposeModel() { }
}
```

If the Model has `[RegisterModel(FrameworkType.Main)]` or `[RegisterModel(FrameworkType.Scene, key)]`, query it with `GetModel`/`TryGetModel`; the owner creates it during startup or scene enter. `CreateModel` is only for types without that attribute. Create untagged Global instances through `MainFrameWork.CreateModel<PlayerProgressModel>()`. Create untagged Scene state through the owning `ScenesFramework.CreateModel<T>()`; never use direct construction as a managed instance. Destroy explicitly through the same owner when its lifetime should end early, otherwise Scene exit or MainFrameWork shutdown performs cleanup. Prefer public serializable fields or confirm the chosen backend's property support. Keep Unity scene objects and transient subscriptions outside the Model.

Tagged Models must have a public parameterless constructor (the compiler-generated constructor is sufficient for a normal class). The Framework registers, initializes, owns, and later disposes the instance. `OnInitModel` may query other Models; pure lookup may return a Model still initializing; recursive explicit initialization returns false and logs a circular-initialization warning. For untagged Models, create both first, then wire cross-references after `CreateModel` returns.

For persistence convenience, wrap the Model with `new ModelStorageSkill(model)`. The skill implements `IModelSkill` and exposes `Save`/`Load` methods without changing the Model inheritance chain. The Storage System remains responsible for providers and serialization; use an explicit copy/migration step in the Model or storage workflow when the schema needs one.

Before changing persistence, inspect `PMR_StorageSystem.LoadModel` and the selected provider. Base-class fields, polymorphism, dictionaries, Unity objects, and schema evolution need explicit verification.

## Add a System

For optional Model Slots, follow [Slot contracts and examples](../../../Base/Models/Slots.md). A Model retains SlotPosition<TSlot> from DigSlot<TSlot>(), or marks its writable instance field with optional [DigOnInit] for assignment before OnInitModel (non-generic Position requires [DigOnInit(typeof(TSlot))]); property/field based Slots inherit PMR_BaseSlot, and business uses Position LoadAsync/GetSlot/Release. Model IsInitialized is independent of every Slot's loading state; a synchronous OnInitModel may start a load without waiting. Use Slot Own(lease) for automatic explicit-resource cleanup, not field reflection. Legacy BaseSlot<TData> Read/Modify remains supported. There is no Slot registration or universal Add/Remove. Model Panel reads selected Slot data. Play Mode EditorCommands `/DigSlot <Model,Slot>` and `/FillSlot <Model,Slot>` use shared CLI Undo; fills require explicit detached snapshots and property Slots implement explicit restoration.

From UI or other consumers, prefer `MainFrameWork.Call<CombatSystem>(system => system.BusinessMethod())` or the owning `ScenesFramework.Call`. For a return value, use `Query((CombatSystem system) => system.Value)`. Use Try variants when the target can legitimately be absent. Within a System, use protected `GetLocalModel<T>()` and `GetLocalSystem<T>()` for dependencies in its own owner; keep explicit facade calls when deliberately addressing a different owner. Lookup only queries, and business dispatch requires synchronous initialization; use the owner's `InitializeSystem<T>()` / `InitializeModel<T>()` for explicitly deferred instances. Direct invocation is synchronous and has no automatic Undo; compose hosted Commands inside the business method when reversal is required.

```csharp
using PMR;

[RegisterSystem(FrameworkType.Main)]
public sealed class CombatSystem : PMR_BaseSystem, IUpdateSystem
{
    private PlayerProgressModel model;
    private CombatEvents events;

    protected override void OnInitSystem()
    {
        model = GetLocalModel<PlayerProgressModel>();
        events = MainFrameWork.GetEventCenter<CombatEvents>();
        if (model == null || events == null)
            throw new System.InvalidOperationException("Combat dependencies unavailable.");
        events.Register(CombatEvents.Changed, OnChanged);
    }

    public void OnSystemUpdate() { }

    protected override void OnDisposeSystem()
    {
        events?.UnRegister(CombatEvents.Changed, OnChanged);
        events = null;
    }

    private void OnChanged() { }
}
```

Choose ownership deliberately:

- Scene System: place the component in a scene with a `ScenesFramework`, set its `FrameworkKey`, and call `PMR_Framework.RegisterSystem(FrameworkType.Scene, key, system)` explicitly, or add `[RegisterSystem(FrameworkType.Scene, "key")]` to the placed component and `GetSystem`.
- Global placed System: place the component under `MainFrameWork` and call `PMR_Framework.RegisterSystem(FrameworkType.Main, system)` explicitly.
- Attribute shorthand: add `[RegisterSystem(FrameworkType.Main)]` or `[RegisterSystem(FrameworkType.Scene, "key")]` to a `PMR_BaseSystem` class. Place the component in the scene/prefab; the framework registers it without creating missing instances. Use `GetSystem` to query it, or explicitly `CreateSystem` when runtime creation is intended.
- Model owner metadata: add `[RegisterModel(FrameworkType.Main)]` or `[RegisterModel(FrameworkType.Scene, "key")]` and `GetModel`; use `RegisterModel` for an existing instance. Do not `CreateModel` a tagged type.
- Persistent custom System: register it with `PMR_RuntimeRegistry.RegisterSystem<CombatSystem>()` from a Bootstrap component before the first MainFrameWork `Awake`. Place and configure the System component before startup; this declaration does not create it.
- Optional module System: keep its `BeforeSceneLoad` registration beside the module runtime source. Module JSON is editor package metadata and does not gate initialization.

The example uses the Global `CombatEvents` declared below. A Scene System must acquire its Scene center from the explicitly selected owning `ScenesFramework`; do not use `ScenesFramework.Current` to guess an owner or assume a `GetLocalEventCenter` helper exists. `GetLocalModel/GetLocalSystem` remain the local dependency APIs.

Always unregister event subscriptions in `OnDisposeSystem`, including owner-managed centers: a System can be removed before its center exits. This hook also runs if initialization fails partway through, so guard resources that may not have been assigned. Keep cleanup safe after partial acquisition; framework cleanup continues other objects and reports failures after completion. See [failure handling](architecture.md#lifecycle-failure-handling).

System business code uses PMR hooks and tick interfaces, without Unity `Awake`, `Start`, `OnEnable`, `OnDisable`, `Update`, or `OnDestroy` methods. MainFrameWork and ScenesFramework own Unity notifications and discover declared components; the plain C# `PMR_RuntimeScheduler` dispatches lifecycle work and prunes destroyed Systems through the manager. No companion component is added to a System. Do not call `InitSystem`/`DisposeSystem`: those methods belong to an internal interface. Move existing Unity initialization/disposal work into PMR hooks and remove `base.Awake()`/`base.OnDestroy()` when migrating. Disabling a component does not dispose its PMR state. Use framework `CreateSystem` or explicit registration for runtime component additions.

## Add a Command

All Commands use the same per-execution reversal contract; see [unified Undo](cli.md#unified-undo). Use one same-named `.cs` file per Command in the owning feature's `Commands/` folder. Preserve namespaces, attributes and Unity GUIDs when moving existing scripts.

The C# creation window, batch writer and AI creation API share `Editor/CreateMultipleMonoScripts/MonoScriptTemplate.cs`. Keep its parameterless/generic and typed sync/async Command hooks aligned with this contract; do not emit Undo stubs. Use `Tests~/CommandUndo/VerifyTemplates.ps1` to compile generated variants after changing the template.

Tag an ordinary Command with `[RegisterCommand(typeof(HostSystem))]`, or use `[RegisterCLICommand(typeof(HostSystem), "name", "hint")]` to include CLI exposure. Keep its public parameterless constructor; each matching host constructs its own reusable instance. Multiple host types are supported. Runtime lookup/execution never creates a missing Command; use `RegisterCommand<T>()` explicitly for untagged on-demand Commands.

Keep orchestration on Systems and persistent state on Models. In a Command, implement Execute and capture a successful mutation's exact target and delta with `RegisterUndo(() => ...)`:

```csharp
[RegisterCommand(typeof(CombatSystem))]
public sealed class AddCoinsCommand : PMR_Command.BaseCommand<int>
{
    public override void Execute(int amount)
    {
        var player = PMR.MainFrameWork.GetModel<PlayerProgressModel>();
        if (player == null) throw new System.InvalidOperationException("Player model unavailable.");
        player.Coins += amount;
        RegisterUndo(() => { player.Coins -= amount; return true; });
    }
}
```

Capture locals instead of mutable Command fields. Return false from the reversal if current business conditions reject it, without partially modifying state. Throw or implement `PMR_Command.ICommandStatus` to report execution rejection; normal void return means invoked. Only queries declare `IsReadOnly => true`. A mutation without a receipt does not enter Undo history; it leaves earlier receipts available and does not consume history capacity.

The example above shows the Undo receipt only. When the operation has consumers, acquire its required event center before mutation and publish the defined change after both successful Execute and successful Undo. Keep this in the authoritative mutation path so gameplay, UI and CLI update the same views; see [recommended business loop](#recommended-business-loop).

Use `ExecuteCommand<AddCoinsCommand, int>(10)` and `UndoCommand()` on the host. System history, CLI and editor share `CommandExecutor` / `CommandHistory`, each retaining five successful mutations with Undo receipts in its originating channel. Typed Undo only accepts a matching latest recorded receipt. Do not call raw Command.Execute or construct unmanaged Commands to bypass these boundaries. For custom channels, invoke CommandExecutor and record/dispose its result explicitly.

Typed host helpers `CliCommand<TSystem, TParameter>` and `AsyncCliCommand<TSystem, TParameter>` use this same reversal contract. Implement bool-returning `OnExecute` or Task<bool>-returning `OnExecuteAsync`, then `RegisterUndo(host => ...)`. Await the System's `ExecuteCommandAsync` for asynchronous operations. Completion must cover post-await business work; business code owns cancellation/compensation. Verify repeated execution/Undo, failure/Undo, retry, cross-channel isolation and host invalidation.

While playing, `PMR_Framework/Debug/System Panel` uses `PMR_SearchTreeEditorWindow`: select one runtime System in the left tree to read and draw only that System's registered Commands on the right. Building or refreshing the tree enumerates Systems without accessing their Commands; no System selection (including a selected category) means no Command loading. Keep Global/Scene groups, search, refresh, All/Global/Scene scope filtering, and the draggable divider. The selected System exposes Script/Object; each Command exposes Script/Execute. Execute goes through `CLIEditorCore.Shared`; the panel has one global latest-operation Undo control (maximum five), shared with Editor CLI and MCP. There is no per-command history skipping.

For generic Commands, the panel supports parameter inputs for `string`, `bool`, `int`, `long`, `float`, `double`, enums, `Vector2`, `Vector3`, `Vector4`, `Vector2Int`, `Vector3Int`, `Color`, `Rect`, `Bounds`, and `UnityEngine.Object` or derived types. Other types show an unsupported-input message and disable Execute only; Script and the global latest-operation Undo remain available. Runtime code can still pass any T through `ExecuteCommand<TCommand, TParameter>(parameter)`. Do not fall back to parameterless Execute for generic Commands.

### Registration display metadata

Use independent `[SystemAlias("Name")]` / `[SystemTag("Folder")]`, `[ModelAlias("Name")]` / `[ModelTag("Folder")]`, and `[CommandAlias("Name")]` / `[CommandTag("Folder")]` on the corresponding class. Keep `RegisterSystem`, `RegisterModel`, and `RegisterCommand` for ownership and construction. Alias names the panel item/file-style node; Tag defines its outer-to-inner folder path, e.g. `[CommandTag("GM", "Resources")]` plus `[CommandAlias("Adjust wood")]` displays `GM / Resources / Adjust wood`. No disk files are renamed.

Editor consumers share cached `Editor/Diagnostics/PMR_RegistrationMetadata.cs`. Alias and path independently use the nearest nonblank declaration; paths preserve order and repeated levels, skipping blank entries. No Alias falls back to type name; no Tag places the item directly under its framework owner. System and Model searches and editor CLI queries include panel aliases/paths. Exact debug alias lookup still reports ambiguity for multiple matches. Keep stable runtime ids as tree keys.

`[CommandInstruction("instructions")]` supplies operational help; the two-string title remains a panel-name fallback. CLI `Aliases` retains only alternate invocation names, and `RegisterCLICommand.Tag` retains its own help category. Panel `CommandAlias` and `CommandTag` do not alter CLI invocation or help routing.

`[PMR.HideCommandInPanel]` is inherited Command metadata that hides the Command's entire card from the System Panel. Untagged Commands remain visible. It does not change hosting, runtime execution, Undo, or registration counts; the selected System reports visible/hidden counts and explains when all its Commands are hidden. Filter only while displaying the selected System's Commands, without loading Commands while building the System tree. Use this for internal flows; retain GM and testing operations as visible in consumers that follow that convention.

Every visible hosted Command has a Script button beside its title, including manually registered Commands. Script lookup first uses MonoScript class identity, then checks declarations in the type's compiled assembly source files for compatibility with existing shared files; prefer standalone same-named files for new or refactored Commands. Ambiguous source matches are rejected rather than selecting an arbitrary file. Clicking Script selects and pings the source asset in the Project window. After splitting Commands, verify that Script resolves each visible type to its own file.

For chat-driven Commands, put command name, aliases, usage, parameter shape, and cheat requirement on metadata owned by the Command type and let PMR CLI discover and dispatch it. CLIRuntimeHelper only binds UI and calls the core; it has no network/room-session configuration. Keep `/Clear` and `/GM -1` as local CLI commands; do not add a string switch to the UI. Chat text received from RoomNet is display-only and must never be fed back into the input helper or CLI. Re-check host authority and live System/Command registration at execution time. Generate help and completion from the same registry, and add chat exposure only for explicitly intended GM/test Commands.

When a chat Command targets a player, resolve the optional name through the live room register/display-name mapping and use the current session Model/player object; omit the name for the local player. Never encode player names or tokens in the chat UI or a command switch. Reject missing or stale targets before Execute and report the reason through the existing chat/system feedback path.

Mark writable instance fields with `[PMR.CommandParameter]` or `[PMR.CommandParameter("Target")]` to expose them in the System Panel, including private fields declared by base Commands. Supported field types match generic parameter inputs; `GameObject`, Component, and asset references use an ObjectField that accepts scene objects. Edits write directly to the hosted Command instance and parameterless `Execute()` can read those fields. Generic Commands still require their typed parameter. Readonly or unsupported marked fields disable Execute with a diagnostic. This is editor parameter binding, not Unity scene/asset persistence: values last only for the Command instance's lifetime and are lost when it is recreated or the domain reloads.

Command buttons defer invocation until after GUI drawing and recheck that the host and Command are still registered. Verify these boundaries in [the System panel](../../../Editor/Diagnostics/PMR_SystemRegister.cs) and [the shared tree window](../../../Editor/Toolkit/PMR_SearchTreeEditorWindow.cs).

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

[RegisterEventCenter(FrameworkType.Main)]
public sealed class CombatEvents : PMR_EventCenter
{
    public const string Changed = "changed";
    public const string DamageApplied = "damage-applied";

    public CombatEvents()
    {
        CreateEvent(Changed);
        CreateEvent<int>(DamageApplied);
    }
}
```

The Global declaration matches the System recipe above. Most per-battle events should instead use `[RegisterEventCenter(FrameworkType.Scene)]` and `sceneFramework.GetEventCenter<CombatEvents>()` for a specified Scene owner, with the collaborating Models/Systems assigned deliberately. Use the optional second attribute argument to restrict creation to one FrameworkKey. Never declare the same center type for both scopes.

```csharp
// After Global startup; acquire from the selected Scene owner for Scene events.
var events = MainFrameWork.GetEventCenter<CombatEvents>();
if (events == null) throw new System.InvalidOperationException("CombatEvents unavailable.");
events.Register<int>(CombatEvents.DamageApplied, OnDamageApplied);
// The authoritative business path calls this after applying damage:
events.Invoke<int>(CombatEvents.DamageApplied, 10);
// Subscriber cleanup uses the same center instance and callback:
events.UnRegister<int>(CombatEvents.DamageApplied, OnDamageApplied);
```

`OnDamageApplied` is the subscriber's `void OnDamageApplied(int damage)` callback. Constant keys let callers use center Register/Invoke APIs without exposing event instances; typed instance properties created with `CreateEvent` are also supported. Construct definitions only, before binding; factories run before owner Models/Systems initialize. Owner exit clears owned events, and earlier subscriber exit must still explicitly unsubscribe. A released center is not reusable; Scene re-entry creates a fresh declared instance. Legacy standalone/static events remain supported for existing consumers, but do not provide managed owner isolation and cleanup.

Use events for notifications; persistent state remains in Models. See [event center API](../../../Base/Events/EventCenters.md) for manual registration, cleanup and migration.

## Add a Panel

When PMR UI is installed, follow its [module Skill](../../../Modules/pmr_-ui/Skills/pmr-ui/SKILL.md) and [UI Prefab convention](../../../Modules/pmr_-ui/Skills/pmr-ui/references/ui-prefab.md). They own panel registration, optional Fader/CanvasGroup setup, Panel/Item/Widget lifecycle and decorator placement. Use `PMR_UI` for panel Open/Close; do not introduce a second panel manager. Structured generation/registration uses the adjacent `pmr-ui-ai` Skill.

## Add Persistence

- Place and configure `PMR_StorageSystem` before startup, then acquire it from the framework. Registration does not create a missing component.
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
- Consuming runtime code explicitly references `PMRFramework` and each module assembly it uses (`PMR.Audio`, `PMR.UI`, `PMR.Storage`, `PMR.RoomNet`, `PMR.ProjectMatrix`, or `PMR.SteamNet`). Consuming editor code also references the relevant runtime and Editor assemblies. See [assembly ownership and migration](assemblies.md); autoReferenced does not supply transitive references to custom asmdefs.

