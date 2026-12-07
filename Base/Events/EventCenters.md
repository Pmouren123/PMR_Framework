# PMR Event Centers

`PMR_Event` / `PMR_Event<T>` remain standalone listener containers. `PMR_EventCenter` groups named event instances and gives them one framework owner. Use instance events for managed centers; persistent game state still belongs in Models.

```csharp
using PMR;

[RegisterEventCenter(FrameworkType.Scene)]
public sealed class BattleEvents : PMR_EventCenter
{
    public const string DamageApplied = "damage-applied";
    public const string BattleEnded = "battle-ended";

    public BattleEvents()
    {
        CreateEvent<int>(DamageApplied);
        CreateEvent(BattleEnded);
    }
}
```

- `[RegisterEventCenter]` or `(FrameworkType.Main)` creates one Global instance before Global Models and Systems initialize.
- `(FrameworkType.Scene)` creates one instance in every entered ScenesFramework. An optional second argument restricts creation to a trimmed FrameworkKey, e.g. `(FrameworkType.Scene, "Battle")`.
- Concrete registered types need an accessible type and a public parameterless constructor. The bundled registration generator emits factories for Player builds; Editor/Mono also supports reflection discovery.
- Register factory declarations before startup with `PMR_RuntimeRegistry.RegisterEventCenter<BattleEvents>(PMR_RegistrationScope.Scene)` when attributes are unsuitable. Declarations do not construct instances and do not retroactively populate owners that have already entered.

```csharp
// Explicit owner selection. sceneFramework is a chosen ScenesFramework reference.
var events = sceneFramework.GetEventCenter<BattleEvents>();
events.Register<int>(BattleEvents.DamageApplied, OnDamage);
events.Invoke(BattleEvents.DamageApplied, 10);
events.UnRegister<int>(BattleEvents.DamageApplied, OnDamage);

// For a center declared Global:
var global = MainFrameWork.GetEventCenter<ApplicationEvents>();
```

The center publicly exposes HasEvent(name), HasEvent<T>(name), Register(name, UnityAction) / Register<T>(name, UnityAction<T>), finite-count Register overloads, UnRegister overloads, and Invoke(name) / Invoke<T>(name, value). Callers need not access event instances. Register/Invoke require a bound, unreleased center: missing event keys throw KeyNotFoundException, payload mismatch/unbound access throws InvalidOperationException and released access throws ObjectDisposedException. Late UnRegister after center release is a safe no-op. Custom OwnEvent types participate in cleanup; generic facade dispatch requires PMR_Event/PMR_Event<T>-compatible instances, otherwise expose a domain-specific center method.

Both framework facades expose `GetEventCenter<T>`, `TryGetEventCenter<T>`, `HasEventCenter<T>`, `CreateEventCenter<T>`, `TryCreateEventCenter<T>`, `RegisterEventCenter(instance)` and `DestroyEventCenter<T>`. Get/TryGet/Has query the exact concrete type in that owner only: no creation, initialization, active-scene selection or owner fallback. An unavailable owner returns null/false. Creation requires an available owner and an untagged type, and returns null for duplicates. Instance registration returns false for duplicates, incompatible declarations, already-bound or released instances. There is no pending instance-registration queue; use declarations for startup registration.

Use `CreateEvent` in the center constructor so every event is listed in `Events`, appears in diagnostics and is cleared on exit. `OwnEvent` supports custom `IPMR_Event` types and transfers cleanup ownership; do not share an event instance across centers. Events constructed separately with `new PMR_Event()` remain unmanaged. Event definitions are fixed once the center is registered.

Scene exit clears its centers after Scene Systems and Models dispose. Global shutdown clears remaining Scene owners, then Global Systems/Models, then Global centers. Cleanup continues across failures. Existing subscribers are removed, invocation counts reset, and `IsRegistered` becomes false. A released center cannot be registered again. Scene re-entry creates fresh declared centers; manually created centers must be created again. Unregister listeners explicitly when a shorter-lived subscriber exits, especially when it listens to a Global center. Clear during dispatch skips removed callbacks; finite invocation counts are consumed before invoking listeners, including recursive calls.

The Event statistics window groups live centers by `global` or `scene:<FrameworkKey>`. Refresh after creating/destroying centers. Debug AI `list_events` / `get_event` / `snapshot` support `scope` and `scene` filters for managed events. IDs include the owner, e.g. `scene:Battle:Game.BattleEvents.DamageApplied`. Legacy static events remain available in unfiltered queries with empty ownership metadata. The existing static `PMR_FrameworkEventCenter` remains the framework lifecycle notification hub.

Tests: [Events harness](../../Tests~/Events/README.md).

## Caller and subscriber diagnostics

The existing `PMR_Framework > Debug > 事件统计` window groups registered centers by owner, then center and event. Unregistered centers, static events and standalone System events are excluded. Edit Mode shows compiled-code Invoke callers and Register callbacks/registration methods without constructing centers or executing getters. The background code index finds named CreateEvent/OwnEvent definitions (even without event fields) and handles center Register/Invoke APIs, fields, properties, local aliases and delegate bindings; reflection, dynamic calls and cross-method parameters may remain unresolved. Code relationships are shared by all instances of a center type and do not imply a live subscription.

Recording defaults off. Only clicking Record enables PMR_EventStats.Enabled and CaptureCallers; Stop or window close stops both. Only events owned by a center currently bound to a framework record counts and observed call sites. Bind enables eligibility, Release disables it and clears history. Standalone/unowned events never record, including fields constructed with `new` inside registered centers. Stop preserves history and resume accumulates; Clear/owner release clears it. Keep at most 64 most recently used sites per event, retaining method/type and optional file/line rather than caller objects.

Live subscriber details remain readable regardless of recording. Code location selects and pings the MonoScript in Project, with a script path and approximate method-definition line in the panel; it does not open an IDE. The panel never invokes events or clears subscriptions.

The panel/code index compile in Editor only. Runtime-source diagnostic interfaces, subscriber snapshots, invocation counters and caller tracking are guarded by `UNITY_EDITOR`; ordinary Player code contains no such fields, APIs, stack capture or forced NoInlining. `PMR_EVENT_DIAGNOSTICS` is a test-harness-only alternative symbol. `IPMR_Event` retains only SubscriberCount and Clear in ordinary Player builds. Debug AI includes captured callers with includeState:true, but querying does not start recording.
