# PMR Module Map

Read the matching source before changing a module. This map is for routing, not a substitute for the code.

## Core

| Concern | Entry points | Source |
| --- | --- | --- |
| Framework bootstrap and scenes | `MainFrameWork`, `ScenesFramework` | `Core/Bootstrap/MainFrameWork.cs`, `Core/Bootstrap/ScenesFramework.cs` |
| Explicit services and DI | `PMR_ServiceContainer`, `PMR_RuntimeRegistry.RegisterService/RegisterInjector` | `Core/Infrastructure/PMR_FrameworkTags.cs`, `Core/Registry/PMR_RuntimeRegistry.cs` |
| System registry and ticks | `PMR_SystemMgr`, `PMR_BaseSystem` | `Core/Registry/PMR_SystemMgr.cs`, `Base/PMR_BaseSystem.cs` |
| Model registry and lifecycle | `PMR_ModelMgr`, `PMR_BaseModel` | `Core/Registry/PMR_ModelMgr.cs`, `Base/PMR_BaseModel.cs` |
| Events | `PMR_Event`, `PMR_Event<T>` | `Base/PMR_Event.cs` |

## Optional Modules

Installed modules own their implementation guidance. Load the matching Skill instead of expanding module details here:

| Module | Skill |
| --- | --- |
| Audio | [pmr-audio](../../../Modules/pmr_-audio/Skills/pmr-audio/SKILL.md) |
| Excel | [pmr-excel](../../../Modules/pmr_-excel/Skills/pmr-excel/SKILL.md) |
| LocalNet | [pmr-local-net](../../../Modules/pmr_-local-net/Skills/pmr-local-net/SKILL.md) |
| Net | [pmr-net](../../../Modules/pmr_-net/Skills/pmr-net/SKILL.md) |
| Storage | [pmr-storage](../../../Modules/pmr_-storage/Skills/pmr-storage/SKILL.md) |
| UI | [pmr-ui](../../../Modules/pmr_-ui/Skills/pmr-ui/SKILL.md) |
| UI structured automation | [pmr-ui-ai](../../../Modules/pmr_-ui/Skills/pmr-ui-ai/SKILL.md) |

The core contract is that loaded concrete `PMR_BaseSystem` types participate in framework discovery. Module JSON is Editor package metadata, not runtime enablement. Pre-place a module System before framework initialization when it needs serialized assets or non-default settings.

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
- Official package-manager rows are registration definitions read directly from `PMR_OfficialPackageRegistry`; they do not require a local module JSON or represent an installed instance. Local package-manager rows are instances discovered only from module JSON files below the project `Modules/` directory. Registry `moduleId`/`registryId` fields associate a definition with local instances without making the registry source path itself an instance. Official entries own ordered `descriptionParagraphs`; the package manager renders them as separate paragraphs and joins them into the compatibility description used by search and AI queries. The legacy single-string `description` remains a fallback.
- Package-manager image previews use `PMR_ModulePath` to resolve module-local `packageManager.images[].path` values. Prefer module-workspace relative paths; the framework resolves them through `Application.dataPath` and `pmr_-framework/Modules`. `Assets/...` and absolute paths are still accepted when a module intentionally points outside its own workspace.
- Package discovery can read built-in module folders, creator-registered user folders, legacy user Git sources, and official Git sources cloned under the project `Library/PMRModulePackageSources` cache. The package manager's disk and Git import commands delegate to `PMR_ModulePackageImporter`: it validates module-protocol JSON, copies complete workspaces into direct children of the project `Modules/` directory, and requires explicit confirmation before fully replacing an existing destination. Git import uses the local `git` executable and supports Unity-style `?path=` plus `#revision` URL suffixes; the Git cache is only a staging source, while the copied workspace is the local module. Unity Package Manager install uses the config `gitPath`; Unity package removal requires explicit `packageName` and must not infer it from module IDs or code type names.
- The package manager tree supports multi-selection. Multi-delete, Quick Clone, and Pull Git enqueue one operation per selected package and execute serially; AssetDatabase refresh/catalog sync runs once after the queue drains. Right-clicking an already selected row preserves the selection.
- The package manager maintains a project-local module catalog at `ProjectSettings/PMRModuleCatalog.json` using the `com.pmr.framework.module-catalog` protocol. It is derived only from local module JSON instances below `Modules/`; official registry definitions are not catalog instances. Each entry records the owning `workspacePath` for folder-based import. Do not hand-maintain module arrays in package manager code.
- `Editor/PMR_SystemRegister.cs`: runtime System diagnostics.
- `Editor/PMR_EventRegister.cs`: event diagnostics.
- `Editor/PMR_FrameworkMenu.cs`: framework entrance creation.

When adding a runtime module, put runtime Systems and services under its `Runtime` directory and place serialized runtime configuration on the consuming component or asset. Add a dedicated runtime assembly only when the dependency boundary requires one. Keep package metadata in an adjacent `PMR.<Name>Module.json` using the `com.pmr.framework.module` protocol; `codeType` should identify a representative type so the package manager can detect installed code. The schema lives at `Schemas/pmr-module-config.schema.json`.

The module creator exposes the commonly edited JSON fields: module and registry IDs, package name, display name, enabled state, version, Git path, scope, ownership, code type/assembly, summary, description, documentation URL, dependencies, tags, and package-manager images. Its options APIs are `GenerateModuleWithOptions` and `BuildModuleJsonWithOptions`; the older string-based overloads remain available without `null` overload ambiguity.

`module.ownership` is an open package-manager display classification. A module may declare `official` or `user`; this is intentionally user-configurable and is not a security or trust boundary. Local modules are grouped by declared ownership, falling back to recorded import provenance and source discovery when it is absent. Acquisition provenance is stored in `ProjectSettings/PMRModuleImportOrigins.json`. List rows use distinct colors for local official modules, local user modules, and external disk/Git imports; external-import coloring takes precedence over ownership.

The `PMR_Framework/模块/创建器` window creates a self-contained workspace below `Modules/`: a serializable editor metadata class, an editor window scaffold, a protocol `PMR.<Name>Module.json`, and a README. The generated files do not require a module-specific asmdef; modules that need the richer `BaseModule` API can opt into an assembly that references `PMRFrameworkEditor`. A created workspace is registered as a user source so it appears under `我的模块` in the package manager. It generates no runtime System or asset, refuses to write outside the Modules root, and requires the overwrite option before replacing existing files.
