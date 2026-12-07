# IL2CPP registration and verification

## Ownership and scope

The framework ships `Analyzers/PMR.RegistrationGenerator.dll` with the `RoslynAnalyzer` label. Keep its `.meta`: it is a compiler tool, excluded from runtime/editor plugin loading. Its location below `PMRFramework.asmdef` applies the generator to core and referencing source assemblies, including game and optional-module assemblies. Source and the reproducible build command live in `Tools~/RegistrationGenerator/`; rebuild with `pwsh -File Tools~/RegistrationGenerator/build.ps1` after changing the generator. Roslyn 3.8 / netstandard2.0 is the compiler-host compatibility target.

The framework maintainer ships that prebuilt DLL; importing users need neither the .NET SDK nor a build-script step. Unity automatically runs the generator and compiles core into `PMRFramework.dll`, preserving the assembly identity and existing module references. The generator itself never merges into core or ships in a Player. IL2CPP converts runtime managed assemblies to native code; do not promise a physical `PMRFramework.dll` in the final game directory.

Core supports Unity 2022.3 LTS and Unity 6 without choosing 2D/3D physics, camera projection, a render pipeline or an input system for consumers. Keep version-dependent Editor APIs guarded and test the complete core Editor assembly as well as runtime. The 2022.3 dependency baseline is Addressables 1.22.3, uGUI 1.0.0 and TMP 3.0.7; Unity 6 uses Editor-compatible Addressables 2.x and uGUI 2.x with bundled TMP. These are tested configurations, not exact-version dependency locks. Optional module compatibility remains a separate contract.

The generator runs against each actual compilation, so target-platform defines, Player-only declarations and assembly boundaries are honored. It emits no project `.cs` assets and does not require an asset-refresh/second-build cycle. Generated types remain in their owning assemblies; core never references a game or optional module.

## Runtime contract

- `[RegisterSystem]`, `[RegisterModel]`, `[RegisterCommand]` and `[RegisterCLICommand]` produce concrete registration calls and direct Model/Command factories. Serialized System priority and Global/Scene keys retain their existing meaning. Models/Commands still require public parameterless constructors.
- A generated `AfterAssembliesLoaded` callback installs a registration provider through `PMR_AotProcessor.Install` before module `BeforeSceneLoad` callbacks and scene Awake. This unified processor replaces callbacks by provider id (assembly name for generated code) and replays them after registry Reset; retain callbacks across domain-reload-disabled Play sessions. `PMR_GeneratedRegistry` forwards old generated entry points to the same processor and owns no separate provider state. Do not move initialization onto a generic type or depend on callback order within the same Unity phase.
- Generated assemblies carry `AlwaysLinkAssembly`, rooting their runtime initialization callbacks without preserving the entire assembly. Factories and typed invokers contain direct code references. Handwritten `[Preserve]` / `link.xml` rules remain necessary for unrelated reflection, external serializers and dynamically selected types.
- IL2CPP Players do not execute assembly-wide attribute scanning or Activator-based attribute factories. Editor/Mono retain reflection compatibility, followed by generated registrations. Explicit registration remains supported.
- CLI metadata (name, aliases, tag, hint and instructions) is emitted as constants. Host binding, direct hosted dispatch and public metadata construction reuse generated declarations. Typed primitive/decimal/string/enum and accessible `CommandParameter` field invokers avoid MethodInfo invocation. `ICliArgumentCommand` retains precedence. Authority, host lifetime, result tracking, async waiting and per-execution Undo still run through the existing session/executor.
- All built-in runtime CLI code, including generated-invoker support and `CLIRuntimeHelper`, stays in core `CLIRunTimeCore/` / `PMRFramework`.

## Unified AOT processor and CLI handler

`Core/Registry/PMR_AotProcessor.cs` owns provider installation/replay and the public `RegisterCli<TCommand>` / `DeclareCli` entry points. Generated CLI registrations use `RegisterCli` with a direct constructor factory and typed invoker. System/Model declarations still populate `PMR_RuntimeRegistry` from those same providers. The internal `CLIRunTimeCore/Registration/CliAotProcessor.cs` handles CLI declarations and direct execution; it adds no second registry. CLI factories use the ordinary command registry, and CLI metadata uses the existing catalog.

AOT tables contain declarations only: types, metadata and deferred factories/invokers, never live System/Model/Command instances. `Install` and reset replay execute declaration callbacks without invoking business factories. Generated `() => new Command()` is a factory declaration; the constructor runs only when the owning host creates its Commands. CLI declaration entries have null `Host` and `Command`; live bindings belong to session resolution. Explicit provider callbacks/factory closures must not construct or capture business instances during declaration.

For explicit CLI registrations, call `PMR_AotProcessor.Install(stableId, Register)` from a rooted non-generic startup callback, and put `RegisterCli` with concrete factories/invokers inside `Register`. `DeclareCli` is for callers that register construction separately. Old `PMR_GeneratedRegistry` entry points forward to the same manager. These APIs do not preserve arbitrary reflected members or restore code already removed by UnityLinker.

`ICliArgumentCommand` parsing takes precedence over typed invokers. IL2CPP Player compilation excludes the default invoker's reflection fallback and CLI attribute metadata fallback; missing static declarations/invokers produce an actionable exception. Editor/Mono retain reflection compatibility. Explicit hosted dispatch already supplies a direct callback and can use minimal metadata without CLI exposure. Session-local `CliInputCommand` entries continue to execute directly with `CliContext`. These paths retain the common authority, host lifetime, async, output and Undo contracts.

`Tests~/CliAot` compiles the shipped generator plus production CLI sources for Mono and `ENABLE_IL2CPP` conditional checks, including reset replay and compatibility forwarding. This is managed verification; it does not replace native Player stripping tests.

## UnityLinker retention chain

The order is **source generation and C# compilation → UnityLinker managed stripping → IL2CPP native conversion**. The generator is a compiler tool; its generated registration code is already inside each managed assembly when UnityLinker runs. Do not confuse execution of the registration callback at Player startup with generation of that callback at compile time.

`AlwaysLinkAssembly` makes UnityLinker inspect an otherwise unreferenced assembly for roots. Its generated `RuntimeInitializeOnLoadMethod` callback is the root, calls `Install(..., Apply)`, and retains the registration provider through the delegate reference. The provider calls `RegisterSystem<T>()` (which supplies the component Type to Unity), direct `new Model()` / `new Command()` factories, and typed CLI calls. These references retain the construction and dispatch paths before IL2CPP runs. `AlwaysLinkAssembly` alone does not preserve every type or member, and registration does not protect unrelated members used only through arbitrary reflection.

To verify this boundary, place registration-only types in an independent assembly with `autoReferenced: false`; neither a scene nor the main test assembly should name its concrete types. Inspect the post-Linker `ManagedStripped` DLL for retained constructors, lifecycle methods and CLI execution, require an unused control type to be absent, then run the native Player to verify creation, execution, cleanup and reset replay. Do not add blanket `preserve="all"` rules to make this check pass.

## Migration and diagnostics

`PMRAOT001` is a warning in Editor/Mono and an error in an IL2CPP Player compilation. It rejects inaccessible attributed concrete types/hosts, missing public constructors, custom RegisterCommand attribute subclasses, ambiguous multiple `ICommand<T>` interfaces, and inaccessible CLI parameter fields. Generic type definitions continue to be excluded as before.

Use accessible internal/public registration types and enclosing types. For a private/protected CLI field, implement `ICliArgumentCommand` to parse and assign inside the Command, or expose an internal field. Custom registration attribute behavior cannot be inferred from its constructor: use the standard attributes or explicit registration. These checks deliberately fail the build instead of shipping a partially registered game. They do not promise support for arbitrary runtime-created generic combinations.

`PMR_AotBuildValidator` checks the compiled generator protocol before an IL2CPP build. Keep the analyzer DLL and label; precompiled attributed runtime DLLs must be rebuilt with the generator or migrated to explicit registrations and explicit CLI metadata/invokers. The generator cannot rewrite an already compiled DLL. Use the unified processor entry points above for explicit CLI declarations; callers own the concrete references needed for AOT.

## Verification

Distinguish IL2CPP Player **C# compilation**, Mono Player execution, and native IL2CPP Player build/execution. Only the last confirms an IL2CPP executable. Windows IL2CPP additionally needs the Unity platform module and native toolchain; Android/iOS need their own target-player tests. Use an isolated verification project so the consuming project's scenes, dependencies and build settings stay intact; remove task-only fixtures and build artifacts after verification.

Verified Windows x64 configurations used High managed stripping and non-Development builds:

| Editor | Dependencies | Completed checks |
| --- | --- | --- |
| 2022.3.62f1 | Addressables 1.22.3, uGUI 1.0.0, TMP 3.0.7 | 18 Player checks in 2D; 26 Player checks plus post-Linker inspection in 3D |
| 6000.5.3f1 | Addressables 2.11.2, uGUI 2.5.0 with bundled TMP | 26 Player checks plus post-Linker inspection in 3D |

Both configurations compiled the complete framework runtime and Editor assemblies. Post-Linker inspection confirmed registration-only types and constructors survived while an unused control type was stripped; the main Player assembly had no reference to the registration-only assembly. Temporary verification code and isolated projects are not distributed with the framework.

The current unified `PMR_AotProcessor` / `CliAotProcessor` and `PMR_Setting` were also verified on Unity 2022.3.62f1 with Addressables 1.22.3, uGUI 1.0.0 and TMP 3.0.7. Complete Runtime/Editor compilation and isolated settings Write/Read checks passed, including real PlayerSettings changes, serialized editing/Undo, wrong-target rejection and fresh-process persistence. The legacy API stub checks passed 42 assertions; they supplement, rather than substitute for, this Editor run.

A separate Windows x64 IL2CPP non-Development Player with High stripping passed a focused current-processor smoke check: declaration registration constructed no business instances; a registration-only assembly (`autoReferenced: false`) supplied Global System/Model/Command creation; CLI alias/typed argument dispatch, Undo and System/Model disposal worked. Post-Linker inspection retained the required constructors, lifecycle methods, generated provider and CLI implementation while removing an unused control type; the main test assembly had no reference to the registration-only assembly. This focused run does not repeat the complete historical 18/26-check matrices above or certify current Android/iOS/macOS/WebGL native builds.

For Unity 2022.3 compatibility, preserve the guarded `BuildTargetGroup` backend/stripping path; 2023.1+ uses `NamedBuildTarget`. Keep assembly enumeration on `AppDomain.CurrentDomain.GetAssemblies()` before Unity 6.6. In `Core/Runtime/PMR_Framework.cs`, guard the no-sort-parameter `FindObjectsByType<T>(FindObjectsInactive)` overload with `UNITY_6000_4_OR_NEWER`: Unity 6.0–6.3 still requires `FindObjectsSortMode`, while 6.4+ deprecates it. Preserve the older discovery branch for Unity 2022.3 and include inactive placed Systems on every branch. Shared runtime flags use Unity platform symbols and `Debug.isDebugBuild`. Do not use a Unity 6-only dependency manifest as the 2022.3 baseline.

Test High stripping with Global/Scene creation and cleanup, CLI metadata/aliases, primitive/enum/field/custom arguments, invalid input, async completion, Undo, and shutdown/recreation. Optional-module codecs, serializers and SDKs require their own tests. For performance, compare identical target builds, hardware and stripping/code-generation options; record startup-to-Ready, frame CPU/GC, code/package size and build time. Passing compilation or functional checks alone establishes no speedup.

Event center registration follows the same declaration-only provider path: `[RegisterEventCenter]` emits an explicit factory with direct concrete construction. Runtime repositories create a separate instance per matching owner before Models/Systems initialize. The Events harness compiles the shipped generator and verifies factory declaration, key filtering, construction and cleanup; native IL2CPP event-center execution still requires a Player check.
