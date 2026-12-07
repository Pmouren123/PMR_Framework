# PMR Module Map

Read the matching source before changing a module. This map is for routing, not a substitute for the code.

## Core

| Concern | Entry points | Source |
| --- | --- | --- |
| Framework bootstrap and scenes | `MainFrameWork`, `ScenesFramework` | `Core/Bootstrap/MainFrameWork.cs`, `Core/Bootstrap/ScenesFramework.cs` |
| Explicit services and DI | `PMR_ServiceContainer`, `PMR_RuntimeRegistry.RegisterService/RegisterInjector` | `Core/Infrastructure/PMR_FrameworkTags.cs`, `Core/Registry/PMR_RuntimeRegistry.cs` |
| System registry and ticks | `PMR_SystemMgr`, `PMR_BaseSystem` | `Core/Registry/PMR_SystemMgr.cs`, `Base/Systems/PMR_BaseSystem.cs` |
| Model registry and lifecycle | `PMR_ModelMgr`, `PMR_BaseModel` | `Core/Registry/PMR_ModelMgr.cs`, `Base/Models/PMR_BaseModel.cs` |
| Events | `PMR_Event`, `PMR_Event<T>`, `PMR_EventCenter` | `Base/Events/PMR_Event.cs` |

## Optional Modules

The following paths describe known optional modules, not a list of modules installed in every project. Verify each path before reading it. If missing, use `pmr-package-ai` to query the official registry and resolve the module choice before a replacement implementation; follow [game development workflow](game-development-workflow.md) for new games. Installed modules own their implementation guidance:

| Module | Skill |
| --- | --- |
| Audio | [pmr-audio](../../../Modules/pmr_-audio/Skills/pmr-audio/SKILL.md) |
| Excel | [pmr-excel](../../../Modules/pmr_-excel/Skills/pmr-excel/SKILL.md) |
| LocalNet | [pmr-local-net](../../../Modules/pmr_-local-net/Skills/pmr-local-net/SKILL.md) |
| Net | [pmr-net](../../../Modules/pmr_-net/Skills/pmr-net/SKILL.md) |
| RoomNet | [pmr-room-net](../../../Modules/pmr_-room-net/Skills/pmr-room-net/SKILL.md) |
| Storage | [pmr-storage](../../../Modules/pmr_-storage/Skills/pmr-storage/SKILL.md) |
| UI | [pmr-ui](../../../Modules/pmr_-ui/Skills/pmr-ui/SKILL.md) |
| UI structured automation | [pmr-ui-ai](../../../Modules/pmr_-ui/Skills/pmr-ui-ai/SKILL.md) |
| Unity MCP tool surface and dispatch | [pmr-unity-mcp](../../../Modules/pmr_-unity-mcp/Skills/pmr-unity-mcp/SKILL.md) |
| Project Matrix | [pmr-project-matrix](../../../Modules/unity-project-matrix/Skills/pmr-project-matrix/SKILL.md) |
| Project Matrix structured automation | [pmr-project-matrix-ai](../../../Modules/unity-project-matrix/Skills/pmr-project-matrix-ai/SKILL.md) |

The core contract is that loaded concrete `PMR_BaseSystem` types participate in framework discovery. Module JSON is Editor package metadata, not runtime enablement. Pre-place a module System before framework initialization when it needs serialized assets or non-default settings.

## Infrastructure

`Base` is reserved for framework bases; generic helpers live in `Utilities`. Networking owns its wire codecs and protocols under RoomNet, not the core. Storage owns `StorageBackend`, `IPMR_PersistenceService`, and `IPMR_StorageProvider` under `Runtime/Contracts`, alongside its System and providers under `Runtime`. Core must not reference concrete storage contracts or implementations.

| Concern | Source |
| --- | --- |
| Managed object pooling | `Utilities/Pooling/PMR_ObjectPool.cs` |
| GameObject pooling | `Utilities/Pooling/PMR_GameObjectPool.cs` |
| LRU cache | `Utilities/Collections/PMR_LRUCache.cs` |
| FIFO mailbox | `Utilities/Collections/PMR_Mailbox.cs` |
| Concurrent FIFO mailbox | `Utilities/Collections/PMR_ConcurrentMailbox.cs` |
| Single-slot mailbox | `Utilities/Collections/PMR_SingleSlotMailbox.cs` |
| Pooled mailbox | `Utilities/Collections/PMR_PooledMailbox.cs` |
| Share box | `Utilities/Collections/PMR_ShareBox.cs` |
| Interpolation | `Utilities/Math/PMR_Interpolator.cs` |
| Binary serialization | `Modules/pmr_-room-net/Runtime/Serialization/PMR_BinarySerializer.cs` |
| Network serialization | `Modules/pmr_-room-net/Runtime/Serialization/PMR_NetSerializer.cs` |
| Singleton bases | `Base/Singletons/PMR_Singleton.cs`, `Base/Singletons/PMR_MonoSingleton.cs` |
| AOP logging | `Utilities/Diagnostics/PMR_AopAttribute.cs`, `Utilities/Diagnostics/PMR_AopLogger.cs` |

## Editor Tools

- `Editor/Modules/PMR_BaseModule.cs`, `PMR_ModuleJsonProtocol.cs`, `PMR_ModulePath.cs`, and `PMR_ModuleEditorWindow.cs`: editor-only module metadata, workspace helpers, and the merged module editor. `PMR_ModuleConfigModifierWindow` remains a compatibility entry that opens the same window.
- `Editor/PMR_PackageManager`: PMR module package manager. Package-manager JSON configs live under `Editor/PMR_PackageManager/Config/`. Official registration definitions use the `com.pmr.framework.package-registry` protocol (`1.4.0`) and are loaded from `Config/Official/`; `Config/Official/PMR_OfficialPackageRegistry.json` is the built-in official registry. Module integration packs use `com.pmr.framework.module-bundle` and are stored in `Config/Bundles/` as package name plus module display name, Git URL, and optional dependency ids. The `PMR_Framework/模块/模块编辑器` window edits module JSON, official registries, and bundles in three tabs. Module instance configs still use `com.pmr.framework.module`.
- Module dependencies are declared as `module.dependencies` (`{id, version, optional}`) in module JSON and official registry rows. `PMR_ModuleDependencyResolver` resolves edges, the transitive closure, missing/optional-missing/version-mismatch state, and cycles; `PMR_ModuleInstallPlanner` turns a selection into a dependency-first install plan. Both are editor-only and never gate runtime Systems. The package manager shows per-edge dependency state, offers **连带依赖安装** (install selection plus dependencies) and **仅安装缺失依赖**, filters by `有问题`, warns when deleting a module that others depend on, and colors failing rows. The module editor Config tab has a `依赖关系` section for authoring the list.
- Official package-manager rows are registration definitions read directly from `PMR_OfficialPackageRegistry`; they do not require a local module JSON or represent an installed instance. Local package-manager rows are instances discovered only from module JSON files below the project `Modules/` directory. Registry `moduleId`/`registryId` fields associate a definition with local instances without making the registry source path itself an instance. Official entries own ordered `descriptionParagraphs`; the package manager renders them as separate paragraphs and joins them into the compatibility description used by search and AI queries. The legacy single-string `description` remains a fallback.
- Module instance JSON stores an optional `module.gitUrl`. The framework stores `PMR_Framework.GitUrl` and is not a package-manager module row. Official registry `gitUrl` remains the fallback for uninstalled official rows; import-origin records remain a project-local fallback after Git import.
- Package discovery can read built-in module folders, creator-registered user folders, legacy user Git sources, and official Git sources cloned under the project `Library/PMRModulePackageSources` cache. The package manager's disk, Git, and bundle import commands delegate to `PMR_ModulePackageImporter`: it validates module-protocol JSON, copies complete workspaces into direct children of the project `Modules/` directory, and requires explicit confirmation before fully replacing an existing destination. Bundle import reads a `com.pmr.framework.module-bundle` JSON and calls Git import once per listed `gitUrl`. The toolbar **更新框架** button clones `PMR_Framework.GitUrl` and replaces files under the framework root while preserving `Modules/` plus `.git`. Git import uses the local `git` executable and supports Unity-style `?path=` plus `#revision` URL suffixes; the Git cache is only a staging source, while the copied workspace is the local module.
- The package manager tree supports multi-selection. Multi-delete, Quick Clone, and Pull Git enqueue one operation per selected package and execute serially; AssetDatabase refresh/catalog sync runs once after the queue drains. Right-clicking an already selected row preserves the selection. Quick Clone is available for any module row with a resolvable Git URL, including owned local modules. Framework updates use the independent toolbar button, not Quick Clone.
- The package manager maintains a project-local module catalog at `ProjectSettings/PMRModuleCatalog.json` using the `com.pmr.framework.module-catalog` protocol. It is derived only from local module JSON instances below `Modules/`; official registry definitions are not catalog instances. Each entry records the owning `workspacePath` for folder-based import. Do not hand-maintain module arrays in package manager code.
- `Editor/Diagnostics/PMR_SystemRegister.cs`: runtime System and registered Command diagnostics (`PMR_Framework/Debug/System Panel`). In Play Mode it uses two adjacent columns separated by one draggable divider: Systems on the left, Commands on the right. Command rows expose Script, Execute, and Undo actions; scope tabs are All, Global, and Scene.
- `Editor/Diagnostics/PMR_EventRegister.cs`: event diagnostics (`PMR_Framework/Debug/事件统计`). Only registered EventCenters are grouped by owner, center and event. Compiled Invoke/Register relationships are visible in Edit Mode; live instance subscribers are separate. Counts and call stacks start only with Record, for owned events of bound centers. Code location selects/pings scripts in Project, never opens an IDE. UNITY_EDITOR guards remove diagnostics from Player; the panel never invokes events or clears listeners.
- `Editor/Diagnostics/PMR_ModelRegister.cs`: Model diagnostics (`PMR_Framework/Debug/Model Panel`).
- `Editor/Diagnostics/PMR_DebugAI.cs`: structured JSON debug bridge for Systems, events, and Models. Call `PMR_DebugAI.Execute`; do not scrape the debug windows.
- `Editor/Menus/PMR_FrameworkMenu.cs`: framework entrance creation (`GameObject/PMR_Framework/MainFrameWork` and `ScenesFramework`). RoomNet hangs Punch/Room/Network on MainFrameWork from `GameObject/PMR_Framework/RoomNet`.

When adding a runtime module, put runtime Systems and services under its `Runtime` directory and place serialized runtime configuration on the consuming component or asset. Give independently distributed runtime modules their own asmdef; installed Audio, UI, Storage, RoomNet and Project Matrix use `PMR.Audio`, `PMR.UI`, `PMR.Storage`, `PMR.RoomNet` and `PMR.ProjectMatrix`. Keep core independent and reference modules explicitly from their consumers. See [assembly ownership](assemblies.md). Keep package metadata in an adjacent `PMR.<Name>Module.json` using the `com.pmr.framework.module` protocol (`1.7.0`): identity, `version`, `frameworkVersion`, required `minUnityVersion`, `codeType`/`codeAssembly`, optional `gitUrl`, optional `dependencies`, and `packageManager.summary`/`description`. The schema lives at `Schemas/pmr-module-config.schema.json`.

The module creator and `Assets/PMR_Framework/创建PMR模块` both derive `id`/`registryId` as `PMR.<Name>`, `displayName` and `codeAssembly` from the module name, `codeType` from the generated `PMR.Editor.PMR_<Name>Module` class, and `frameworkVersion` from `PMR_Framework.Version`. Script file and type names also follow the module name (`PMR_<Name>Module` and `PMR_<Name>ModuleEditor`). Authors fill the module name, version, optional Git URL, and introduction; IDs are not author-editable. Creator options APIs are `GenerateModuleWithOptions` and `BuildModuleJsonWithOptions`; conversion uses `ConvertFolderToModule`.

Local modules are grouped by recorded import provenance and source discovery. Acquisition provenance is stored in `ProjectSettings/PMRModuleImportOrigins.json`. List rows use distinct colors for local official modules, local user modules, and external disk/Git imports; external-import coloring takes precedence.

The `PMR_Framework/模块/创建器` window creates a self-contained workspace as a direct child of `Modules/`: a serializable editor metadata class, an editor window scaffold, a protocol `PMR.<Name>Module.json`, and a README. `Assets/PMR_Framework/创建PMR模块` on the `Modules` folder opens the creator; on a direct child folder it writes that same scaffold into the selected folder. Nested folders are not workspaces; the module editor scans them for JSON. The generated files do not require a module-specific asmdef; modules that need the richer `BaseModule` API can opt into an assembly that references `PMRFrameworkEditor`. A created or converted workspace is registered as a user source so it appears under `我的模块` in the package manager. Neither path generates a runtime System or asset, and both require the overwrite option before replacing existing scaffold files. The creator refuses to write outside the Modules root.

The `PMR_Framework/模块/模块编辑器` window has three tabs. The Config tab lists direct children of `Modules/` as workspaces and recursively scans each workspace, including subfolders, for `com.pmr.framework.module` JSON. Identity fields (`id`/`registryId`/`codeType`/`codeAssembly`) stay read-only; authors can edit `displayName`, `version`, `frameworkVersion`, `gitUrl`, package-manager `summary`/`description`, and the `依赖关系` list (`{id, version, optional}` rows). Saving rewrites the JSON and resyncs `ProjectSettings/PMRModuleCatalog.json`. `Assets/PMR_Framework/编辑模块配置` opens the Config tab on a Project-window folder or module JSON. Discovery APIs are `DiscoverWorkspaces`, `FindModuleJsonFiles`, `TryLoadModuleJson`, `TryWriteModuleJson`, and `TryApplyModuleJsonEdit`. `ModuleJsonEdit.Dependencies` is a replacement list; leaving it `null` preserves existing dependencies, and `NormalizeDependencies` drops empty, duplicate, and self-referencing rows. The Official tab edits existing `com.pmr.framework.package-registry` files under `Config/Official/` and can add modules to a registry, but does not create new registry files. The Bundle tab writes `com.pmr.framework.module-bundle` files under `Config/Bundles/`; each pack has `packageName` and a list of `{displayName, gitUrl, dependencies}` modules. `PMR_ModulePackageImporter.ImportFromBundle` and package-manager **导入整合包** reuse that JSON. The schema is `Schemas/pmr-module-bundle.schema.json`.

### Minimum Unity version

Module creation and config editing require `module.minUnityVersion`; the official-registration editor exposes the same field on its source row. Keep it separate from PMR `frameworkVersion` and module dependency `version`. Use the package compatibility contract in [Package AI](../../pmr-package-ai/references/api.md#unity-compatibility): old undeclared modules warn and remain installable, but explicit incompatible/invalid versions block the complete install plan. Do not infer an unverified minimum for existing modules. The package panel shows the requirement and current editor, and direct importer calls validate source documents before replacing files.
