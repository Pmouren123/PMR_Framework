<p align="center">
  <img src="Branding/PMR_Logo.svg" alt="PMR Framework logo" width="128" height="128">
</p>

<h1 align="center">PMR Framework</h1>

<p align="center"><strong>v2.0.0</strong></p>

<p align="center"><strong>Per Moudule Revolution</strong></p>

<p align="center">A modular core runtime framework for Unity</p>

<p align="center">
  <a href="./README.md"><img src="https://img.shields.io/badge/简体中文-555555?style=flat-square" alt="简体中文"></a>
  <a href="./README.en.md" aria-current="page"><img src="https://img.shields.io/badge/English-Current-2F81F7?style=flat-square" alt="English (current language)"></a>
</p>

PMR Framework is a Unity core runtime framework for managing game systems, game data, commands, events, and scene lifecycles.

For a typical project, remember four things:

1. Place a `MainFrameWork` in the startup scene.
2. Put business logic in `PMR_BaseSystem` subclasses.
3. Put game state in `PMR_BaseModel` subclasses.
4. Encapsulate reusable operations in `BaseCommand` subclasses and tag them with `[RegisterCommand(typeof(HostSystem))]`. The host System `new`s those Command instances when it is created.

These base classes are provided by the framework. Write project-specific logic and state in your own subclasses rather than modifying the framework base classes. For example: `PlayerSystem : PMR_BaseSystem`, `PlayerModel : PMR_BaseModel`, and `AddCoinsCommand : BaseCommand`.

## 1. Getting Started

### Add the global entry point

In Unity, choose:

`GameObject > PMR_Framework > MainFrameWork`

Use only one in the entire project. It persists across scenes.

### Manage scene-owned objects (optional)

If a scene has its own Systems or Models, choose the following in that scene:

`GameObject > PMR_Framework > ScenesFramework`

Systems and Models registered with that `ScenesFramework` are automatically cleaned up when the scene unloads.

### Scene GameObject routing (optional)

Add `SceneGameObjectRouter` to any GameObject in the target scene. It automatically registers with the framework in its own Unity Scene, without requiring the same GameObject or an explicit registration call. Without a scene framework it stays unregistered and never creates one. Each framework accepts at most one Router; additional Routers are rejected.

Drag same-scene objects into the Inspector to generate `FrameworkKey/root/child` routes, or edit custom aliases. Inactive objects are supported. Routes are case-sensitive; duplicate keys, destroyed targets, and cross-scene references resolve to null.

Use `scene.Router(route)` / `GetGameObject` / `TryGetGameObject` to query, `RegisterGameObject` to add, `UpdateGameObject` to replace a target, `UnregisterGameObject` to remove, and `ClearGameObjects` to clear mappings. These operations never create, destroy, or move targets. `GameObjectRouter` exposes `ISceneGameObjectRouter`; `HasRouter` checks availability. Without a Router, queries return null, mutations return false, and clearing is a no-op.

With additive scenes, only the first `ScenesFramework` in each Unity Scene is accepted; later frameworks in that same Scene are ignored with a warning, while frameworks in different Scenes coexist. `ScenesFramework.Current` / `ActiveSceneFramework` returns the first accepted framework without an additional warning. Use `ScenesFramework.GetSceneFrameworks()` / `MainFrameWork.Current.SceneFrameworks` to select from the list explicitly. Router registration always stays within its own Unity Scene, regardless of this convenience lookup.

## 2. Four Core Concepts

| Type | Responsibility | Common examples |
| --- | --- | --- |
| `System` | Execute logic and integrate with Unity's lifecycle | Combat, input, timers, quests |
| `Model` | Store state; data only | Player coins, level progress, inventory |
| `Command` | Encapsulate a directly executable operation | Change data, submit a request, trigger an action |
| `Event` | Notify listeners of state changes | Coins changed, quest completed |

Use a System for Unity lifecycle integration, a Model to remember data, a Command to encapsulate an operation, and an Event to notify others.

`Command` binds to one or more Systems with `[RegisterCommand(typeof(HostSystem))]` or `[RegisterCommand(typeof(FirstSystem), typeof(SecondSystem))]`. When each System is created, the framework `new`s a separate Command instance for that System and hosts, looks up, and executes it. When the System is disposed or unregistered, remaining hosted Commands are unregistered automatically.

## 3. Complete Example: Player Coins

This example demonstrates a common global player-data workflow: register a Model by attribute and modify its data through a System.

### PlayerModel.cs

```csharp
using PMR;
using PMR_Model;

[System.Serializable]
[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
    public int Level = 1;
}
```

The framework creates `PMR_BaseModel` subclasses directly. For a regular class, keep a public parameterless constructor.

### PlayerSystem.cs

```csharp
using PMR;

public sealed class PlayerSystem : PMR_BaseSystem
{
    private PlayerModel player;

    protected override void OnInitSystem()
    {
        player = MainFrameWork.GetModel<PlayerModel>();
    }

    public void AddCoins(int amount)
    {
        player.Coins += amount;
    }
}
```

### Register with MainFrameWork or ScenesFramework

A `System` is a `MonoBehaviour` registered as a component; a `Model` is a regular C# object registered through framework APIs. Their registration mechanisms differ.

#### Global Systems

1. Create a `MainFrameWork` in the scene: `GameObject > PMR_Framework > MainFrameWork`.
2. Attach `PlayerSystem` to the `MainFrameWork` GameObject or one of its children.

Register explicitly in the component's own lifecycle. Registration may happen before `MainFrameWork` initializes; the framework queues the request and calls `OnInitSystem` after initialization. Global Systems persist across scenes.

```csharp
private void Awake()
{
    PMR_Framework.RegisterSystem(FrameworkType.Main, this);
}

PlayerSystem playerSystem = PMR_Framework.GetSystem<PlayerSystem>();
```

Alternatively, annotate the class. Types with `[RegisterSystem]` are created automatically at startup; `GetSystem` them and do not call `CreateSystem` or place the component by hand:

```csharp
[RegisterSystem(FrameworkType.Main)]
```

Pre-place the component on `MainFrameWork` when it needs serialized configuration.

#### Scene Systems

1. Create a `ScenesFramework` in the target scene: `GameObject > PMR_Framework > ScenesFramework`.
2. Set a unique `Framework Key` in its Inspector, such as `BattleRoom`.
3. Attach the scene System to any GameObject in that scene, including child objects, and register it with the same key.

Explicit scene System registration:

```csharp
private void Awake()
{
    PMR_Framework.RegisterSystem(FrameworkType.Scene, "BattleRoom", this);
}
```

You can also specify the scene key with an attribute. Tagged scene Systems are created when the matching `ScenesFramework` enters; `GetSystem` them:

```csharp
[RegisterSystem(FrameworkType.Scene, "BattleRoom")]
```

When the scene unloads, Systems registered under that key are unregistered and destroyed. Retrieve them through the corresponding scene entry point:

```csharp
ScenesFramework scene = ScenesFramework.Current;
PlayerSystem sceneSystem = scene.GetSystem<PlayerSystem>();
```

`ScenesFramework.Current` is a convenience reference to the current scene entry point. When multiple scenes are loaded simultaneously, retain and use the appropriate `ScenesFramework` instance.

#### Model registration

Types with `[RegisterModel]` are created automatically when their owner starts. `GetModel` them; do not call `CreateModel`:

```csharp
[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel { }

PlayerModel globalModel = MainFrameWork.GetModel<PlayerModel>();

[RegisterModel(FrameworkType.Scene, "BattleRoom")]
public sealed class BattleModel : PMR_BaseModel { }

ScenesFramework scene = ScenesFramework.Current;
BattleModel sceneModel = scene.GetModel<BattleModel>();
```

Use `CreateModel<T>()` only for types without the attribute. `CreateModel` fails when the owner already has that Model.

If you already have a Model instance, you can also register it explicitly:

```csharp
PMR_Framework.RegisterModel(FrameworkType.Main, model);
PMR_Framework.RegisterModel(FrameworkType.Scene, "BattleRoom", sceneModel);
```

The same Model type can have one global instance and multiple scene instances at the same time. These instances are independent.

### Call from Unity scripts

Retrieve and call a global System from another script:

```csharp
PlayerSystem player = MainFrameWork.GetSystem<PlayerSystem>();
player.AddCoins(100);
```

## 4. Event Notifications (Optional)

Events only carry notifications; data still belongs in Models. Organize events by feature in static classes:

```csharp
using PMR;

public static class PlayerEvents
{
    public static readonly PMR_Event<int> CoinsChanged = new PMR_Event<int>();
}

PlayerEvents.CoinsChanged.Register(OnCoinsChanged);
PlayerEvents.CoinsChanged.Invoke(100);
PlayerEvents.CoinsChanged.UnRegister(OnCoinsChanged);
```

Listeners that are not Unity objects must unsubscribe when their own lifecycle ends. Systems can do this in `OnDisposeSystem`.

## 5. Update Order

Implement these interfaces only for logic that needs framework-controlled update ordering:

| Interface | Method | Purpose |
| --- | --- | --- |
| `IUpdateSystem` | `OnSystemUpdate()` | Regular frame updates |
| `ILateUpdateSystem` | `OnSystemLateUpdate()` | LateUpdate phase |
| `IFixedUpdateSystem` | `OnSystemFixedUpdate()` | Physics frame updates |

Lower `Priority` values execute first. Systems with the same Priority execute in registration order. Systems that do not need per-frame execution do not need these interfaces.

## 6. Common APIs

### Ownership boundaries and explicit lazy initialization

Global and Scene are separate ownership domains. Default `MainFrameWork` APIs address Global objects only; APIs on a specific `ScenesFramework` instance address only that scene's objects. Scene queries never fall back to Global or search other scenes. The same type can have independent instances in different domains.

- `GetSystem`, `GetModel`, `TryGetSystem`, and `TryGetModel` only query when no bool is passed; they do not initialize instances.
- Only the overload with explicit `initializeIfNeeded: true` initializes an existing matched instance. Passing `false` is equivalent to omitting the parameter.
- `HasSystem` and `HasModel` always check registration only, without initialization.
- The bool does not create missing objects, start the framework, change ownership, or initialize same-type objects in other domains. A missing result returns `null` from `Get` and `false` from `TryGet`.
- Explicit lifecycle initialization during startup, scene entry, and `CreateModel` is unchanged. This switch only controls initialization during lookup.

```csharp
MainFrameWork.GetSystem<PlayerSystem>();
MainFrameWork.GetSystem<PlayerSystem>(initializeIfNeeded: true);
MainFrameWork.TryGetModel(out PlayerModel globalModel, initializeIfNeeded: true);

ScenesFramework scene = ScenesFramework.Current;
scene.GetSystem<PlayerSystem>(initializeIfNeeded: true);
scene.TryGetModel(out PlayerModel sceneModel, initializeIfNeeded: true);
```

With multiple loaded scenes, retain the corresponding `ScenesFramework` instance rather than inferring ownership from `Current`. Lower-level scope overloads require an explicit scene key; single-object Scene queries without a key never match an arbitrary scene.

### Global Systems

```csharp
MainFrameWork.GetSystem<PlayerSystem>();
MainFrameWork.TryGetSystem(out PlayerSystem player);
MainFrameWork.HasSystem<PlayerSystem>();
```

Query scene Systems through their scene entry point:

```csharp
ScenesFramework scene = ScenesFramework.Current;
scene.GetSystem<PlayerSystem>();
scene.TryGetSystem(out PlayerSystem player);
scene.HasSystem<PlayerSystem>();
```

### Models

```csharp
MainFrameWork.GetModel<PlayerModel>();
MainFrameWork.TryGetModel(out PlayerModel player);
MainFrameWork.HasModel<PlayerModel>();
MainFrameWork.DestroyModel<PlayerModel>();
```

Types registered with `[RegisterModel]` are retrieved with `GetModel`. `CreateModel<T>()` is only for types without the attribute; `GetModel` queries an existing instance. Models must inherit from `PMR_BaseModel`.

Scene Models use the same APIs:

```csharp
ScenesFramework scene = ScenesFramework.Current;
scene.GetModel<PlayerModel>();
scene.TryGetModel(out PlayerModel player);
scene.HasModel<PlayerModel>();
scene.DestroyModel<PlayerModel>();
```

### Commands

Command APIs live in the `PMR_Command` namespace:

- Derive business Commands from `BaseCommand` (or `PMR_BaseCommand`) and keep a public parameterless constructor.
- Tag the Command class with `[RegisterCommand(typeof(HostSystem))]`.
- When the host System is created, the framework `new`s the Command and attaches it to that System.
- Call `ExecuteCommand<T>()` on the host System to execute, and `UndoCommand<T>()` to undo.

```csharp
using PMR;
using PMR_Command;
using PMR_Model;

[RegisterCommand(typeof(PlayerSystem))]
public sealed class AddCoinsCommand : BaseCommand
{
    public override void Execute()
    {
        PlayerModel player = MainFrameWork.GetModel<PlayerModel>();
        if (player != null)
            player.Coins += 100;
    }

    public override void Undo()
    {
        PlayerModel player = MainFrameWork.GetModel<PlayerModel>();
        if (player != null)
            player.Coins -= 100;
    }
}
```

```csharp
public sealed class PlayerSystem : PMR_BaseSystem
{
    public void GrantCoins()
    {
        ExecuteCommand<AddCoinsCommand>();
    }
}
```

Each System hosts one instance per concrete Command type. Lookup and execution go through the System that hosts the Command.

### Mailboxes

Mailboxes hold items in delivery order and take them back in that same order. Own the instance on a System or any other caller; they do not register with `MainFrameWork`.

Four mailbox types:

| Type | Use |
| --- | --- |
| `PMR_Mailbox<T>` | FIFO queue mailbox, optional capacity |
| `PMR_SingleSlotMailbox<T>` | Single-slot mailbox, holds one item |
| `PMR_ConcurrentMailbox<T>` | Thread-safe FIFO backed by `ConcurrentQueue<T>` |
| `PMR_PooledMailbox` | Pooled mailbox that rents an inner FIFO mailbox per type |
| `PMR_ShareBox` | Share box keyed by type plus id |

#### FIFO mailbox

```csharp
var box = new PMR_Mailbox<int>();
box.Post(1);
box.Post(2);

if (box.TryPeek(out int next))
{
    // next == 1, still in the mailbox
}

while (box.TryReceive(out int item))
{
    // yields 1, then 2
}
```

Pass a capacity to cap length; `0` means unbounded:

```csharp
var box = new PMR_Mailbox<int>(2);
box.Post(1);
box.Post(2);
box.TryPost(3); // false, mailbox stays unchanged
box.Post(3);    // drops the oldest value 1, then stores 3
```

`Drain` takes every remaining item at once:

```csharp
using System.Collections.Generic;

var items = new List<int>();
box.Drain(items);
```

#### Single-slot mailbox

The slot holds one item. `Post` overwrites an occupied slot. `TryPost` fails when the slot is already occupied.

```csharp
var slot = new PMR_SingleSlotMailbox<string>();
slot.Post("a");
slot.TryPost("b"); // false
slot.Post("c");    // slot now holds "c"

slot.TryPeek(out string seen);    // seen == "c", still in the slot
slot.TryReceive(out string got);  // got == "c", slot is empty
```

#### Thread-safe mailbox

Use `PMR_ConcurrentMailbox<T>` when several threads post at the same time:

```csharp
var inbox = new PMR_ConcurrentMailbox<int>();
inbox.Post(1);

if (inbox.TryReceive(out int item))
{
    // handle item
}
```

The API matches the FIFO mailbox: `Post`, `TryPost`, `TryReceive`, `TryPeek`, `Drain`, `Clear`. There is no capacity cap; `TryPost` always stores the item.

#### Pooled mailbox

One hub rents an inner FIFO mailbox per type. The first `Put<T>` takes a `PMR_Mailbox<T>` from `PMR_ObjectPool`. When that type is empty, the inner mailbox returns to the pool and later queries are empty.

```csharp
var box = new PMR_PooledMailbox();

box.Put("hello");
box.Put("world");
box.Put(3);

string text = box.Get<string>();  // "hello", leaves it in place
text = box.Take<string>();        // "hello"
text = box.Take<string>();        // "world"
text = box.Take<string>();        // null, the string mailbox has been returned

box.TryTake(out int n);           // n == 3
box.Has<string>();                // false
box.Count<int>();                 // 0
```

For reference types, empty `Get<T>()` / `Take<T>()` return `null`. Value types use `TryGet` / `TryTake`. `Clear()` returns every inner mailbox to the pool.

Own it on a System and drain it each tick:

```csharp
public sealed class CombatSystem : PMR_BaseSystem, IUpdateSystem
{
    private readonly PMR_PooledMailbox inbox = new PMR_PooledMailbox();

    public void ReportHit(string targetId)
    {
        inbox.Put(targetId);
    }

    public void OnSystemUpdate()
    {
        while (inbox.TryTake(out string targetId))
            HandleHit(targetId);
    }

    private void HandleHit(string targetId) { }
}
```

#### Share box

Use `PMR_ShareBox` when you need the exact item back by id. The first `Put<T>(id, item)` rents an inner dictionary for that type. After every id of that type is taken, the dictionary returns to the pool and later id queries are empty. Putting the same id again overwrites the stored item.

```csharp
var box = new PMR_ShareBox();
box.Put("player", playerObject);
box.Put("hud", hudObject);

GameObject player = box.Get<GameObject>("player"); // still in the box
player = box.Take<GameObject>("player");           // removes it
player = box.Take<GameObject>("player");           // null

box.Has<GameObject>("hud");                        // true
box.Count<GameObject>();                           // 1
```

For reference types, a missing id makes `Get<T>(id)` / `Take<T>(id)` return `null`. Value types use `TryGet` / `TryTake`.

## 7. Editor Tools

Menu paths below retain their actual labels in the Unity Editor.

### Package Manager

Open:

`PMR_Framework > 模块 > 包管理器`

The Package Manager lets you browse and maintain PMR module packages, grouped by source:

- Official modules
- Local modules (official or owned)
- My modules (modules already imported or created in the project)

The toolbar and context menus provide these operations:

- **Import from disk**: Select a module directory or a directory containing multiple modules. Modules are copied into `Assets/pmr_-framework/Modules/`.
- **Import from Git**: Enter a Git URL or a `git clone` command. Unity-style `?path=` subdirectories and `#revision` suffixes are supported.
- **Import bundle**: Import the Git modules listed in a bundle JSON under `Config/Bundles` in one step. Dependencies declared in the bundle are installed first.
- **Sync**: Rescan module JSON files in the project and refresh the list.
- **Check for updates**: Check remote module versions. Git modules also support pulling and updating.
- **Delete local module**: Available for locally owned modules, not official modules. Deletion requires confirmation; if other modules depend on it, the confirmation also lists affected modules.

The details pane has Overview, Dependencies, Package Info, and Actions sections. Each list row displays dependency status; filters let you show All, Installed, Installable, or Problematic modules.

#### Module dependencies

Modules can declare dependencies in their JSON:

```json
"dependencies": [
  { "id": "PMR.SaveFileSystem", "version": "0.1.0", "optional": true }
]
```

- `id`: The dependency's module ID or registration ID.
- `version`: The **minimum** required version. Leave empty to accept any installed version.
- `optional`: When `true`, a missing dependency produces a warning but does not block installation.

The Package Manager resolves transitive dependencies, flags missing modules, version mismatches, and dependency cycles, and lists each dependency's status in the details pane. After selecting a module:

- **Install with dependencies**: Install dependencies in dependency order, then install the selected module.
- **Install missing dependencies only**: Install only the dependencies currently missing for that module.

Dependencies are editor-side package-management metadata. They do not change how runtime Systems are registered or enabled.

The Package Manager primarily discovers, imports, and maintains modules. Detailed module configuration stays in JSON files inside each module directory. Select a module and use the Locate button to find its file.

### Module Editor

Open:

`PMR_Framework > 模块 > 模块编辑器`

This window edits module-related JSON in three tabs:

- **Module configuration**: Lists direct workspaces under `Modules/` and recursively scans each workspace and its subfolders for module JSON. Edit display names, versions, framework versions, Git URLs, descriptions, and dependencies (module ID, minimum version, and optional status). IDs and code types remain read-only. You can also select a workspace or module JSON in the Project window and choose `Assets > PMR > 编辑模块配置`.
- **Official modules**: Edits existing official registries under `Config/Official/`. Add or modify modules and their dependencies in the table; creating registry files is not supported.
- **Module bundles**: Edits bundle JSON under `Config/Bundles/`. Each bundle has a name and a list of module names, Git URLs, and optional dependency IDs. After saving, import it directly from the Module Editor or Package Manager.

### Create a module package

Open:

`PMR_Framework > 模块 > 创建器`

Enter the module name, version, and description. The module ID, registration ID, display name, assembly name, and script names are aligned automatically with the module name. The framework version is filled with the current framework version; none of these fields need separate input. Click Generate Module Skeleton to create a workspace under `Assets/pmr_-framework/Modules/`:

```text
Assets/pmr_-framework/Modules/PMR_Inventory/
├─ Editor/PMR_InventoryModule.cs
├─ Editor/PMR_InventoryModuleEditor.cs
├─ PMR.InventoryModule.json
└─ README.md
```

The generated files are:

- `PMR.InventoryModule.json`: Metadata and dependencies used by the Package Manager.
- `PMR_InventoryModule.cs`: A starting point for the module metadata script.
- `PMR_InventoryModuleEditor.cs`: An editor-window entry point you can extend.
- `README.md`: Documentation for the module itself.

The creator generates an owned module by default. Open the Package Manager afterward to find it under My Modules.

### Create a module from the context menu

In Unity's Project window, select `Modules` or one of its direct child folders, then choose:

`Assets > PMR > 创建PMR模块`

Right-clicking `Modules/` opens the creator and generates a workspace directly beneath it. Right-clicking a direct child folder adds the same skeleton to that folder: JSON, module script, editor window, and README. Display names, assembly names, and script names follow the module name derived from the folder, and the framework version is filled automatically. Other contents of the folder remain unchanged. The Module Editor opens when generation finishes.

## 8. FAQ

**Cannot retrieve a System?**

Make sure the scene contains a `MainFrameWork`, your script inherits from `PMR_BaseSystem`, and you use the correct entry point. Use `MainFrameWork.GetSystem<T>()` for global Systems and `ScenesFramework.Current.GetSystem<T>()` for scene Systems.

**Model creation fails?**

Make sure the type inherits from `PMR_BaseModel` and has a public parameterless constructor. `GetModel` only queries existing instances.

**Data remains after a scene unloads?**

Make sure the scene contains a `ScenesFramework`. Global Models and global Systems intentionally persist across scenes.

## Directory Overview

- `Base/`: Framework base types only, grouped into `Systems/`, `Models/`, `Commands/`, `Events/`, and `Singletons/`.
- `Core/`: Framework entry points, scene management, registration, and lifecycle; ownership enums and registration information live in `Core/Registry/`.
- `Interfaces/`: Core System, Model, Command, and update lifecycle contracts.
- `Utilities/`: General-purpose tools, grouped into `Pooling/`, `Collections/`, `Math/`, and `Diagnostics/`.
- `Modules/pmr_-room-net/Runtime/`: Networking capabilities. `Serialization/` owns binary readers/writers and network codecs; `Sync/` owns RPC, SyncVar, sync-collection and spawn-point contracts; `Transport/` owns transport types.
- `Modules/pmr_-ui/Runtime/UISorting/`: UI sorting and `PMR_PanelLayer`, no longer part of core Base.
- `Modules/pmr_-storage/Runtime/Contracts/`: Storage backend enums and interfaces, owned by the Storage module; its System and backend implementations live in the same module’s `Runtime/` directory.
- `Editor/`: Unity editor tools.

Module-specific protocols, enums, and helpers belong to their module. Core must not depend on networking, UI, or storage implementations. Network serialization resets through the generic `PMR_RuntimeRegistry.Resetting` event and Unity subsystem registration, not a direct core call.

This reorganization preserves type names, namespaces, and existing `.meta` GUIDs without changing asmdef boundaries; folder ownership and assembly isolation are separate concerns. RoomNet and UI are separate Git workspaces, so their relocated files must be included when publishing those modules.

## License

See [LICENSE](LICENSE).
