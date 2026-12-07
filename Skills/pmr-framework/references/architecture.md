# PMR Architecture

## Runtime Flow

`MainFrameWork` is the explicit application-level entry component and public framework facade. It is the persistent singleton, creates managers and registers placed declared Global Systems, and raises `Ready` after synchronous setup. It is the only global framework entry.

Each `ScenesFramework` is a scene-level entry. It owns Systems and Models for its containing Scene and delegates lifecycle work to the framework. Different Unity Scenes may each have one framework. Within the same Scene, preserve the already registered framework; before registration, select the first hierarchy match including inactive objects. Other components in that Scene are warned and ignored on registration, never replacing or destroying the accepted framework. `ScenesFramework.Current` and `MainFrameWork.ActiveSceneFramework` return the first match across loaded Scenes without warning, not the most recently entered or Unity active-scene framework. Use `ScenesFramework.GetSceneFrameworks()` or `MainFrameWork.SceneFrameworks` for the loaded list containing at most one framework per Scene; `SceneRuntimes` remains the registered-runtime collection.

1. `MainFrameWork.Awake` establishes the `PMR_MonoSingleton`, calls `DontDestroyOnLoad`, subscribes to Unity scene events, and initializes without a project-wide configuration asset.
2. `Initialize` discovers placed declared System components (including inactive ones), then creates the global service container, one framework-owned `PMR_RuntimeScheduler`, and Model/System managers sharing that scheduler. It sets `MainFrameWork.IsInitialized` only after all synchronous services, Models and Systems have initialized successfully, before starting the asynchronous batch.
3. Internal `PMR_SystemMgr` owns ordered registration and lookup; lifecycle calls delegate to the scheduler. Neither manager exposes a consumer entry point or subscribes to registration events for mutation. Consumers use the Global facade or an explicit scene framework.
4. `PMR_RuntimeRegistry` applies explicitly registered services, injectors, System bindings, and System factories. The bundled compiler generator turns registration attributes into per-assembly factories and installs them at `AfterAssembliesLoaded`, before `MainFrameWork.Awake`. `PMR_AttributeBootstrap` retains reflection compatibility in Editor/Mono and replays generated providers after registry Reset; IL2CPP skips scanning. The framework only registers existing declared System components; declarations never create missing Global or Scene Systems. It still creates each missing registered Global Model in the Model manager. See [AOT registration](aot.md).
5. The framework registers Global System instances with the service container, injects them, and dispatches initialization through the scheduler in manager order. The scheduler runs registered, initialized `IAsyncInitSystem` implementations sequentially from a priority-ordered snapshot.
6. Framework Unity `Update`, `LateUpdate`, and `FixedUpdate` enter the scheduler, which forwards to initialized, still-registered Systems implementing the matching PMR interfaces. Each phase has a reusable snapshot; removed/destroyed targets are skipped and new registrations join the next invocation of that phase.
7. `Shutdown` stops its async coroutine and invalidates progress callbacks, disposes Systems in reverse order through the scheduler, then clears Models.

Dispatch ownership is `MainFrameWork / ScenesFramework → PMR_RuntimeScheduler → System / Model`. The framework entry components own Unity notifications; neither business base declares Unity message hooks and no per-System lifecycle companion is attached. Declared components are discovered during framework startup, scene load and scene entry. System and Model initialization/disposal interfaces are internal. Keep business code in PMR hooks and tick interfaces, without Unity message overrides or direct lifecycle calls. System components retain Inspector/scene serialization. Use framework CreateSystem or explicit registration for runtime additions; AddComponent alone does not register a System after owner startup. Initialization cycles return the in-progress instance; disposal during initialization is deferred until the hook exits, and recursive disposal is ignored.

`MainFrameWork.Ready` fires from Start only after synchronous startup succeeds; failed startup never signals readiness. `IsReady` becomes false when the framework shuts down. Synchronous readiness does not imply that all `IAsyncInitSystem` work is complete. Use `MainFrameWork.Instance.Scheduler.IsAsyncInitializing` and `AsyncInitProgress`, or a project-owned barrier, when consumers require asynchronous readiness.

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
- With initializeSystemsOnEnter enabled, scene entry initializes `systemManager.GetSystems(Scene, FrameworkKey)` in manager order (lower Priority first; equal Priority retains registration order). Hierarchy discovery does not define initialization order. Source: `Core/Runtime/PMR_SceneRuntime.cs`, `Core/Registry/PMR_SystemMgr.cs`.
- `Exit` unregisters owned Systems in reverse manager order only while they still belong to that scene. The scheduler calls `OnSceneRuntimeDestroying`, then the common unregistration path removes the registration, invokes `OnUnregisterSystem`, disposes the System, and raises `PMR_FrameworkEventCenter.UnregisterSystem` once.
- `Exit` destroys every Model owned by that scene name without affecting a same-type Global Model.

Without `ScenesFramework`, a System can still be registered explicitly to the default `Global` path. A scope key does not unload or dispose anything by itself; `ScenesFramework.Exit` provides the scene lifecycle boundary.

`SceneGameObjectRouter` is optional and automatically registers with the accepted first scene runtime in its own Unity Scene, including inactive hierarchy objects. It never uses `Current`, the active scene, or FrameworkKey matching to choose an owner, and never creates a framework. Duplicate frameworks cannot accept a Router. Each runtime accepts only one Router; later candidates are rejected. Discovery during framework Awake and on demand supports either creation order. `GameObjectRouter` exposes `ISceneGameObjectRouter`; `Router`/`GetGameObject`/`TryGetGameObject`, `RegisterGameObject`, `UpdateGameObject`, `UnregisterGameObject`, and `ClearGameObjects` manage mappings only. Missing Routers return null/false or no-op. Targets must stay in the Router's own Scene; destroyed or moved targets are not returned. Routes use ordinal case-sensitive keys, duplicates resolve to null, and generated paths are `FrameworkKey/root/child`. Sources: `Core/Runtime/SceneGameObjectRouter.cs`, `Core/Runtime/PMR_SceneRuntime.cs`, and `Interfaces/ISceneGameObjectRouter.cs`.

In the PF sample project, `StartInterface` owns the persistent `MainFrameWork`, while `ForgeRoom` owns a `ScenesFramework` for its round, time, and customer systems. Ordinary scene MonoBehaviours remain outside the PMR manager.

## System Contract

Business callers may use `MainFrameWork.Call<TSystem>(Action<TSystem>)` or `Query<TSystem,TResult>(Func<TSystem,TResult>)`; explicit lambda parameter types allow both Query generics to be inferred. `ScenesFramework` provides the same APIs for its owner. Scheduler dispatch pushes/restores `PMR_RuntimeContext`, requires that the existing target is already initialized and registered in the requested owner. Missing/not-ready targets throw from Call/Query or return false from TryCall/TryQuery; callback exceptions always propagate. These APIs run synchronously and do not create Command Undo receipts. Protected System `GetLocalSystem<T>`/`GetLocalModel<T>` use the owner bound during registration, so scene business does not accidentally query Global state and disposal can still access its Models.

`PMR_BaseSystem` is a `MonoBehaviour` implementing `ISystem`.

- A `PMR_BaseSystem` component is not registered automatically unless the type has `[RegisterSystem]` or a `PMR_RuntimeRegistry.RegisterSystem` entry. Call `PMR_Framework.RegisterSystem(FrameworkType.Main, system)` or `PMR_Framework.RegisterSystem(FrameworkType.Scene, key, system)` explicitly for untagged placed components. Place declared types in a scene/prefab before startup; missing components remain absent. Use `CreateSystem` only when explicitly requesting a runtime instance.
- `GetSystem` / `TryGetSystem` / `HasSystem` only query registration, including interface/base-type and cached lookups. They never initialize or create. MainFrameWork addresses Global only; a selected ScenesFramework addresses its FrameworkKey only. `InitializeSystem<T>()` explicitly initializes an existing target through the scheduler and returns whether that registration is synchronously ready; recursive initialization returns false without re-entering the hook. Lookup has no initialization flags or Global-facade scope/key overloads. Protected `GetLocalSystem<T>()` / `GetLocalModel<T>()` use the current System's bound registration, independent of ambient context, `Current`, and Unity active scene, including during disposal.
- Placed declared Systems are initialized by their owner during startup/entry; explicit `CreateSystem` also initializes its new instance.
- Public `MainFrameWork.InitializeSystem<T>()` / `InitializeModel<T>()` first require the Global framework's `IsInitialized`. It becomes true only after synchronous Global assembly finishes, so these APIs return false inside the initial Global `OnInitSystem` / `OnInitModel` and cannot force a startup dependency to initialize early. `ScenesFramework` variants instead require `entered` and an initialized Global framework; Scene entry sets `entered` before initializing its Models and Systems. Keep queries separate from readiness and leave initial Global ordering to framework assembly. Verify the guards in `Core/Runtime/PMR_Framework.cs` and `Core/Runtime/PMR_SceneRuntime.cs` before recommending dependency initialization from a hook.
- `Priority` is serialized; lower values are inserted earlier. Equal priorities retain registration order.
- `PMR_Framework.RegisterSystem` is the public registration facade. Main registrations use the Global scope; Scene registrations use the configured FrameworkKey. Registration does not enforce one instance per concrete type or scope; scoped type/interface queries return the first matching System in priority order.
- A System opts into framework-driven ticks by implementing `IUpdateSystem`, `ILateUpdateSystem`, or `IFixedUpdateSystem`. Do not add ordinary Unity `Update` methods when framework ordering matters.
- Framework-driven ticks require `IsInitialized` and current registration. Unity `enabled`/active state does not control PMR lifetime. Each phase uses its own snapshot; register/unregister operations inside a callback cannot shift the active iteration.
- `IAsyncInitSystem.OnAsyncInit` uses a one-time registration snapshot. Only still-registered, initialized implementations run; scope is not filtered. Async Systems are processed sequentially, not concurrently, and later registrations do not join the active batch. Shutdown cancels the framework-owned coroutine and invalidates old progress callbacks.
- The scheduler prunes destroyed components before the next dispatch, including inactive objects and destruction of just the System component. Unregistration disposes once and clears Commands. Cleanup continues across individual disposal failures before reporting the aggregate. Scene exit and framework shutdown dispose through the same manager/scheduler ownership path; public `ISystem` does not expose init/dispose entry points.

Important source files: `Base/Systems/PMR_BaseSystem.cs`, `Interfaces/ISystem.cs`, `Interfaces/IUpdateSystem.cs`, and `Interfaces/IAsyncInitSystem.cs`.

## Lifecycle Failure Handling

- Failed synchronous Global initialization runs shutdown rollback, leaves `IsInitialized` false, removes manager/service access, and destroys only System GameObjects created by that framework. Placed scene objects remain intact. Scene entry rolls back its Systems, Models, services, generated System objects, and both runtime registries without shutting down Global or another Scene.
- Each base marks resource ownership before entering initialization. A failed hook invokes its disposal hook once, clears Command receipts/registrations or Model Data, and resets reentrancy flags. Disposal hooks must accept partial initialization. A later explicit initialization starts a new lifecycle; failures are never retried automatically. Failed newly registered Models lose their mappings; an explicitly deferred existing Model remains available for explicit retry.
- System unregistration attempts the unregister hook, disposal, and notification independently. Manager cleanup finishes all snapshotted targets. Scene exit and Global shutdown continue across failure boundaries and release their registrations/services before reporting errors. Repeated cleanup does not repeat failed disposal hooks.
- `Core/Runtime/PMR_LifecycleErrors.cs` collects cleanup failures with operation/type or scope context and preserves original exceptions as inner exceptions. Explicit cleanup throws AggregateException after completion. An initialization failure is rethrown with its original stack when rollback succeeds; rollback errors are combined with the initialization error. Unity OnDestroy boundaries finish cleanup, release framework singleton/event bindings, then log the resulting error.
- This contract concerns synchronous initialization and resource cleanup. Business callbacks, frame callbacks, and the existing asynchronous initialization batch retain their exception propagation semantics.

## Explicit Runtime Metadata

Module-owned static state must not require a direct core-to-module reference. `PMR_RuntimeRegistry.Resetting` is raised after registry clearing when the owning framework is destroyed; modules may subscribe their own cleanup. RoomNet's serializer also resets at Unity `SubsystemRegistration` so disabled domain reload does not retain codecs between Play sessions. This callback does not run for ordinary scene exit.

`[RegisterModel]` / `[RegisterSystem]` / `[RegisterCommand]` discovery lives in `AttributeRegistration/` and writes declarations to the runtime registry. Register additional metadata from a Bootstrap component before `MainFrameWork.Awake`; `MainFrameWork` runs at a late execution order so scene registration is complete before manager discovery.

- `PMR_RuntimeRegistry.RegisterSystem<T>(scope, priority)` declares the owner and optional priority of existing components, without creating or attaching anything. A pre-placed component still requires an explicit `PMR_Framework.RegisterSystem` call unless the type is already in the registry from `[RegisterSystem]` or `RegisterSystem<T>`; registry entries drive placed-component discovery and priority metadata; runtime creation requires an explicit `CreateSystem` call.
- `PMR_RuntimeRegistry.RegisterService`, `RegisterSystemBinding`, and `RegisterInjector` replace runtime `[PMR_Service]` and `[PMR_Inject]` discovery with typed delegates.
- `PMR_RuntimeRegistry.RegisterModel<T>(scope, sceneKey)` defines auto-creation and default owner. Its typed factory and the manager's typed Create path first try `RegisterModelFactory<T>`, then fall back to `new T()`; their `new()` constraint still requires a public parameterless constructor. Generated attribute registrations use direct constructor factories, preserving the attribute path's separate factory semantics; Editor/Mono reflection remains a compatibility fallback. Ordinary Models need no additional factory registration.
- `PMR_RuntimeRegistry.RegisterFlow<T>` supplies flow metadata returned by `PMR_FlowMetadata`.
- `[RegisterSystem]`, `[RegisterModel]`, and `[RegisterCommand]` are applied into `PMR_RuntimeRegistry` by generated providers before `MainFrameWork.Awake`, with an Editor/Mono reflection fallback. Declared Global System components are discovered during MainFrameWork init and declared Scene components when the matching `ScenesFramework` enters; missing Systems are never created. Tagged Models are still created by their owner during startup/entry. Tagged Commands are constructed when their host System instance is created. Consumers `Get` tagged Systems/Models and `ExecuteCommand` tagged Commands. Other Attribute types remain metadata for Editor tooling.
- `PMR_RuntimeRegistry.RegisterCommand<TSystem, TCommand>()` is the typed factory equivalent of `[RegisterCommand]`. The host System `new`s each registered Command through that factory.

## Model Contract

`PMR_BaseModel` is a pure C# object implementing `IModel`; Framework ownership controls its managed lifecycle.

- `MainFrameWork` constructs and owns one internal `PMR_ModelMgr`. There is no Model manager singleton or public manager access, and `PMR_BaseModel` does not register itself from its constructor.
- MainFrameWork Model APIs address `Global` only. ScenesFramework Model APIs address that explicit runtime's FrameworkKey. Concurrent scene frameworks require unique keys; scene display names do not choose an API target.
- Model identity includes contract type, `PMR_RegistrationScope`, and FrameworkKey. The same type may have independent Global and Scene instances, and lookups never fall back across owners.
- Types with `[RegisterModel]` are created and initialized by their declared owner; consumers query them and do not call `CreateModel`. `CreateModel<T>` / `TryCreateModel<T>` create an untagged Model and fail if it already exists in the owner. `GetModel` / `TryGetModel` / `HasModel` never initialize or create, including cached interface/base-type lookups. `InitializeModel<T>()` explicitly initializes an existing instance and returns whether it is ready and still managed by that owner. Circular explicit initialization returns false without re-entering the hook; pure lookup may return the in-progress instance.
- Directly constructed Models are unmanaged; managed instances must be acquired and destroyed through `MainFrameWork` or `ScenesFramework`. Public `IModel` is a marker contract, and initialization/disposal use an internal lifecycle interface.
- `DestroyModel<T>` removes the owned instance and all of its contract mappings, then disposes it once. Scene exit destroys its Scene Models, and Framework shutdown destroys all remaining Models after Systems.
- Exact type lookup wins; assignable-type lookup is cached per owner.
- `PMR_BaseModel` is a managed state repository. `ModelStorageSkill` is a separate decorator that implements `IModelSkill`, wraps an `IModel`, and provides `Save/Load` methods that forward to `PMR_StorageSystem`, which owns providers and loaded-state application.
- The internal string/object data store is runtime state; confirm serializer behavior before assuming it persists.
- Optional Slots are owned separately from Data. `DigSlot<TSlot>()` returns `SlotPosition<TSlot>` with LoadAsync/GetSlot/TryGetSlot/Release; property/field based Slots inherit PMR_BaseSlot. Model readiness never waits for Slot loading, including loads started in synchronous OnInitModel. Position weakly resolves its owning Model and does not retain the Slot. Fill invalidates immediately, cancels the caller and drains in-flight loading before OnFill/owned-lease cleanup. Property Slots are not pooled; successfully filled legacy BaseSlot<TData> instances may be reused. Failed cleanup is not retried/reused. Model rollback/disposal cleans Slots even after hook errors. Editor Undo restores the original logical handle with independent load/release state only within the same Model lifecycle. See [Slot contracts](../../../Base/Models/Slots.md).

Important source files: `Base/Models/PMR_BaseModel.cs`, `Interfaces/IModel.cs`, `Core/Registry/PMR_ModelMgr.cs`, and `Modules/pmr_-storage/Runtime/PMR_StorageSystem.cs` for persistence.

## Command Contract

`BaseCommand` is a pure C# executable operation hosted by a `PMR_BaseSystem`. Tag a Command with `[RegisterCommand(typeof(HostSystem))]`; the attribute also accepts multiple host types, for example `[RegisterCommand(typeof(FirstSystem), typeof(SecondSystem))]`. When each matching System instance is generated (framework factory, `CreateSystem`, or first register/init), the registry constructs a separate Command instance with its public parameterless constructor and hosts it on that System.

- `ICommand` exposes `Execute()` and `IsReadOnly`; `ICommand<T>` adds typed `Execute(T)`. Reversal is optional per execution, never a mandatory method on every Command.
- `BaseCommand` (alias `PMR_BaseCommand`) stores `Owner` and registration callbacks. `BaseCommand<T>` (alias `PMR_BaseCommand<T>`) adds typed execution; its parameterless entry throws rather than supplying default(T).
- One concrete Command type maps to one instance per System. A Command tagged to a base System type is also created for derived System instances. Lookup stays local: exact type first, then the first assignable match.
- System `ExecuteCommand` and `ExecuteCommandAsync`, CLI and editor all invoke `CommandExecutor`. It guards the reusable instance, validates host/version, waits for `IAsyncCommand.Completion`, reads optional `ICommandStatus`, and transfers a successful execution's receipt.
- Every BaseCommand can call `RegisterUndo(Func<bool>)` during managed execution. Capture this execution's exact target, old values or delta in locals. No command cloning, Undo overrides or registration attributes are involved. Typed CLI helpers forward their host callback to this same API.
- `CommandHistory<TContext>` retains at most five successful mutations with Undo receipts per originating channel; System owns its own history. `UndoCommand()` reverses its latest receipt; `UndoCommand<T>()` requires the latest recorded type to match and never skips a recorded receipt. Read-only commands and executions without callbacks do not enter history, evict older receipts or block earlier Undo. Failed/rejected reversals retain their entry; successful reversals consume it once. Disposal/reset/eviction releases callbacks without reversing state.
- Execution failure, cancellation and stale host completion release receipts. Unregister/re-register invalidates earlier receipts. Async System calls must use `ExecuteCommandAsync`; synchronous execution rejects them before mutation. Shared command guards reject concurrent execution and Undo reentry across channels.
- For an untagged Command that should be created on demand, the host System may call `RegisterCommand<T>()`; it reuses the existing instance or constructs and registers one missing instance. Directly executing `new T()` leaves the Command unmanaged and outside the System's ownership, lookup, callbacks, and disposal.
- `DisposeSystem` unregisters remaining Commands after `OnDisposeSystem`.
- Commands stay off the Framework managers. There is no `MainFrameWork.CreateCommand`.

Important source files: [Command bases](../../../Base/Commands/PMR_BaseCommand.cs), [Command interfaces](../../../Interfaces/ICommand.cs), [System implementation](../../../Base/Systems/PMR_BaseSystem.cs), [runtime registry](../../../Core/Registry/PMR_RuntimeRegistry.cs), and [attribute bootstrap](../../../AttributeRegistration/PMR_AttributeBootstrap.cs).

## Event Contract

`PMR_Event` and `PMR_Event<T>` implement `IPMR_Event` and hold unique UnityAction listeners. Standalone instances remain supported. Managed business centers derive from `PMR_EventCenter`; create named instance events in the constructor with `CreateEvent` (or `OwnEvent` for custom event types). External code can use center HasEvent, Register / UnRegister (including generic and finite-count overloads), and Invoke / Invoke<T> by event key without exposing event instances. Register/Invoke require a bound center; late unsubscribe after release is a no-op. Only owned events participate in center cleanup and diagnostics. Do not share an event instance across centers.

- `[RegisterEventCenter]` / `(FrameworkType.Main)` declares Global ownership; `(FrameworkType.Scene, optionalKey)` declares one instance per matching Scene framework. The runtime registry, Editor/Mono discovery and shipped AOT generator support this declaration. Factories run before that owner's Models/Systems initialize.
- `MainFrameWork` and a specified `ScenesFramework` expose exact-type Get/TryGet/Has, Create/TryCreate, Register(instance) and Destroy APIs. Global lookup never falls back to Scene; Scene lookup never falls back to Global or another Scene. Create accepts only untagged types. Declare factories before startup; instance registration requires an available owner and is not queued.
- Scene exit clears only that owner's centers after System/Model disposal; Global shutdown clears remaining Scene owners and then its own centers. A center has one owner, cannot move owners, and cannot be registered after release. Scene re-entry creates fresh declared instances.
- Clear removes listeners and resets invocation counts. Clearing/unregistering during dispatch skips removed callbacks. Dispatch owns an independent cached snapshot at each recursive depth, catches listener exceptions and continues other listeners. `Register(listener, triggerCount)` consumes a finite count before callback execution so recursive one-shot listeners run once.
- Destroyed Unity object targets are removed automatically. Shorter-lived subscribers should still UnRegister explicitly, especially from Global centers. Event recording defaults off and only includes owned events of currently registered centers.
- Editor-only `IPMR_EventCallerDiagnostics.GetCallers()` exposes recorded Invoke call sites, bounded to 64 per event. Only the Record button enables counting/capture; Stop/close stops it. Release disables event eligibility and clears history. UNITY_EDITOR guards remove diagnostics, subscriber snapshots and counters from ordinary Player builds. PMR_EVENT_DIAGNOSTICS is reserved for test harnesses. The panel also analyzes compiled code relationships in Edit Mode without constructing centers or calling business code.
- Event statistics and Debug AI inspect actual managed instances with Global/Scene keys and owner-prefixed IDs. Scope/scene filters select managed events; legacy static event declarations remain visible in unfiltered queries. The static `PMR_FrameworkEventCenter` remains the lifecycle notification hub.

See [event center API and examples](../../../Base/Events/EventCenters.md). Persistent state belongs in a Model.

## Configuration and Assets

Project packaging policy is editor-only: `PMR_Setting` stores independent platform templates in `ProjectSettings/PMR_Setting.asset`, defaults to Windows x64, and delegates native-setting writes to separate `Editor/Build/Platforms` processors through `PMR_BuildPolicy`. Apply before building; the build callback validates without changing compilation settings. Runtime `Core/Platform/PMR_Environment` uses Unity compilation symbols and does not read this policy. See [project build settings](../../../Editor/Build/README.md).

Runtime configuration is owned by the concrete component or asset that consumes it. `PMR_AudioSystem` serializes its `PMR_AudioConfig`, UI Systems serialize their screen Canvas and load registered panel Prefabs through Addressables into owner-local UIModels, and Storage/RoomNet configuration lives directly on their System components. Auto-created Systems use source defaults; pre-place configured components before `MainFrameWork.Awake` when a project needs asset references or overridden values. RoomNet editor entry is `GameObject/PMR_Framework/RoomNet`, not a separate top-level `PMR` menu.

Module metadata is editor-only. `Editor/Modules/PMR_ModuleJsonProtocol.cs` defines the `com.pmr.framework.module` protocol (`1.6.0`), while `Editor/Modules/PMR_BaseModule.cs` and `Editor/Modules/PMR_ModulePath.cs` support module creation and package discovery. Module JSON keeps identity (`id`/`registryId`/`displayName`), `version` + `frameworkVersion`, representative `codeType`/`codeAssembly`, optional `gitUrl`, `module.dependencies`, and package-manager `summary`/`description`. It does not store docs URL, images, tags, or Unity asset identity. Clone URLs resolve from `module.gitUrl`, then import origin, then the official registry. The framework stores its own URL in `PMR_Framework.GitUrl` and is updated from the package manager toolbar, not as a module row. Module JSON does not configure, install, enable, or disable runtime Systems. The `PMR_Framework/模块/模块编辑器` Config tab lists direct children of `Modules/` as workspaces and recursively scans each workspace, including subfolders, for module JSON.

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
