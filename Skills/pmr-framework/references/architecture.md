# PMR Architecture

## Runtime Flow

`PMR_MainEntry` is the explicit application-level entry component. It requires `PMR_Framework` on the same GameObject, rejects duplicate main entries through `Current`, and raises `Ready` from `Start` after the framework reports `IsInitialized`. It does not bootstrap managers itself.

`PMR_Framework` remains the actual persistent bootstrap, singleton, compatibility entry, and public facade. Projects that place `PMR_Framework` directly continue to work without `PMR_MainEntry`.

1. `PMR_Framework.Awake` establishes the `PMR_MonoSingleton`, calls `DontDestroyOnLoad`, subscribes to Unity scene events, and requires a serialized `PMR_Setting` before initialization can proceed.
2. `Initialize` acquires the Model and System manager singletons according to the setting, then sets `PMR_Framework.IsInitialized` before built-in auto-creation and asynchronous initialization.
3. `PMR_SystemMgr.Initialize` optionally subscribes to framework registration events and discovers loaded `PMR_BaseSystem` components.
4. The framework auto-creates enabled built-in systems as children of the framework object: `PMR_AudioMgr`, `PMR_UIMgr`, `PMR_StorageMgr`, `PMR_NetMgr`, `PMR_LocalNetMgr`, and `PMR_NetworkSync`.
5. Auto-created systems are registered as `Global` and initialized immediately. The manager then runs all `IAsyncInitSystem` implementations sequentially in priority order.
6. Unity `Update`, `LateUpdate`, and `FixedUpdate` are forwarded to systems implementing the matching PMR interfaces.
7. `Shutdown` disposes systems in reverse order, then clears Models.

`PMR_MainEntry.Ready` waits only for `PMR_Framework.IsInitialized`. It therefore signals that synchronous manager setup has started successfully, not that built-ins or all `IAsyncInitSystem` work are complete. Use `PMR_SystemMgr.IsAsyncInitializing` and `AsyncInitProgress`, or a project-owned barrier, when consumers require full asynchronous readiness.

Primary sources:

- `pmr_-framework/Core/PMR_Framework.cs`
- `pmr_-framework/Core/PMR_MainEntry.cs`
- `pmr_-framework/Core/PMR_SceneEntry.cs`
- `pmr_-framework/Core/PMR_Setting.cs`
- `pmr_-framework/Core/PMR_SystemMgr.cs`
- `pmr_-framework/Core/PMR_ModelMgr.cs`

## Scene Ownership

Add one `PMR_SceneEntry` to a scene when its `PMR_BaseSystem` components should be scene-owned rather than global.

- `Start` locates the active framework and waits for it to initialize. It creates neither a framework nor any systems when no framework exists.
- `Enter` collects `PMR_BaseSystem` components from every root in its own scene. `includeInactive` controls whether inactive descendants participate.
- Each collected System is registered with `PMR_RegistrationScope.Scene` and the owning scene name. Registration updates the metadata even if the System was already discovered by `PMR_SystemMgr`.
- With `initializeSystemsOnEnter`, uninitialized Systems receive `InitSystem(false)`, which avoids moving root objects into `DontDestroyOnLoad`.
- `Exit` unregisters owned Systems in reverse order only while they still belong to that scene. Unregistration disposes initialized Systems.

Without `PMR_SceneEntry`, automatic discovery registers scene components through the default `Global` path. Scope metadata does not unload or dispose anything by itself; `PMR_SceneEntry.Exit` provides the scene lifecycle boundary.

In the PF sample project, `StartInterface` owns the persistent `PMR_MainEntry` and `PMR_Framework`, while `ForgeRoom` owns a `PMR_SceneEntry` for its round, time, and customer systems. Ordinary scene MonoBehaviours remain outside the PMR manager.

## System Contract

`PMR_BaseSystem` is a `MonoBehaviour` implementing `ISystem`.

- `Awake` registers the component. Registration alone does not guarantee initialization.
- `GetSystem` and `TryGetSystem` lazily call `InitSystem` if necessary.
- Built-in systems are explicitly initialized during auto-creation.
- `Priority` is serialized; lower values are inserted earlier. Equal priorities retain registration order.
- `RegisterSystem(system)` is the `Global` shorthand. The scoped overload records `PMR_SystemRegistrationInfo` before duplicate detection, so a `PMR_SceneEntry` can reclassify an already discovered System.
- A System opts into framework-driven ticks by implementing `IUpdateSystem`, `ILateUpdateSystem`, or `IFixedUpdateSystem`. Do not add ordinary Unity `Update` methods when framework ordering matters.
- `IAsyncInitSystem.OnAsyncInit` runs after synchronous setup. Async systems are processed sequentially, not concurrently.
- `OnDestroy` unregisters the System, and unregistration disposes it.

Important source files: `Base/PMR_BaseSystem.cs`, `Interfaces/ISystem.cs`, `Interfaces/IUpdateSystem.cs`, and `Interfaces/IAsyncInitSystem.cs`.

## Model Contract

`PMR_BaseModel` is a pure C# object implementing `IModel` and `IDisposable`.

- Its protected constructor registers the concrete runtime type with `PMR_ModelMgr`.
- `GetOrCreateModel<T>` can construct non-public parameterless constructors through `Activator.CreateInstance(type, true)`.
- A Model may be registered under multiple contracts. The manager reference-counts the shared instance and disposes it only after the last registration is removed.
- Exact type lookup wins; assignable-type lookup is cached.
- Initialization must be idempotent. Queries ensure an uninitialized `PMR_BaseModel` is initialized, but constructor-time auto-registration can also invoke `InitModel` before the derived constructor and field initializers have completed. Do not make `OnInitModel` depend on derived initialization order.
- `PMR_BaseModel.Save/Load` requires the storage System. `Load` copies fields declared on the concrete type, then calls `OnLoadComplete`.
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

`PMR_Setting` gates managers and optional built-in systems. `PMR_Inventory` links shared asset databases, currently panel and audio configuration plus UI ownership behavior. Create these project assets explicitly and bind the active instances on the framework entry; this project stores them under `Assets/PMRProjectSettings`, not `pmr_-framework/Configs`.

Do not assume a feature is available because its class exists. Check the serialized Setting and Inventory references used by the active framework prefab or scene object.

## Known Naming Traps

- The framework auto-creates `PMR_UIMgr`, not `PMR_UIKitMgr`. A separate, richer `PMR_UIKitMgr` and `PMR_BasePanel` stack exists but must be acquired and owned explicitly. Inspect project call sites before choosing either API.
- `PMR_UIPanel` is a metadata/fade component; `PMR_BasePanel` is the lifecycle base used by `PMR_UIKitMgr`.
- `enableServerNet` controls `PMR_NetMgr` for HTTP/WebSocket server communication. `enableLocalNet` controls LAN transport and synchronization systems.
- The folder is named `pmr_-framework`, including the underscore and hyphen. Do not normalize the path in generated references.
