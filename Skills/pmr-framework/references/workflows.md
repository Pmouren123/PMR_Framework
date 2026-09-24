# PMR Development Workflows

## Add a Model

Use a serializable pure C# class when the state needs PMR lifecycle management:

```csharp
using PMR_Model;

[System.Serializable]
public sealed class PlayerProgressModel : PMR_BaseModel
{
    public int Level;

    protected override void OnInitModel() { }
    protected override void OnDisposeModel() { }
}
```

Create a Global instance through `MainFrameWork.CreateModel<PlayerProgressModel>()`, or query an existing one through `GetModel`/`TryGetModel`. Create Scene state through the owning `ScenesFramework.CreateModel<T>()`; never use direct construction as a managed instance. Destroy explicitly through the same owner when its lifetime should end early, otherwise Scene exit or MainFrameWork shutdown performs cleanup. Prefer public serializable fields or confirm the chosen backend's property support. Keep Unity scene objects and transient subscriptions outside the Model.

`CreateModel<T>` constructs the Model directly, so no Bootstrap registration is required. The Model must have a public parameterless constructor (the compiler-generated constructor is sufficient for a normal class). The Framework registers, initializes, owns, and later disposes the created instance. `OnInitModel` may query other Models; if that lookup re-enters a Model already initializing, the manager returns the in-progress instance and logs a circular-initialization warning. Create both Models first, then wire cross-references after `CreateModel` returns.

For persistence convenience, wrap the Model with `new ModelStorageSkill(model)`. The skill implements `IModelSkill` and exposes `Save`/`Load` methods without changing the Model inheritance chain. The Storage System remains responsible for providers and serialization; use an explicit copy/migration step in the Model or storage workflow when the schema needs one.

Before changing persistence, inspect `PMR_StorageSystem.LoadModel` and the selected provider. Base-class fields, polymorphism, dictionaries, Unity objects, and schema evolution need explicit verification.

## Add a System

```csharp
using PMR;

public sealed class CombatSystem : PMR_BaseSystem, IUpdateSystem
{
    private PlayerProgressModel model;

    protected override void OnInitSystem()
    {
        if (!MainFrameWork.TryGetModel(out model))
            model = MainFrameWork.CreateModel<PlayerProgressModel>();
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

- Scene System: place the component in a scene with a `ScenesFramework`, set its `FrameworkKey`, and call `PMR_Framework.RegisterSystem(FrameworkType.Scene, key, system)` explicitly.
- Global placed System: place the component under `MainFrameWork` and call `PMR_Framework.RegisterSystem(FrameworkType.Main, system)` explicitly.
- Attribute shorthand: add `[RegisterSystem(FrameworkType.Main)]` or `[RegisterSystem(FrameworkType.Scene, "key")]` to a `PMR_BaseSystem` class.
- Model owner metadata: add `[RegisterModel(FrameworkType.Main)]` or `[RegisterModel(FrameworkType.Scene, "key")]`; use `RegisterModel` for an existing instance.
- Persistent custom System: register it with `PMR_RuntimeRegistry.RegisterSystem<CombatSystem>()` from a Bootstrap component before the first MainFrameWork `Awake`. Pre-place and configure it instead when it needs serialized references or non-default values.
- Optional module System: keep its `BeforeSceneLoad` registration beside the module runtime source. Module JSON is editor package metadata and does not gate initialization.

Always unregister static/non-Unity subscriptions in `OnDisposeSystem`.

## Add a Command

Use a command for a caller-owned operation that should be executed directly rather than registered as a framework System or Model:

```csharp
using PMR_Command;

public sealed class AddCoinsCommand : BaseCommand
{
    private readonly PlayerModel player;
    private readonly int amount;

    public AddCoinsCommand(PlayerModel player, int amount)
    {
        this.player = player;
        this.amount = amount;
    }

    public override void Execute()
    {
        player.Coins += amount;
    }

    public override void Undo()
    {
        player.Coins -= amount;
    }
}

var command = new AddCoinsCommand(player, 100);
command.Execute();
command.Undo();
```

`BaseCommand` and its `PMR_BaseCommand` alias are pure C# types. Do not add command registration or `MainFrameWork.CreateCommand` APIs; command lifetime belongs to the code that creates it.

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

