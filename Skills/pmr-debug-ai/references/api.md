# PMR Debug AI API

Source: `Editor/Diagnostics/PMR_DebugAI.cs`. Collector: `Editor/Diagnostics/PMR_DebugInspector.cs`.

Call the public static method from the Unity Editor:

```csharp
string responseJson = PMR_DebugAI.Execute(requestJson);
```

From MCP `execute_code`, return the JSON string:

```csharp
return PMR.Editor.PMR_DebugAI.Execute("{\"action\":\"status\",\"pretty\":true}");
```

The protocol is `com.pmr.framework.debug-ai` version `1.0.0`. The `protocol` request field is optional, but a supplied value must match.

## Operations

| Action | Required fields | Behavior |
| --- | --- | --- |
| `status` | none | Play Mode, framework readiness, live System/Model counts, scene keys, supported actions |
| `snapshot` | optional `scope`, `scene`, `query`, `includeState`, `registeredOnly`, `limit` | Systems, events, and Models in one response |
| `list_systems` | optional filters | Declared `PMR_BaseSystem` types plus live registrations |
| `get_system` | `id` | One System, including serialized/public fields |
| `list_events` | optional `scope`, `scene`, `query`, `includeState`, `limit` | Managed center events and legacy static fields in unfiltered queries |
| `get_event` | `id` | One event, including subscribers |
| `list_models` | optional filters | Declared `PMR_BaseModel` types plus live instances |
| `get_model` | `id` | One existing live Model, including fields, public readable properties, and data-store entries |

Set `pretty:true` for indented responses. `scope` is `all` (default), `global`, or `scene`. `scope` and `scene` apply to Systems, Models and managed PMR_EventCenter events, including within `snapshot`. Legacy static events appear only when scope is all and no scene filter is supplied. `limit` defaults to 200 and is capped at 1000. `registeredOnly` hides declared types that have no live instance.

`id` matches type name, full name, event `center.field`, or the scoped id (`FullName@Global` or `FullName@Scene/Key`). `get_*` always includes state. `get_model` does not return type definitions or create/initialize a Model; an uninstantiated or destroyed Model returns `not_found`. Model queries select by identity, filters, and limit before reading values, so unrelated instances are not inspected.

Every response contains `protocol`, `protocolVersion`, `action`, `ok`, `code`, and `message`. Runtime summaries include `isPlaying`, `frameworkInitialized`, `systemCount`, `uniqueModelCount`, and `sceneKeys`.

System and Model records include panel `alias` and ordered folder-path `tags`, read from the separate `SystemAlias/SystemTag` and `ModelAlias/ModelTag` attributes. Text queries match both; exact get requests may use an unambiguous alias, while scoped ids remain the stable runtime identities.

Important response codes:

| Code | Meaning |
| --- | --- |
| `ok` | The read completed |
| `not_found` | No record matched the exact id |
| `ambiguous` | More than one exact identity matched; use a returned scoped `id` |
| `invalid_scope` | `scope` was not `all`, `global`, or `scene` |
| `id_required` | A get action omitted `id` |

System records include registration scope, priority, initialized/present flags, tick interfaces, hosted Command type names (`commandCount` / `commands`), and optional fields. `instanceId` is a string: Unity 6.3+ uses `EntityId` text, older Unity uses decimal InstanceID. Event records include subscriber/invoke counts and optional subscriber rows (method, target, remaining invocations), plus `scope` and `sceneName` for managed events. Their IDs include `global:` or `scene:<FrameworkKey>:` before `CenterFullName.EventName`; legacy records have empty ownership metadata. Model records include owner scope, initialized/present flags, `dataCount`, optional `fields`, public readable non-indexed `properties`, and data-store entries in `data`. A failing property getter produces an exception marker for that property without aborting the read. Summary lists omit these values unless `includeState:true`.

The Model Panel lists instantiated Models by owner, then shows their valid Slot Positions. It does not reflect or edit ordinary Model fields, properties or Data Store values. While focused in Play Mode, it refreshes only the selected Slot's `ReadData()` output every 0.5 seconds; nested objects and collections are read lazily when expanded. Its data view is read-only. The panel's fill action calls the owning Model's `FillSlot` outside GUI drawing and does not create CLI Undo history. See [Slot contracts](../../../Base/Models/Slots.md).

The read-only `PMR_DebugAI` bridge retains its separate Model field/property/Data snapshot contract. It has no dedicated Slot action and does not automatically call `ReadData()` for every Position. A business property that accesses Slot data is evaluated through that property's getter as usual; formatted diagnostic values are not detached Undo snapshots.

## Examples

Check whether the framework is live:

```json
{"action":"status","pretty":true}
```

List live global Systems:

```json
{"action":"list_systems","scope":"global","registeredOnly":true}
```

Read one Model, including fields and data-store values:

```json
{"action":"get_model","id":"PlayerProgressModel"}
```

Inspect one event and its subscribers:

```json
{"action":"get_event","id":"CombatEvents.Changed"}
```

Event state also includes bounded `callers` rows: `methodName`, `sourceFile`, `sourceLine`, `invokeCount`, `lastInvocationUtc`. These are observed call sites captured in the Editor while PMR_EventStats.CaptureCallers and Enabled were true. Recording defaults off and includes only events owned by currently registered centers. Debug queries do not enable capture; absent history is not proof an event was never invoked. No caller instances are retained. Clear/owner cleanup removes history. Custom IPMR_Event types may implement IPMR_EventCallerDiagnostics; without it callers remains empty.

Event diagnostic interfaces, subscriber snapshots and counters in runtime sources are UNITY_EDITOR-only (or enabled by the independent PMR_EVENT_DIAGNOSTICS test symbol). The event window additionally exposes compiled code relationships in Edit Mode; these are not captured call history or live subscriber objects.
