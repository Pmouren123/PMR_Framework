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
| `list_events` | optional filters | Static `PMR_Event` / `PMR_Event<T>` fields |
| `get_event` | `id` | One event, including subscribers |
| `list_models` | optional filters | Declared `PMR_BaseModel` types plus live instances |
| `get_model` | `id` | One existing live Model, including fields, public readable properties, and data-store entries |

Set `pretty:true` for indented responses. `scope` is `all` (default), `global`, or `scene`. `limit` defaults to 200 and is capped at 1000. `registeredOnly` hides declared types that have no live instance.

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

System records include registration scope, priority, initialized/present flags, tick interfaces, hosted Command type names (`commandCount` / `commands`), and optional fields. `instanceId` is a string: Unity 6.3+ uses `EntityId` text, older Unity uses decimal InstanceID. Event records include subscriber/invoke counts and optional subscriber rows. Model records include owner scope, initialized/present flags, `dataCount`, optional `fields`, public readable non-indexed `properties`, and data-store entries in `data`. A failing property getter produces an exception marker for that property without aborting the read. Summary lists omit these values unless `includeState:true`.

The Model Panel lists instantiated Models by owner in a searchable tree. Its detail rows contain only type, name and value. It refreshes the selected Model's visible values every 0.5 seconds while focused in Play Mode; tree building never loads Model details. Lists, dictionaries and class objects start collapsed: their getters and contents are read only after expansion, including nested containers. The panel uses lazy live value nodes rather than the bridge's formatted state snapshots.

Writable scalar members, list elements, dictionary values and Data Store values can be edited in the panel. Class and collection references cannot be replaced, but their writable nested data can be changed; getter-only members remain read-only while mutable data inside a referenced object can still be edited. Writes affect live runtime data only. This editing surface is separate from the read-only `PMR_DebugAI` bridge.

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
