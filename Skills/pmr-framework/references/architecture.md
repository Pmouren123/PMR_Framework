# PMR Architecture

## Runtime Flow

`PMR_MainEntry` is the explicit application-level entry component. It requires `PMR_Framework` on the same GameObject, rejects duplicate main entries through `Current`, and raises `Ready` from `Start` after the framework reports `IsInitialized`. It does not bootstrap managers itself.

`PMR_Framework` remains the actual persistent bootstrap, singleton, compatibility entry, and public facade. Projects that place `PMR_Framework` directly continue to work without `PMR_MainEntry`.

1. `PMR_Framework.Awake` establishes the `PMR_MonoSingleton`, calls `DontDestroyOnLoad`, subscribes to Unity scene events, and initializes without a project-wide configuration asset.
2. `Initialize` creates the global service container plus framework-owned Model and System managers, then sets `PMR_Framework.IsInitialized` before registered System creation and asynchronous initialization.
3. `PMR_SystemMgr.Initialize` optionally subscribes to framework registration events and discovers loaded `PMR_BaseSystem` components. It is not an independent singleton; resolve it through the active `PMR_Framework` or runtime services.
4. `PMR_RuntimeRegistry` applies explicitly registered services, injectors, System bindings, and System factories. The framework creates each missing registered Global System as a framework child; it never scans player assemblies or runtime attributes.
5. The framework registers Global System instances with the service container, injects them, and initializes them in manager order. It then runs all `IAsyncInitSystem` implementations sequentially in priority order.
6. Unity `Update`, `LateUpdate`, and `FixedUpdate` are forwarded to systems implementing the matching PMR interfaces.
7. `Shutdown` disposes systems in reverse order, then clears Models.

`PMR_MainEntry.Ready` waits only for `PMR_Framework.IsInitialized`. It therefore signals that synchronous manager setup has started successfully, not that built-ins or all `IAsyncInitSystem` work are complete. Use `PMR_SystemMgr.IsAsyncInitializing` and `AsyncInitProgress`, or a project-owned barrier, when consumers require full asynchronous readiness.

Primary sources:

- `pmr_-framework/Core/PMR_Framework.cs`
- `pmr_-framework/Core/PMR_MainEntry.cs`
- `pmr_-framework/Core/PMR_SceneEntry.cs`
- `pmr_-framework/Core/PMR_SystemMgr.cs`
- `pmr_-framework/Core/PMR_ModelMgr.cs`

## Scene Ownership

Add one `PMR_SceneEntry` to a scene when its `PMR_BaseSystem` components should be scene-owned rather than global.

- `Start` locates the active framework and waits for it to initialize. It creates neither a framework nor any systems when no framework exists.
- `Enter` collects `PMR_BaseSystem` components from every root in its own scene. `includeInactive` controls whether inactive descendants participate.
- Each collected System is registered with `PMR_RegistrationScope.Scene` and the owning scene name. Registration updates the metadata even if the System was already discovered by `PMR_SystemMgr`.
- With `initializeSystemsOnEnter`, uninitialized Systems receive `InitSystem(false)`, which avoids moving root objects into `DontDestroyOnLoad`.
- Scene entry initializes the collected hierarchy order, not the manager's priority-sorted order. Priority still controls manager ticks and reverse manager disposal; express strict scene initialization dependencies explicitly.
- `Exit` unregisters owned Systems in reverse manager order only while they still belong to that scene. This manager-direct path calls `OnSceneRuntimeDestroying` and disposes initialized Systems, but it does not call `PMR_BaseSystem.OnUnregisterSystem` or raise `PMR_FrameworkEventCenter.UnregisterSystem`.
- `Exit` destroys every Model owned by that scene name without affecting a same-type Global Model.

Without `PMR_SceneEntry`, automatic discovery registers scene components through the default `Global` path. Scope metadata does not unload or dispose anything by itself; `PMR_SceneEntry.Exit` provides the scene lifecycle boundary.

In the PF sample project, `StartInterface` owns the persistent `PMR_MainEntry` and `PMR_Framework`, while `ForgeRoom` owns a `PMR_SceneEntry` for its round, time, and customer systems. Ordinary scene MonoBehaviours remain outside the PMR manager.

## System Contract

`PMR_BaseSystem` is a `MonoBehaviour` implementing `ISystem`.

- `Awake` registers the component. Registration alone does not guarantee initialization.
- `GetSystem` and `TryGetSystem` lazily call `InitSystem` if necessary. Default lookups return `Global` systems; scene-owned instances use `PMR_SceneRuntime.GetSystem<T>()` or the scope-aware `PMR_SystemMgr`/`PMR_Framework` overloads.
- Built-in systems are explicitly initialized during auto-creation.
- `Priority` is serialized; lower values are inserted earlier. Equal priorities retain registration order.
- `RegisterSystem(system)` is the `Global` shorthand. The scoped overload updates `PMR_SystemRegistrationInfo` before checking whether the same instance is already in the list, so a `PMR_SceneEntry` can reclassify an already discovered System. Registration does not enforce one instance per concrete type or scope; scoped type/interface queries return the first matching System in priority order.
- A System opts into framework-driven ticks by implementing `IUpdateSystem`, `ILateUpdateSystem`, or `IFixedUpdateSystem`. Do not add ordinary Unity `Update` methods when framework ordering matters.
- Framework-driven ticks iterate registered Systems without checking `IsInitialized`; registration and initialization must guarantee that tick implementations are ready or internally guarded.
- `IAsyncInitSystem.OnAsyncInit` uses a one-time snapshot of every currently registered implementation, without scope or `IsInitialized` filtering. Async systems are processed sequentially, not concurrently, and later registrations do not join the active batch.
- `OnDestroy` unregisters the System, and unregistration disposes it.

Important source files: `Base/PMR_BaseSystem.cs`, `Interfaces/ISystem.cs`, `Interfaces/IUpdateSystem.cs`, and `Interfaces/IAsyncInitSystem.cs`.

## Explicit Runtime Metadata

Player runtime does not read attributes or members through reflection. Register metadata from a `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]` method after the registry's `SubsystemRegistration` reset.

- `RegisterSystem<T>(scope, priority)` defines auto-creation, default scope, and optional priority. A pre-placed unregistered System still registers from `Awake`, using scene ownership or Global defaults.
- `RegisterService`, `RegisterSystemBinding`, and `RegisterInjector` replace runtime `[PMR_Service]` and `[PMR_Inject]` discovery with typed delegates.
- `RegisterModelFactory` defines managed Model construction and optional state copying.
- `RegisterFlow<T>` supplies flow metadata returned by `PMR_FlowMetadata`.
- Attribute types remain source-compatible metadata for Editor tooling, but player behavior must not depend on them being discovered.

## Model Contract

`PMR_BaseModel` is a pure C# object implementing `IModel`; Framework ownership controls its managed lifecycle.

- `PMR_Framework` constructs and owns one internal `PMR_ModelMgr`. There is no Model manager singleton or public manager access, and `PMR_BaseModel` does not register itself from its constructor.
- Default Framework Model APIs address `Global`. `PMR_SceneRuntime` Model APIs address that runtime's Scene owner; the Framework scope overload only accepts the active Scene Runtime's name.
- Model identity includes contract type, `PMR_RegistrationScope`, and scene name. The same type may have independent Global and Scene instances, and lookups never fall back across owners.
- `GetOrCreateModel<T>` requires a factory registered through `PMR_RuntimeRegistry.RegisterModelFactory<T>`. The Registry stores construction metadata only; the completed object is registered, owned, and initialized by the Framework before being returned.
- Directly constructed Models are unmanaged. Public `IModel` is a marker contract; initialization and disposal use an internal lifecycle interface. Consumers acquire and destroy managed instances through `PMR_Framework` or `PMR_SceneRuntime`; `PMR_BaseModel` does not expose public lifecycle methods.
- `DestroyModel<T>` removes the owned instance and all of its contract mappings, then disposes it once. Scene exit destroys its Scene Models, and Framework shutdown destroys all remaining Models after Systems.
- Exact type lookup wins; assignable-type lookup is cached per owner.
- `PMR_BaseModel.Save/Load` requires the persistence service. `Load` preserves the framework-owned instance, applies a registered `copyState` callback when available or falls back to `JsonUtility.FromJsonOverwrite`, then calls `OnLoadComplete`.
- The internal string/object data store is runtime state; confirm serializer behavior before assuming it persists.

Important source files: `Base/PMR_BaseModel.cs`, `Interfaces/IModel.cs`, and `Core/PMR_ModelMgr.cs`.

## Event Contract

`PMR_Event` and `PMR_Event<T>` hold unique UnityAction listeners.

- `Register(listener, triggerCount)` auto-removes after the requested number of invocations.
- Plain `Register` records the subscriber as `Global`. Scoped overloads accept `PMR_RegistrationScope` and a scene name, with or without `triggerCount`.
- `GetSubscribers()` exposes `PMR_EventSubscriberInfo`: method name, target, scope, scene name, and remaining invocation count for editor diagnostics.
- Scope is explicit registration metadata; `Register` does not infer it from the delegate target, and scene-scoped metadata does not auto-unregister a live subscriber.
- Invocation uses a cached snapshot, catches listener exceptions, and continues other listeners.
- Destroyed Unity object targets are removed automatically.
- Non-Unity subscribers still require explicit `UnRegister` during their owner lifecycle.
- `PMR_EventStats.Enabled` controls invocation counting, not event dispatch.

Project convention is a small static event-center class per domain. Events signal that state changed; persistent state remains in a Model.

`PMR_RegistrationScope` currently has `Global` and `Scene`. `PMR_SystemRegistrationInfo` stores System scope and scene name; `PMR_EventSubscriberInfo` adds delegate and invocation-count diagnostics. Scene names are retained only for `Scene` registrations.

## Configuration and Assets

Runtime configuration is owned by the concrete component or asset that consumes it. `PMR_AudioMgr` serializes its `PMR_AudioConfig`, `PMR_UIMgr` serializes its `PMR_Panel` database, and Storage/LocalNet configuration lives directly on their System components. Auto-created Systems use source defaults; pre-place configured components before `PMR_Framework.Awake` when a project needs asset references or overridden values.

Module metadata is editor-only. `Editor/PMR_ModuleJsonProtocol.cs` defines the `com.pmr.framework.module` protocol (`1.2.0`), while `Editor/PMR_BaseModule.cs` and `Editor/PMR_ModulePath.cs` support module creation and package discovery. JSON records stable module IDs, representative `codeType`/`codeAssembly` values, package-manager description, dependencies, tags, image references, and optional Unity asset identity. It does not configure, install, enable, or disable runtime Systems.

Keep each module JSON in its owning `Modules/<module>` workspace. `PMR_ModulePath` accepts workspace-relative, `Assets/...`, and absolute paths for editor package previews. The package manager derives `ProjectSettings/PMRModuleCatalog.json` from discovered JSON; do not hand-maintain catalog entries.

Runtime inclusion is controlled by assembly references and explicit registrations. Each installed built-in module owns a `BeforeSceneLoad` registration entry for its Systems; removing or excluding that module removes its registrations.

## Known Naming Traps

- Both `PMR_UIMgr` and the richer `PMR_UIKitMgr` are registered by the UI module for Global creation. Inspect project call sites before choosing either API, and do not let both own the same panel instance.
- `PMR_UIPanel` is a metadata/fade component; `PMR_BasePanel` is the lifecycle base used by `PMR_UIKitMgr`.
- The folder is named `pmr_-framework`, including the underscore and hyphen. Do not normalize the path in generated references.
