# PMR Module Map

Read the matching source before changing a module. This map is for routing, not a substitute for the code.

## Core

| Concern | Entry points | Source |
| --- | --- | --- |
| Framework bootstrap and scenes | `PMR_Framework` | `Core/PMR_Framework.cs` |
| Feature flags and asset links | `PMR_Setting`, `PMR_Inventory` | `Core/PMR_Setting.cs`, `Core/PMR_Inventory.cs` |
| System registry and ticks | `PMR_SystemMgr`, `PMR_BaseSystem` | `Core/PMR_SystemMgr.cs`, `Base/PMR_BaseSystem.cs` |
| Model registry and persistence hooks | `PMR_ModelMgr`, `PMR_BaseModel` | `Core/PMR_ModelMgr.cs`, `Base/PMR_BaseModel.cs` |
| Events | `PMR_Event`, `PMR_Event<T>` | `Base/PMR_Event.cs` |

## UI

Sources are under `Tools/PMR_UI`.

- `PMR_UIMgr`: the UI manager auto-created by `enableUI`; current project consumers use this path.
- `PMR_UIKitMgr`: layered canvases, stack, modal mask, transitions, and panel pooling; it must be explicitly registered and owned.
- `PMR_BasePanel`: lifecycle contract for UIKit panels.
- `PMR_Panel` and `PMR_PanelEntry`: ScriptableObject registry stored through `PMR_Inventory`.
- `PMR_UIPanel`: panel metadata and fade settings.
- Editor folder: panel registry, locator, sorting, and UIKit configuration tools.
- `PMR_UIAI.Execute(json)`: editor-only structured AI bridge for panel discovery, validation, and safe registry mutations. See the `pmr-ui-ai` Skill for its contract.

Search both manager names before modifying shared panel resources.

## Audio

Sources are under `Tools/PMR_Audio/Runtime` plus `Core/PMR_AudioConfig.cs`.

- `PMR_AudioMgr`: BGM/SFX playback and agents.
- `PMR_AudioAgent`: pooled playback component.
- `PMR_AudioConfig`: audio asset/configuration database linked from Inventory.

Check Setting enablement, Inventory configuration, pooling, and cross-scene ownership.

## Storage

Sources are under `Tools/PMR_Storage/Runtime`.

- `PMR_StorageMgr`: provider selection and facade.
- `IPMR_StorageProvider`: custom backend contract.
- `PMR_Storage_Json`, `PMR_Storage_Binary`, `PMR_Storage_PlayerPrefs`: built-in backends.
- `StorageBackend`: backend selector.

Storage paths default to `Application.persistentDataPath/PMR_Saves` unless overridden.
The manager does not select a default Provider during initialization. Call `SwitchProvider` or `SetProvider` before using overloads without an explicit `StorageBackend`; explicit-backend overloads create and cache their Provider. Binary currently uses `BinaryFormatter` and must not read untrusted data. PlayerPrefs `ClearAll` calls application-wide `PlayerPrefs.DeleteAll`.

## Server Network

Sources are under `Tools/PMR_Net/Runtime`.

- `PMR_NetMgr`: request and WebSocket coordination.
- `PMR_WebSocketClient`: WebSocket transport.
- `PMR_NetEventTypes`: event payload definitions.

This module is gated by `enableServerNet`; it is distinct from LAN multiplayer.

## LocalNet and Synchronization

Sources are under `Tools/PMR_LocalNet/Runtime`.

- `PMR_LocalNetMgr`: host/client lifecycle and message routing.
- `PMR_NetworkSync`: network identity, spawn, SyncVar, RPC, and interest flow.
- `PMR_NetMonoBehaviour`, `PMR_NetworkIdentity`: synchronized behavior and identity.
- `SyncList<T>`, `SyncDict<TKey, TValue>`: synchronized collections.
- `PMR_NetAnimator`, `PMR_SyncRigidbody`, `PMR_SyncRigidbody2D`, `PMR_TimeSync`: component synchronization.
- `Transport/ITransport` with TCP, UDP, KCP, and WebSocket implementations. The WebSocket transport currently supports Client only; its Host path is a placeholder.
- `Room/*` and `PMR_LanDiscovery`: room lifecycle and LAN discovery.
- `Optimize/*`: batching, compression, and byte pooling.

Inspect authority, host/client branches, message IDs, serialization, and cleanup together. Network changes normally require two-process PlayMode verification.
Prefer explicit shared message IDs and avoid NetworkSync IDs `10-14` plus framework control IDs `0xFFF0-0xFFFE`. `PMR_NetSerializer` is not the Unity/Storage contract: network DTOs should be `[Serializable]` roots with tested public instance fields, and scalar RPC arguments or synchronized scalar collection elements require explicit round-trip verification.

## Infrastructure

| Concern | Source |
| --- | --- |
| Managed object pooling | `Base/PMR_ObjectPool.cs` |
| GameObject pooling | `Base/PMR_GameObjectPool.cs` |
| LRU cache | `Base/PMR_LRUCache.cs` |
| Interpolation | `Base/PMR_Interpolator.cs` |
| Binary serialization | `Base/PMR_BinarySerializer.cs` |
| Network serialization | `Base/PMR_NetSerializer.cs` |
| Singleton bases | `Base/PMR_Singleton.cs`, `Base/PMR_MonoSingleton.cs` |
| AOP logging | `Utilities/PMR_AopAttribute.cs`, `Utilities/PMR_AopLogger.cs` |

## Editor Tools

- `Editor/PMR_SettingPanel.cs`: Setting UI and feature toggles.
- `Editor/PMR_SystemRegister.cs`: runtime System diagnostics.
- `Editor/PMR_EventRegister.cs`: event diagnostics.
- `Editor/PMR_FrameworkMenu.cs`: framework entrance creation.
- `Editor/PMR_CLI`: in-editor command/test console.
- `Tools/PMR_Excel/Editor`: bidirectional ScriptableObject/Excel tooling. `PMR_SOToExcelPanel` exports one or more SO assets into one Sheet per SO; column A uses indented `$SO/$CLASS/$LIST/$ITEM/$TEMPLATE` domains. `PMR_ExcelToSOPanel` imports the Sheet whose `$SO` path matches the existing asset; `PMR_SOExcelReflection` owns this mapping contract.
- `Tools/PMR_UI/Editor`: panel and sorting tools.

When adding a configurable runtime module, update its runtime setting, configuration editor, auto-create path, and README/skill routing in the same change.
