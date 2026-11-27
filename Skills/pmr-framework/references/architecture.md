# PMR Architecture

## Runtime Flow

`MainFrameWork` is the explicit application-level entry component and public framework facade. It is the persistent singleton, creates managers and registered Global Systems, and raises `Ready` after synchronous setup. It is the only global framework entry.

Each `ScenesFramework` is a scene-level entry. It owns Systems and Models for its containing Scene and delegates lifecycle work to the framework. Different Unity Scenes may each have one framework. Within the same Scene, preserve the already registered framework; before registration, select the first hierarchy match including inactive objects. Other components in that Scene are warned and ignored on registration, never replacing or destroying the accepted framework. `ScenesFramework.Current` and `MainFrameWork.ActiveSceneFramework` return the first match across loaded Scenes without warning, not the most recently entered or Unity active-scene framework. Use `ScenesFramework.GetSceneFrameworks()` or `MainFrameWork.SceneFrameworks` for the loaded list containing at most one framework per Scene; `SceneRuntimes` remains the registered-runtime collection.

1. `MainFrameWork.Awake` establishes the `PMR_MonoSingleton`, calls `DontDestroyOnLoad`, subscribes to Unity scene events, and initializes without a project-wide configuration asset.
2. `Initialize` creates the global service container plus framework-owned Model and System managers, then sets `MainFrameWork.IsInitialized` before registered System creation and asynchronous initialization.
3. `PMR_SystemMgr.Initialize` optionally subscribes to framework registration events and discovers loaded `PMR_BaseSystem` components. It is not an independent singleton; resolve it through the active `MainFrameWork` or runtime services.
4. `PMR_RuntimeRegistry` applies explicitly registered services, injectors, System bindings, and System factories. `[RegisterModel]` / `[RegisterSystem]` are copied into that registry by `AttributeRegistration/PMR_AttributeBootstrap.cs` before `MainFrameWork.Awake`. The framework creates each missing registered Global System as a framework child and each missing registered Global Model in the Model manager. Core folders do not scan player assemblies or attributes.
5. The framework registers Global System instances with the service container, injects them, and initializes them in manager order. It then runs all `IAsyncInitSystem` implementations sequentially in priority order.
6. Unity `Update`, `LateUpdate`, and `FixedUpdate` are forwarded to systems implementing the matching PMR interfaces.
7. `Shutdown` disposes systems in reverse order, then clears Models.

`MainFrameWork.Ready` waits only for `MainFrameWork.IsInitialized`. It therefore signals that synchronous manager setup has started successfully, not that built-ins or all `IAsyncInitSystem` work are complete. Use `PMR_SystemMgr.IsAsyncInitializing` and `AsyncInitProgress`, or a project-owned barrier, when consumers require full asynchronous readiness.

Unity runtime initialization attributes must be declared on non-generic types. `Core/Runtime/PMR_FrameworkSingleton.cs` keeps the `SubsystemRegistration` callback on `PMR_FrameworkSingletonRuntime`; each closed `PMR_FrameworkSingleton<T>` registers its static reset delegate once through its static constructor. Keep the delegate list across Play sessions so disabling Domain Reload still clears the cached instance and shutdown flag, without reflection or a concrete-subclass list.

Primary sources:

- `pmr_-framework/Core/Runtime/PMR_Framework.cs`
- `pmr_-framework/Core/Bootstrap/MainFrameWork.cs`
- `pmr_-framework/Core/Bootstrap/ScenesFramework.cs`
- `pmr_-framework/Core/Registry/PMR_SystemMgr.cs`
- `pmr_-framework/Core/Registry/PMR_ModelMgr.cs`

## Scene Ownership

Add one `ScenesFramework` to a scene when its `PMR_BaseSystem` components should be scene-owned rather than global.

- `Start` locates the active framework and waits for it to initialize. It creates neither a framework nor any systems when no framework exists.
- `Enter` exposes the serialized `FrameworkKey` and prepares the scene service container. Systems enter the scene scope only through `PMR_Framework.RegisterSystem(FrameworkType.Scene, key, system)`.
- Each explicitly registered System is registered with `PMR_RegistrationScope.Scene` and the FrameworkKey. Registration updates the metadata even if the System was already registered elsewhere.
- With `initializeSystemsOnEnter`, uninitialized Systems receive `InitSystem(false)`, which avoids moving root objects into `DontDestroyOnLoad`.
- Scene entry initializes the collected hierarchy order, not the manager's priority-sorted order. Priority still controls manager ticks and reverse manager disposal; express strict scene initialization dependencies explicitly.
- `Exit` unregisters owned Systems in reverse manager order only while they still belong to that scene. This manager-direct path calls `OnSceneRuntimeDestroying` and disposes initialized Systems, but it does not call `PMR_BaseSystem.OnUnregisterSystem` or raise `PMR_FrameworkEventCenter.UnregisterSystem`.
- `Exit` destroys every Model owned by that scene name without affecting a same-type Global Model.

Without `ScenesFramework`, a System can still be registered explicitly to the default `Global` path. A scope key does not unload or dispose anything by itself; `ScenesFramework.Exit` provides the scene lifecycle boundary.

`SceneGameObjectRouter` is optional and automatically registers with the accepted first scene runtime in its own Unity Scene, including inactive hierarchy objects. It never uses `Current`, the active scene, or FrameworkKey matching to choose an owner, and never creates a framework. Duplicate frameworks cannot accept a Router. Each runtime accepts only one Router; later candidates are rejected. Discovery during framework Awake and on demand supports either creation order. `GameObjectRouter` exposes `ISceneGameObjectRouter`; `Router`/`GetGameObject`/`TryGetGameObject`, `RegisterGameObject`, `UpdateGameObject`, `UnregisterGameObject`, and `ClearGameObjects` manage mappings only. Missing Routers return null/false or no-op. Targets must stay in the Router's own Scene; destroyed or moved targets are not returned. Routes use ordinal case-sensitive keys, duplicates resolve to null, and generated paths are `FrameworkKey/root/child`. Sources: `Core/Runtime/SceneGameObjectRouter.cs`, `Core/Runtime/PMR_SceneRuntime.cs`, and `Interfaces/ISceneGameObjectRouter.cs`.

In the PF sample project, `StartInterface` owns the persistent `MainFrameWork`, while `ForgeRoom` owns a `ScenesFramework` for its round, time, and customer systems. Ordinary scene MonoBehaviours remain outside the PMR manager.

## System Contract

`PMR_BaseSystem` is a `MonoBehaviour` implementing `ISystem`.

- A `PMR_BaseSystem` component is not registered automatically unless the type has `[RegisterSystem]` or a `PMR_RuntimeRegistry.RegisterSystem` entry. Call `PMR_Framework.RegisterSystem(FrameworkType.Main, system)` or `PMR_Framework.RegisterSystem(FrameworkType.Scene, key, system)` explicitly for untagged placed components. Tagged types are auto-created; `GetSystem` them and do not call `CreateSystem`.
- `GetSystem` and `TryGetSystem` only query by default. Their explicit `initializeIfNeeded: true` overloads call `InitSystem` only for the matched existing instance; `false` has no lifecycle side effects. Cache hits obey the same switch. Missing instances are never created, and Scene single-object queries require a non-empty key instead of matching arbitrary scenes. If that lookup re-enters a System already initializing, the manager returns the in-progress instance and logs a circular-initialization warning instead of calling `InitSystem` again. `InitSystem` also ignores re-entrant calls on the same instance. `HasSystem` is a query-only registration check and supports interface/base-type queries. Default lookups return `Global` systems; scene-owned instances use `ScenesFramework.GetSystem<T>()` or the scope-aware `PMR_SystemMgr`/`MainFrameWork` overloads.
- Built-in systems are explicitly initialized during auto-creation.
- `Priority` is serialized; lower values are inserted earlier. Equal priorities retain registration order.
- `PMR_Framework.RegisterSystem` is the public registration facade. Main registrations use the Global scope; Scene registrations use the configured FrameworkKey. Registration does not enforce one instance per concrete type or scope; scoped type/interface queries return the first matching System in priority order.
- A System opts into framework-driven ticks by implementing `IUpdateSystem`, `ILateUpdateSystem`, or `IFixedUpdateSystem`. Do not add ordinary Unity `Update` methods when framework ordering matters.
- Framework-driven ticks iterate registered Systems without checking `IsInitialized`; registration and initialization must guarantee that tick implementations are ready or internally guarded.
- `IAsyncInitSystem.OnAsyncInit` uses a one-time snapshot of every currently registered implementation, without scope or `IsInitialized` filtering. Async systems are processed sequentially, not concurrently, and later registrations do not join the active batch.
- `OnDestroy` unregisters an already registered System, and unregistration disposes it.

Important source files: `Base/Systems/PMR_BaseSystem.cs`, `Interfaces/ISystem.cs`, `Interfaces/IUpdateSystem.cs`, and `Interfaces/IAsyncInitSystem.cs`.

## Explicit Runtime Metadata

Module-owned static state must not require a direct core-to-module reference. `PMR_RuntimeRegistry.Resetting` is raised after registry clearing when the owning framework is destroyed; modules may subscribe their own cleanup. RoomNet's serializer also resets at Unity `SubsystemRegistration` so disabled domain reload does not retain codecs between Play sessions. This callback does not run for ordinary scene exit.

Core player runtime in `Base`, `Core`, `Interfaces`, and `Utilities` does not read attributes or members through reflection. `[RegisterModel]` / `[RegisterSystem]` / `[RegisterCommand]` discovery is isolated in `AttributeRegistration/`. Register additional metadata from a Bootstrap component before `MainFrameWork.Awake`; `MainFrameWork` runs at a late execution order so scene registration is complete before manager discovery. `PMR_ZeroReflectionBuildValidator` fails the player build when those core folders contain `System.Reflection`, `Activator.CreateInstance`, assembly scanning, attribute discovery, `BindingFlags`, `MakeGenericMethod`/`MakeGenericType`, or `Expression.Compile`. `Type.IsAssignableFrom` and `Type.IsInstanceOfType` are allowed. Optional module Runtime is still scanned and logs a warning; it does not fail the player build.

- `PMR_RuntimeRegistry.RegisterSystem<T>(scope, priority)` defines auto-creation, default scope, and optional priority. A pre-placed component still requires an explicit `PMR_Framework.RegisterSystem` call unless the type is already in the registry from `[RegisterSystem]` or `RegisterSystem<T>`; registry entries are used for framework-created Systems and priority metadata.
- `PMR_RuntimeRegistry.RegisterService`, `RegisterSystemBinding`, and `RegisterInjector` replace runtime `[PMR_Service]` and `[PMR_Inject]` discovery with typed delegates.
- `PMR_RuntimeRegistry.RegisterModel<T>(scope, sceneKey)` defines auto-creation and default owner. `PMR_ModelMgr` still constructs `PMR_BaseModel` subclasses with their public parameterless constructor.
- `PMR_RuntimeRegistry.RegisterFlow<T>` supplies flow metadata returned by `PMR_FlowMetadata`.
- `[RegisterSystem]`, `[RegisterModel]`, and `[RegisterCommand]` are applied into `PMR_RuntimeRegistry` by `AttributeRegistration/PMR_AttributeBootstrap.cs` before `MainFrameWork.Awake`. Tagged Global Systems/Models are created during MainFrameWork init; tagged Scene Systems/Models are created when the matching `ScenesFramework` enters. Tagged Commands are constructed when their host System instance is created. Consumers `Get` tagged Systems/Models and `ExecuteCommand` tagged Commands. Other Attribute types remain metadata for Editor tooling.
- `PMR_RuntimeRegistry.RegisterCommand<TSystem, TCommand>()` is the typed factory equivalent of `[RegisterCommand]`. The host System `new`s each registered Command through that factory.

## Model Contract

`PMR_BaseModel` is a pure C# object implementing `IModel`; Framework ownership controls its managed lifecycle.

- `MainFrameWork` constructs and owns one internal `PMR_ModelMgr`. There is no Model manager singleton or public manager access, and `PMR_BaseModel` does not register itself from its constructor.
- Default MainFrameWork Model APIs address `Global`. `ScenesFramework` Model APIs address that runtime's Scene owner; the MainFrameWork scope overload accepts any entered Scene Framework by scene name. Scene names remain part of Model identity, so concurrently loaded scenes should use unique names.
- Model identity includes contract type, `PMR_RegistrationScope`, and scene name. The same type may have independent Global and Scene instances, and lookups never fall back across owners.
- Types with `[RegisterModel]` are auto-created by the declared owner; consumers query them with `GetModel`/`TryGetModel` and do not call `CreateModel`. `CreateModel<T>` and `TryCreateModel<T>` instantiate an untagged `PMR_BaseModel` subclass and fail when the owner already contains that Model. `GetModel<T>` and `TryGetModel<T>` only query by default; their explicit `initializeIfNeeded: true` overloads may initialize the matched existing Model, including cached interface/base-type lookups. `HasModel<T>` never initializes. The flag never creates Models, changes ownership, or falls back across Global/Scene/scene-key boundaries. The completed object is registered, owned, and initialized by MainFrameWork before being returned. If a lookup re-enters a Model already initializing, the manager returns the in-progress instance and logs a circular-initialization warning instead of calling `InitModel` again. `InitModel` also ignores re-entrant calls on the same instance.
- Directly constructed Models are unmanaged; managed instances must be acquired and destroyed through `MainFrameWork` or `ScenesFramework`. Public `IModel` is a marker contract, and initialization/disposal use an internal lifecycle interface.
- `DestroyModel<T>` removes the owned instance and all of its contract mappings, then disposes it once. Scene exit destroys its Scene Models, and Framework shutdown destroys all remaining Models after Systems.
- Exact type lookup wins; assignable-type lookup is cached per owner.
- `PMR_BaseModel` is a managed state repository. `ModelStorageSkill` is a separate decorator that implements `IModelSkill`, wraps an `IModel`, and provides `Save/Load` methods that forward to `PMR_StorageSystem`, which owns providers and loaded-state application.
- The internal string/object data store is runtime state; confirm serializer behavior before assuming it persists.

Important source files: `Base/Models/PMR_BaseModel.cs`, `Interfaces/IModel.cs`, `Core/Registry/PMR_ModelMgr.cs`, and `Modules/pmr_-storage/Runtime/PMR_StorageSystem.cs` for persistence.

## Command Contract

`BaseCommand` is a pure C# executable operation hosted by a `PMR_BaseSystem`. Tag a Command with `[RegisterCommand(typeof(HostSystem))]`; the attribute also accepts multiple host types, for example `[RegisterCommand(typeof(FirstSystem), typeof(SecondSystem))]`. When each matching System instance is generated (framework factory, `CreateSystem`, or first register/init), the registry constructs a separate Command instance with its public parameterless constructor and hosts it on that System.

- `ICommand` exposes `Execute()` and `Undo()`. `ICommand<T> : ICommand` adds `Execute(T parameter)`; Undo remains parameterless.
- `BaseCommand` (with the `PMR_BaseCommand` naming alias) stores the owning `PMR_BaseSystem` and notifies `OnRegisterCommand`/`OnUnRegisterCommand`.
- `BaseCommand<T> : BaseCommand, ICommand<T>` (alias `PMR_BaseCommand<T>`) requires a typed Execute implementation. Its sealed parameterless `Execute()` throws `InvalidOperationException` instead of substituting `default(T)`. Existing parameterless Commands continue to use `BaseCommand`.
- One concrete Command type maps to one instance per System. A Command tagged to a base System type is also created for derived System instances.
- Lookups (`GetCommand`/`TryGetCommand`/`HasCommand`) and `ExecuteCommand<T>`/`UndoCommand<T>` query that System only. Exact type wins, then the first assignable match in registration order. `ExecuteCommand<TCommand, TParameter>(TParameter parameter)` requires `TCommand : class, ICommand<TParameter>` and calls the registered instance's typed Execute directly, without reflection, implicit registration, or construction. Runtime callers may pass any parameter type; editor input support is not a runtime restriction.
- Commands save the target, parameters, and other state needed by parameterless Undo themselves; the System does not maintain an undo history.
- `[RegisterCommandUndo]` opts ordinary `BaseCommand` subclasses into CLI/editor history. `CliCommandUndo` captures a shallow snapshot after successful execution and calls its `Undo()`; the original hosted Command and its registration version validate the receipt. The snapshot keeps `Owner` but is not a separately registered Command. Explicit `ICliUndoSource` receipts take precedence. Direct System execution still bypasses session history.
- For an untagged Command that should be created on demand, the host System may call `RegisterCommand<T>()`; it reuses the existing instance or constructs and registers one missing instance. Directly executing `new T()` leaves the Command unmanaged and outside the System's ownership, lookup, callbacks, and disposal.
- `DisposeSystem` unregisters remaining Commands after `OnDisposeSystem`.
- Commands stay off the Framework managers. There is no `MainFrameWork.CreateCommand`.

Important source files: [Command bases](../../../Base/Commands/PMR_BaseCommand.cs), [Command interfaces](../../../Interfaces/ICommand.cs), [System implementation](../../../Base/Systems/PMR_BaseSystem.cs), [runtime registry](../../../Core/Registry/PMR_RuntimeRegistry.cs), and [attribute bootstrap](../../../AttributeRegistration/PMR_AttributeBootstrap.cs).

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

Runtime configuration is owned by the concrete component or asset that consumes it. `PMR_AudioSystem` serializes its `PMR_AudioConfig`, `PMR_UISystem` serializes its `PMR_Panel` database, and Storage/RoomNet configuration lives directly on their System components. Auto-created Systems use source defaults; pre-place configured components before `MainFrameWork.Awake` when a project needs asset references or overridden values. RoomNet editor entry is `GameObject/PMR_Framework/RoomNet`, not a separate top-level `PMR` menu.

Module metadata is editor-only. `Editor/PMR_ModuleJsonProtocol.cs` defines the `com.pmr.framework.module` protocol (`1.6.0`), while `Editor/PMR_BaseModule.cs` and `Editor/PMR_ModulePath.cs` support module creation and package discovery. Module JSON keeps identity (`id`/`registryId`/`displayName`), `version` + `frameworkVersion`, representative `codeType`/`codeAssembly`, optional `gitUrl`, `module.dependencies`, and package-manager `summary`/`description`. It does not store docs URL, images, tags, or Unity asset identity. Clone URLs resolve from `module.gitUrl`, then import origin, then the official registry. The framework stores its own URL in `PMR_Framework.GitUrl` and is updated from the package manager toolbar, not as a module row. Module JSON does not configure, install, enable, or disable runtime Systems. The `PMR_Framework/模块/模块编辑器` Config tab lists direct children of `Modules/` as workspaces and recursively scans each workspace, including subfolders, for module JSON.

### Module Dependencies

`module.dependencies` is an ordered list of `{ id, version, optional }` edges declaring that a module requires another module. `version` is a **minimum** requirement compared with `System.Version`; an empty `version` accepts any installed version. `optional: true` turns a missing dependency into a warning instead of a blocker.

Resolution lives in `Editor/PMR_PackageManager/PMR_ModuleDependencyResolver.cs`:

- A dependency `id` matches a package by `moduleId`, then `registryId`, then `packageName`. Installed local instances take precedence over official registry definitions, so a registration is satisfied by its installed local copy.
- `Resolve` returns per-edge state (`Satisfied`, `Missing`, `OptionalMissing`, `VersionMismatch`, `NotApplicable`), the transitive `FullClosure`, the `MissingClosure` that still needs installing, `Cycles`, and `Unresolved`. Only missing/mismatched **required** edges block the owner; unresolvable optional ids are reported separately in `OptionalUnresolved`.
- `FullClosure` and `MissingClosure` are emitted in dependency-first order: a module always appears after the modules it depends on. The walk is post-order and cycle-tolerant, so a cyclic graph terminates and reports the offending ids instead of recursing forever.

`Editor/PMR_PackageManager/PMR_ModuleInstallPlanner.cs` turns a user selection into an install plan. It expands the transitive closure and orders steps dependency-first, so dependencies are cloned before the modules that need them. An already-installed package is recorded in `AlreadyInstalled` and never re-queued, but its dependencies are still walked, because an installed module can be missing a dependency added in a later version. Cycle members are still emitted (in authored order) and reported in `Cycles` rather than silently dropped.

Dependencies are declared in both module instance JSON and official registry rows; `PMR_ModulePackageRegistry` copies registry `dependencies` into the synthesized registration document so both sources resolve identically. Bundle entries may also list `dependencies` (plain id strings), and `PMR_ModuleBundleStore.GetImportableModules` sorts pack entries so a listed dependency imports first.

Keep each module JSON in its owning `Modules/<module>` workspace. The package manager derives `ProjectSettings/PMRModuleCatalog.json` from discovered JSON; do not hand-maintain catalog entries.

Runtime inclusion is controlled by assembly references and explicit registrations. Each installed built-in module owns a `BeforeSceneLoad` registration entry for its Systems; removing or excluding that module removes its registrations.

## Known Naming Traps

- `PMR_UISystem` is the UI module's sole runtime Global System and owns all registered panel instances.
- Runtime callers use the `PMR_UI` facade (`Open`, `Close`, `Get`, `IsOpen`, `GetTop`, `IsTop`, `GetStack`); the manager type is for scene configuration and dependency injection.
- Runtime panel prefabs use `PMR_BasePanel` for identity, lifecycle, and fade configuration.
- The folder is named `pmr_-framework`, including the underscore and hyphen. Do not normalize the path in generated references.
