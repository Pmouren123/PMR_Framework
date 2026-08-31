# PMR Module Map

Read the matching source before changing a module. This map is for routing, not a substitute for the code.

## Core

| Concern | Entry points | Source |
| --- | --- | --- |
| Framework bootstrap and scenes | `PMR_Framework` | `Core/PMR_Framework.cs` |
| Service discovery and DI | `PMR_ServiceContainer`, `[PMR_Service]`, `[PMR_Inject]` | `Core/PMR_FrameworkTags.cs` |
| System registry and ticks | `PMR_SystemMgr`, `PMR_BaseSystem` | `Core/PMR_SystemMgr.cs`, `Base/PMR_BaseSystem.cs` |
| Model registry and persistence hooks | `PMR_ModelMgr`, `PMR_BaseModel` | `Core/PMR_ModelMgr.cs`, `Base/PMR_BaseModel.cs` |
| Events | `PMR_Event`, `PMR_Event<T>` | `Base/PMR_Event.cs` |

## UI

Sources are under `Modules/PMR_UI`.

- `PMR_UIMgr`: lightweight registry, lookup, visibility, fades, and overlay Canvas. It is auto-created as a Global System when its type is loaded.
- `PMR_UIKitMgr`: layered canvases, stack, modal mask, transitions, and panel pooling. It is also a concrete auto-created Global System.
- `PMR_BasePanel`: lifecycle contract for UIKit panels.
- `PMR_Panel` and `PMR_PanelEntry`: ScriptableObject registry assigned directly to a UI manager component. Editor tools locate the database directly.
- `PMR_UIPanel`: panel metadata and fade settings.
- Editor folder: panel registry, locator, sorting, and UIKit configuration tools.
- `PMR_UIAI.Execute(json)`: editor-only structured AI bridge for panel discovery, validation, and safe registry mutations. See the `pmr-ui-ai` Skill for its contract.

Search both manager names before modifying shared panel resources.

## Audio

Sources are under `Modules/pmr_-audio/Runtime`. Audio-only editor tools, including `PMR_AudioConfigPanel`, belong under `Modules/pmr_-audio/Editor` and compile in `PMRAudioEditor`; core `PMRFrameworkEditor` code must not reference Audio runtime types so removing the optional module removes both sides of the dependency.

- `PMR_AudioMgr`: BGM/SFX playback and agents.
- `PMR_AudioAgent`: pooled playback component.
- `PMR_AudioConfig`: audio asset/configuration database serialized directly on `PMR_AudioMgr`.

Check the manager component's serialized configuration, pooling, and cross-scene ownership. An auto-created manager has no Audio Config unless one is assigned through a pre-placed component.

## Storage

Sources are under `Modules/PMR_Storage/Runtime`.

- `PMR_StorageMgr`: provider selection and facade.
- `IPMR_StorageProvider`: custom backend contract.
- `PMR_Storage_Json`, `PMR_Storage_Binary`, `PMR_Storage_PlayerPrefs`: built-in backends.
- `StorageBackend`: backend selector.

Storage paths default to `Application.persistentDataPath/PMR_Saves` unless overridden.
The manager does not select a default Provider during initialization. Call `SwitchProvider` or `SetProvider` before using overloads without an explicit `StorageBackend`; explicit-backend overloads create and cache their Provider. Binary currently uses `BinaryFormatter` and must not read untrusted data. PlayerPrefs `ClearAll` calls application-wide `PlayerPrefs.DeleteAll`.

## Server Network

Sources are under `Modules/PMR_Net/Runtime`.

- `PMR_NetMgr`: request and WebSocket coordination.
- `PMR_WebSocketClient`: WebSocket transport.
- `PMR_NetEventTypes`: event payload definitions.

This module is included when its runtime assembly/type is available; it is distinct from LAN multiplayer.

## LocalNet and Synchronization

Sources are under `Modules/PMR_LocalNet/Runtime`.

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

- `Editor/PMR_BaseModule.cs`, `PMR_ModuleJsonProtocol.cs`, and `PMR_ModulePath.cs`: editor-only module metadata and workspace helpers.
- `Editor/PMR_PackageManager`: PMR module package manager. It reads official registration definitions using the `com.pmr.framework.package-registry` protocol; `Editor/PMR_PackageManager/PMR_OfficialPackageRegistry.json` is the built-in official registry and explicitly lists each official module plus its local or Git source. Module instance configs still use `com.pmr.framework.module`.
- Official package-manager rows are registration definitions read directly from `PMR_OfficialPackageRegistry`; they do not require a local module JSON or represent an installed instance. Local package-manager rows are instances discovered only from module JSON files below the project `Modules/` directory. Registry `moduleId`/`registryId` fields associate a definition with local instances without making the registry source path itself an instance.
- Package-manager image previews use `PMR_ModulePath` to resolve module-local `packageManager.images[].path` values. Prefer module-workspace relative paths; the framework resolves them through `Application.dataPath` and `pmr_-framework/Modules`. `Assets/...` and absolute paths are still accepted when a module intentionally points outside its own workspace.
- Package discovery can read built-in module folders, creator-registered user folders, legacy user Git sources, and official Git sources cloned under the project `Library/PMRModulePackageSources` cache. The package manager's disk and Git import commands delegate to `PMR_ModulePackageImporter`: it validates module-protocol JSON, copies complete workspaces into direct children of the project `Modules/` directory, and requires explicit confirmation before fully replacing an existing destination. Git import uses the local `git` executable and supports Unity-style `?path=` plus `#revision` URL suffixes; the Git cache is only a staging source, while the copied workspace is the local module. Unity Package Manager install uses the config `gitPath`; Unity package removal requires explicit `packageName` and must not infer it from module IDs or code type names.
- The package manager maintains a project-local module catalog at `ProjectSettings/PMRModuleCatalog.json` using the `com.pmr.framework.module-catalog` protocol. It is derived only from local module JSON instances below `Modules/`; official registry definitions are not catalog instances. Each entry records the owning `workspacePath` for folder-based import. Do not hand-maintain module arrays in package manager code.
- `Editor/PMR_SystemRegister.cs`: runtime System diagnostics.
- `Editor/PMR_EventRegister.cs`: event diagnostics.
- `Editor/PMR_FrameworkMenu.cs`: framework entrance creation.
- `Modules/PMR_Excel` is an official editor-only module. `PMR.ExcelModule.json` identifies `PMR.Editor.PMR_ExcelReader` from `PMRExcelEditor` as its representative code type. Its Editor tools provide bidirectional ScriptableObject/Excel conversion: `PMR_SOToExcelPanel` exports one or more SO assets into one Sheet per SO; column A uses indented `$SO/$CLASS/$LIST/$ITEM/$TEMPLATE` domains. `PMR_ExcelToSOPanel` imports the Sheet whose `$SO` path matches the existing asset; `PMR_SOExcelReflection` owns this mapping contract.
- `Modules/PMR_UI/Editor`: panel and sorting tools.

When adding a runtime module, put runtime Systems and services under its Runtime assembly and place serialized runtime configuration on the consuming component or asset. Keep package metadata in an adjacent `PMR.<Name>Module.json` using the `com.pmr.framework.module` protocol; `codeType` should identify a representative type so the package manager can detect installed code. The schema lives at `Schemas/pmr-module-config.schema.json`.

The module creator exposes the commonly edited JSON fields: module and registry IDs, package name, display name, enabled state, version, Git path, scope, ownership, code type/assembly, summary, description, documentation URL, dependencies, tags, and package-manager images. Its options APIs are `GenerateModuleWithOptions` and `BuildModuleJsonWithOptions`; the older string-based overloads remain available without `null` overload ambiguity.

`module.ownership` is an open package-manager display classification. A module may declare `official` or `user`; this is intentionally user-configurable and is not a security or trust boundary. Local modules are grouped by declared ownership, falling back to recorded import provenance and source discovery when it is absent. Acquisition provenance is stored in `ProjectSettings/PMRModuleImportOrigins.json`. List rows use distinct colors for local official modules, local user modules, and external disk/Git imports; external-import coloring takes precedence over ownership.

The `PMR_Framework/模块/创建器` window creates a self-contained workspace below `Modules/`: a serializable editor metadata class, an editor window scaffold, a protocol `PMR.<Name>Module.json`, and a README. The generated files do not require a module-specific asmdef; modules that need the richer `BaseModule` API can opt into an assembly that references `PMRFrameworkEditor`. A created workspace is registered as a user source so it appears under `我的模块` in the package manager. It generates no runtime System or asset, refuses to write outside the Modules root, and requires the overwrite option before replacing existing files.
