# PMR UI AI API

Source: `Modules/pmr_-ui/Editor/PMR_UIAI.cs`.

Call the public static method:

```csharp
string responseJson = PMR_UIAI.Execute(requestJson);
```

## Operations

| Operation | Required fields | Result |
| --- | --- | --- |
| `status` | none | Database path, readiness, validation issues |
| `list` | none | Full `panels` array |
| `get` | `panelId` | One `panel` |
| `validate` | none | Missing Prefabs, empty IDs, duplicate IDs |
| `upsert` | `panelId`; `prefabPath` for new entries | Created or updated `panel` |
| `unregister` | `panelId` | Removes registry entry only |

Optional `upsert` fields are `panelName`, `prefabPath`, `layer`, `keepInstanceOnHide`, `isModal`, `stretchToFit`, and `siblingIndex`. Boolean and integer values are strings so omitted fields remain distinguishable from explicit false or zero. Valid layers are `Normal`, `Popup`, and `TopMost`.

## Examples

```json
{"operation":"list"}
```

```json
{"operation":"get","panelId":"SettingsPanel"}
```

```json
{
  "operation": "upsert",
  "panelId": "SettingsPanel",
  "prefabPath": "Assets/Prefabs/PanelPrefabs/SettingsPanel.prefab",
  "layer": "Popup",
  "isModal": "true",
  "keepInstanceOnHide": "true"
}
```

```json
{"operation":"unregister","panelId":"SettingsPanel"}
```

All responses contain `ok`, `operation`, and `message`. Successful responses may also contain `databasePath`, `panel`, `panels`, or `issues`. Treat `ok: false` as a failed operation even when the Unity invocation itself completed.
