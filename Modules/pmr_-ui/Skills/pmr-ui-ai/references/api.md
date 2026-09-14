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
| `get` | `panelName` | One `panel` |
| `validate` | none | Missing Prefabs, empty names, duplicate names |
| `upsert` | `panelName`; `prefabPath` for new entries | Created or updated `panel` |
| `unregister` | `panelName` | Removes registry entry only |

Optional `upsert` fields are `prefabPath`, `category`, `editorGroup`, and `keepInstanceOnHide`. Boolean values are strings so omitted fields remain distinguishable from explicit false. Valid categories are `Fullscreen` / `全屏UI`, `Popup` / `弹窗UI`, and `Floating` / `悬浮窗`. `editorGroup` is editor-only organization; an empty string ungroups the panel. `list` also returns `groups`.

Panels are identified only by name. A legacy `panelId` field is still accepted as a fallback for `panelName`.

## Examples

```json
{"operation":"list"}
```

```json
{"operation":"get","panelName":"SettingsPanel"}
```

```json
{
  "operation": "upsert",
  "panelName": "SettingsPanel",
  "prefabPath": "Assets/Prefabs/PanelPrefabs/SettingsPanel.prefab",
  "category": "Popup",
  "keepInstanceOnHide": "true"
}
```

```json
{"operation":"unregister","panelName":"SettingsPanel"}
```

All responses contain `ok`, `operation`, and `message`. Successful responses may also contain `databasePath`, `panel`, `panels`, or `issues`. Treat `ok: false` as a failed operation even when the Unity invocation itself completed.
