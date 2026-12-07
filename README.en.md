<p align="center">
  <img src="https://gitee.com/PXY2333/pmr_-framework/raw/master/Branding/PMR_Logo.svg" alt="PMR Framework logo" width="128" height="128">
</p>

<h1 align="center">PMR Framework</h1>

<p align="center"><strong>v2.0.0</strong> · Layered Unity framework for authoring and runtime</p>

<p align="center">
  <a href="https://gitee.com/PXY2333/pmr_-framework/blob/master/README.md">简体中文</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/blob/master/README.en.md" aria-current="page">English</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/wikis/Home">Wiki (Chinese)</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/wikis/index">AI reading guide</a>
</p>

**PMR (Per Module Revolution)** provides business layers, Global / Scene lifecycles, command execution and Undo, and runtime debugging tools for Unity. Configure scenes and assets in the editor; the framework assembles and manages business instances at runtime.

Supports Unity 2022.3 LTS and Unity 6 for both 2D and 3D projects. The core leaves camera projection, physics, render pipeline, and input system choices to the project. See [IL2CPP verification](Skills/pmr-framework/references/aot.md#verification) for the verified versions and scope.

## Core capabilities

| Capability | Purpose |
| --- | --- |
| System / Model / Command / Event | Systems organize flows, Models hold state, Commands perform operations, Events notify changes |
| Global / Scene ownership | Initialize, update, and dispose persistent and scene-owned objects |
| Commands and CLI | Reuse operations across business code, debug panels, and text input, with per-execution Undo |
| Runtime debugging | Inspect Systems, view live Model Slot data, examine events, and execute commands |
| Graph and editor foundations | Extend business graphs, data windows, Inspectors, and node editors |
| Utilities | Pools, mailboxes, collections, service containers, and scene object routing |

Install optional UI, audio, storage, and networking capabilities as needed; each module owns its README. The built-in CLI and `CLIRuntimeHelper` ship with the core.

## Recommended workflow

1. Assign each business module's configuration, Model state, System/Command operations and event centers, with explicit Global / Scene ownership.
2. Prefer `PMR_EventCenter` for new shared business notifications: define named events with `CreateEvent` in its constructor, declare registration before startup, and acquire the instance through MainFrameWork or a specific ScenesFramework.
3. Reuse one business path for UI, gameplay and CLI: validate → update the Model → publish the change. Successful Undo also notifies after restoration; give each change one publisher.
4. Subscribe for the Panel/View's active lifetime. On open, subscribe then query current state; on close or pooling, unsubscribe from the same center. Reacquire Scene centers after re-entry.
5. Verify execution, rejection, Undo, reopening and Scene exit/re-entry. Inspect actual subscriptions in Event statistics; explicitly start recording for observed counts and callers.

Use explicit System/Command calls for required work and return values. Events announce completed facts; Models retain authoritative state. See the [project workflow](Skills/pmr-framework/references/game-development-workflow.md) for planning and delivery, and the [business loop](Skills/pmr-framework/references/workflows.md#recommended-business-loop) for code recipes.

<a id="getting-started"></a>

## Getting started

### 1. Set up the framework

1. Place the framework directory under your project's `Assets`, preserving `.meta` files.
2. Install Addressables, uGUI, and TextMeshPro through Unity Package Manager. Unity 6 includes TMP in uGUI; import TMP Essential Resources when prompted.
3. Reference `PMRFramework` from business asmdefs. Editor extensions also reference `PMRFrameworkEditor`; consumers of optional modules reference their assemblies.
4. In the startup scene, select `GameObject > PMR_Framework > MainFrameWork` and save. Keep one global entry point; it persists across scenes.

| Unity version | Core dependency configuration |
| --- | --- |
| 2022.3 LTS | Addressables 1.22.3, uGUI 1.0.0, TextMeshPro 3.0.7 |
| Unity 6 | Addressables 2.x and uGUI 2.x supported by the selected Editor; TMP is included in uGUI |

These are verification baselines, not exclusive package requirements. Unity automatically compiles the imported core into `PMRFramework.dll`; existing business and module asmdefs continue to reference `PMRFramework`.

### 2. Define state and business logic

Save these scripts separately in your business directory.

`PlayerModel.cs`:

```csharp
using PMR;
using PMR_Model;

[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
}
```

`PlayerSystem.cs`:

```csharp
using PMR;

[RegisterSystem(FrameworkType.Main)]
public sealed class PlayerSystem : PMR_BaseSystem
{
    public int CurrentCoins => GetLocalModel<PlayerModel>()?.Coins ?? 0;

    public bool TryAdjustCoins(int amount)
    {
        var model = GetLocalModel<PlayerModel>();
        if (model == null) return false;

        long next = (long)model.Coins + amount;
        if (next < 0 || next > int.MaxValue) return false;
        model.Coins = (int)next;
        return true;
    }
}
```

Attach `PlayerSystem` to a GameObject in the startup scene and configure its Inspector references. `RegisterSystem` declares ownership and registers existing components; it never creates a missing System. The framework still creates `PlayerModel` automatically. Wait for `MainFrameWork.Current != null && MainFrameWork.Current.IsReady` before calling:

```csharp
MainFrameWork.Call<PlayerSystem>(system => system.TryAdjustCoins(10));
int coins = MainFrameWork.Query((PlayerSystem system) => system.CurrentCoins);
```

Enter Play Mode and read coins with Query above. Model Panel shows Model metadata and optional Slots; it no longer monitors ordinary fields. The Wiki's [setup guide](https://gitee.com/PXY2333/pmr_-framework/wikis/01-快速开始/接入指南) includes a complete example with a readiness-waiting script.

<a id="lifecycle"></a>

### Lifecycle rules

- `MainFrameWork` owns Global objects. Each scene's `ScenesFramework` owns its Scene objects: use `[RegisterSystem(FrameworkType.Scene, "SceneKey")]` and the matching `RegisterModel`, with a key matching the entry's `Framework Key`.
- Each Unity Scene accepts one `ScenesFramework`; concurrent entries use unique keys. Access objects through their specific scene owner. Lookup never creates objects or falls back across owners.
- Write System initialization and cleanup in `OnInitSystem` / `OnDisposeSystem`; use PMR interfaces for frame updates. Cleanup hooks may also run on partially initialized objects.
- `IsReady` / `Ready` cover synchronous initialization only. Wait for business readiness signals when depending on asynchronous resources.

<a id="commands"></a>
<a id="cli"></a>

## Commands, CLI, and Undo

Save this as `AdjustCoinsCommand.cs`, reusing the System and Model above:

```csharp
using PMR;

[RegisterCLICommand(typeof(PlayerSystem), "coins", "<amount>", Tag = "Player")]
public sealed class AdjustCoinsCommand : CliCommand<PlayerSystem, int>
{
    protected override bool OnExecute(PlayerSystem system, int amount)
    {
        var target = MainFrameWork.GetModel<PlayerModel>();
        if (target == null || !system.TryAdjustCoins(amount)) return false;

        RegisterUndo(host =>
            ReferenceEquals(MainFrameWork.GetModel<PlayerModel>(), target)
            && host.TryAdjustCoins(-amount));
        return true;
    }
}
```

`RegisterCLICommand` declares both the host and text entry point. For business-only commands, derive from `PMR_Command.BaseCommand` / `BaseCommand<T>` and use `[RegisterCommand(typeof(PlayerSystem))]`. Use `AsyncCliCommand<TSystem, TParameter>` for asynchronous operations.

Enter Play Mode, then type these into `PMR_Framework > Debug > PMR CLI`:

```text
/gm -1
/coins 10
/coins 20
/undo
/undo
```

Coins change by `+10 → +30 → +10 → 0` relative to the starting value. Use `/help` for help and `/Player Help` for the category; Tab completes commands and Up/Down navigate input history. Default runtime debug authority is `Debug.isDebugBuild`; commands still validate business permissions and arguments.

<a id="command-undo"></a>
<a id="cli-undo"></a>

Business code executes through the host and undoes through the same channel:

```csharp
var system = MainFrameWork.GetSystem<PlayerSystem>();
system.ExecuteCommand<AdjustCoinsCommand, int>(10);
system.UndoCommand<AdjustCoinsCommand>();
```

- After a successful mutation, capture its target and delta with `RegisterUndo(...)`. A reversal returning `true` consumes the receipt; `false` retains it for retry.
- Each channel retains the latest five successful, non-read-only executions with Undo receipts, reversing only the latest. Operations without receipts leave the existing stack unchanged.
- Editor CLI and System Panel share history. Runtime CLI and each System's direct calls have separate histories. Await asynchronous commands through `ExecuteCommandAsync` before Undo.

<a id="runtime-cli-ui"></a>

For an in-game console, add `PMR > CLI > CLI Runtime Helper` to your Canvas and assign its TMP `Input` and optional button/output references. It handles submission, completion, and input history. See the Wiki's [runtime CLI guide](https://gitee.com/PXY2333/pmr_-framework/wikis/02-核心功能/04-命令与CLI/CLI运行时接入) for wiring, results, and migration.

<a id="editor-tools"></a>

## Debugging and extensions

| Unity menu (under `PMR_Framework > Debug`) | Purpose |
| --- | --- |
| `System Panel` | Select a System, execute Commands, and Undo |
| `Model Panel` | List Model Slots, inspect a selected Slot's live data, and fill/release its occupancy |
| `事件统计` | Inspect events and listeners |
| `PMR CLI` | Command input, logs, and Undo |
| `PMR CLI 命令查询` | Search commands, inspect usage, manage favorites, and create command scripts |

Editor-only commands derive from `PMR.Editor.EditorCommand` and need no System host; individual commands decide whether Play Mode is required. Configure panel names and folders with `SystemAlias/Tag`, `ModelAlias/Tag`, and `CommandAlias/Tag`, independently of CLI invocation names.

Slots optionally own data and cache lifetimes. Derive from `PMR_BaseSlot` with ordinary fields/properties; Models retain `SlotPosition<TSlot>` from `DigSlot<TSlot>()` or mark a field with optional `[DigOnInit]` to dig before `OnInitModel()`. Non-generic fields use `[DigOnInit(typeof(TSlot))]`; neither form takes `this` or starts loading. The generator supplies concrete factories and private-field lookups for AOT. Callers use Position `LoadAsync/GetSlot/Release`. Model readiness is completely independent of Slot loading; fill automatically disposes explicitly owned resource leases. Legacy `BaseSlot<TData>` and Model Get/Fill APIs remain supported. Slots need no registration; optional `SlotAlias/Tag` metadata controls presentation. Play Mode `/DigSlot` and `/FillSlot` support CLI Undo with explicit snapshots and restoration. See the [Slot contract and examples](Base/Models/Slots.md).

## Framework event centers

Derive business event centers from `PMR_EventCenter` and define events with `CreateEvent` in the constructor. `[RegisterEventCenter]` declares Global ownership; `[RegisterEventCenter(FrameworkType.Scene)]` creates a separate instance per Scene framework. An optional second argument restricts creation to a FrameworkKey.

Query via `MainFrameWork.GetEventCenter<T>()` or a selected `ScenesFramework.GetEventCenter<T>()`. Queries never cross owners. Scene exit and Global shutdown clear their centers' subscriptions and counts. Standalone PMR_Event and legacy static events remain supported. See [event centers](Base/Events/EventCenters.md) for examples and manual creation/cleanup.

<a id="il2cpp"></a>

## IL2CPP and compile-time registration

The bundled Roslyn generator compiles registration attributes into per-assembly factories, CLI metadata and typed invokers. IL2CPP Players skip assembly-wide attribute discovery; Editor / Mono retain reflection compatibility. Keep `Analyzers/PMR.RegistrationGenerator.dll` and its `RoslynAnalyzer` label in the `.meta` file.

Users do not need to build the generator, install the .NET SDK, or run a script. The shipped DLL runs only during Unity compilation and is excluded from Players. Generated core code compiles into `PMRFramework.dll`; generated business code stays in its own assembly. Unity handles these assemblies during game builds; IL2CPP converts them to native code, so the final game directory may not contain the original DLL files. `Tools~/RegistrationGenerator/build.ps1` is only for framework maintainers rebuilding the release DLL after generator changes.

The build order is **registration generation and C# compilation → UnityLinker stripping → IL2CPP conversion**. Before stripping, the generator has emitted a startup entry point, `RegisterSystem<T>()` calls and direct Model/Command constructor factories. UnityLinker follows these roots and delegate references to retain registration code. This does not preserve every reflected member of a registered type; unrelated reflection still needs its own retention rules.

`PMRAOT001` reports registration types or CLI parameter fields that cannot be accessed statically during IL2CPP compilation. See [AOT registration](Skills/pmr-framework/references/aot.md) for migration, stripping boundaries and verified configurations. Other target platforms still require their own Player builds and execution.

The unified `PMR_AotProcessor` owns provider installation, reset replay and static CLI registration. Its dedicated CLI handler lives in `CLIRunTimeCore/Registration/CliAotProcessor.cs`; generated code uses `RegisterCli` to register factories, metadata and typed calls together. IL2CPP reports missing static declarations instead of falling back to reflection. See [the unified processor](Skills/pmr-framework/references/aot.md#unified-aot-processor-and-cli-handler) for explicit integration.

<a id="source"></a>

## Project build settings

Open `PMR_Framework > Settings > PMR Setting`. Windows x64 is selected by default; Android, iOS, Windows, macOS and WebGL have separate policy templates. Switch Unity to the selected target, then apply the profile to update the actual scripting backend, managed stripping and Android APK/AAB/ARM settings. Continue building through Unity's build interface.

The **资源** page hosts the shared Slot loader dropdown and inline configuration. Core provides `Addressables` and `Customer`; modules add options by deriving from `PMR_SlotLoaderConfiguration`. Select a loader and apply resource loading settings. See the [Slot loader extension contract](Editor/Build/README.md#slot-resource-loaders).

All builds must match the PMR policy; target/settings mismatches fail before building, with no opt-out. Profiles persist in `ProjectSettings/PMR_Setting.asset`. Unity shares backend/stripping through the Standalone group for Windows/macOS, so reapply the template after switching desktop platforms. Runtime `PMR_Environment` values describe the actual Unity compilation environment; Editor policy is excluded from Players. See [build settings and platform isolation](Editor/Build/README.md).

## Documentation and source

[Full user guide and architecture diagrams → Wiki (Chinese)](https://gitee.com/PXY2333/pmr_-framework/wikis/Home)

Start with the [setup guide](https://gitee.com/PXY2333/pmr_-framework/wikis/01-快速开始/接入指南). Browse the [full document index](https://gitee.com/PXY2333/pmr_-framework/wikis/文档索引) for detailed APIs, lifecycles, CLI, package management, and troubleshooting.

For AI readers, start with the [AI reading guide](https://gitee.com/PXY2333/pmr_-framework/wikis/index), then select pages by task. It collects framework conventions, a recommended reading order, and full Wiki page URLs without .md suffixes.

- [Game development workflow](https://gitee.com/PXY2333/pmr_-framework/blob/master/Skills/pmr-framework/references/game-development-workflow.md): requirements, module selection, implementation, and delivery.
- [Graph and editor foundations](https://gitee.com/PXY2333/pmr_-framework/blob/master/Base/Editor/BaseGraph.md): runtime graph drivers, standalone windows, and embedded editors.
- [Source](https://gitee.com/PXY2333/pmr_-framework/tree/master/Core) / [Editor directory](https://gitee.com/PXY2333/pmr_-framework/blob/master/Editor/README.md) / [Assembly ownership](https://gitee.com/PXY2333/pmr_-framework/blob/master/Skills/pmr-framework/references/assemblies.md).
- AI development entry: [AGENTS.md](https://gitee.com/PXY2333/pmr_-framework/blob/master/AGENTS.md) → [Skill Bus](https://gitee.com/PXY2333/pmr_-framework/blob/master/Skills/skill-bus/SKILL.md).

## License

[LICENSE](https://gitee.com/PXY2333/pmr_-framework/blob/master/LICENSE)
