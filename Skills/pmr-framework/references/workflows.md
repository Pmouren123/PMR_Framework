# PMR Development Workflows

## Add a Model

Use a serializable pure C# class when the state needs PMR lifecycle or persistence:

```csharp
using PMR_Model;

[System.Serializable]
public sealed class PlayerProgressModel : PMR_BaseModel
{
    public int Level;

    protected override void OnInitModel() { }
    protected override void OnDisposeModel() { }
    protected override void OnLoadComplete() { }
}
```

Acquire it through `PMR_Framework.GetOrCreateModel<PlayerProgressModel>()`. Prefer public serializable fields or confirm the chosen backend's property support. Keep Unity scene objects and transient subscriptions outside the Model.

Before changing persistence, inspect `PMR_BaseModel.CopyFieldsFrom` and the selected provider. Base-class fields, polymorphism, dictionaries, Unity objects, and schema evolution need explicit verification.

## Add a System

```csharp
using PMR;

public sealed class CombatSystem : PMR_BaseSystem, IUpdateSystem
{
    private PlayerProgressModel model;

    protected override void OnInitSystem()
    {
        model = PMR_Framework.GetOrCreateModel<PlayerProgressModel>();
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

- Scene System: place the component in a scene; it registers in `Awake` and is discovered during framework initialization.
- Persistent custom System: create and parent it from an existing project bootstrap, then initialize it, or extend PMR configuration only when it is a reusable optional framework module.
- Built-in optional System: add a Setting flag, editor UI support, auto-creation, disposal behavior, and documentation together.

Always unregister static/non-Unity subscriptions in `OnDisposeSystem`.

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

First determine which UI manager the project actually uses.

For `PMR_UIKitMgr`:

1. Derive the prefab controller from `PMR_BasePanel` and ensure it has a `CanvasGroup`.
2. Give the panel a stable ID and set its `PMR_PanelLayer` and modal behavior.
3. Register the prefab in the `PMR_Panel` database referenced by `PMR_Setting.inventory`.
4. Open through `PMR_UIKitMgr.OpenPanel(id, userData, animate)` and close through the manager so stacks, masks, and pooling remain consistent.
5. Treat `OnInit` as once per instantiated object, `OnOpen`/`OnShow` as repeatable, `OnHide`/`OnClose` as repeatable, and `OnPoolReuse` as state reset.

For `PMR_UIMgr`, inspect `Tools/PMR_UI/Runtime/PMR_UIMgr.cs` and existing consumers; do not mix panel ownership between the two managers.

## Add Persistence

- Enable storage in `PMR_Setting` and acquire `PMR_StorageMgr` from the framework.
- Choose `Json`, `Binary`, or `PlayerPrefs` per data shape and migration needs.
- Use stable keys. Changing a Model class name changes the default `StorageKey`; override it before shipping if the type may be renamed.
- Use `SetProvider` for a custom `IPMR_StorageProvider` rather than branching the manager at every call site.
- Test missing data, corrupt data, overwrite, delete, and round-trip behavior.

## Change Core Behavior

Before editing a manager or lifecycle base:

1. Search framework and game consumers for the affected API or type.
2. Trace initialization, lookup, disposal, scene reload, and disabled-setting paths.
3. Preserve subtype lookup and cache invalidation behavior unless the change explicitly replaces it.
4. Check duplicate registration and repeated initialization/disposal.
5. Compile both `PMRFramework` and consuming assemblies; then exercise at least one real project flow.

## Assembly Placement

- `PMRFramework.asmdef`: reusable runtime code, no `UnityEditor` dependency.
- `Editor/PMRFrameworkEditor.asmdef`: core editor tooling.
- Tool-specific editor assemblies, such as Excel and UI editor tooling, remain under their tool's `Editor` folder.
- Consuming runtime code adds `PMRFramework` to its `.asmdef` references. Consuming editor code also references the relevant runtime assembly.

