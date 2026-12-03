<p align="center">
  <img src="https://gitee.com/PXY2333/pmr_-framework/raw/master/Branding/PMR_Logo.svg" alt="PMR Framework logo" width="128" height="128">
</p>

<h1 align="center">PMR Framework</h1>

<p align="center"><strong>v2.0.0</strong> · Layered Unity framework for authoring and runtime</p>

<p align="center">
  <a href="https://gitee.com/PXY2333/pmr_-framework/blob/master/README.md">简体中文</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/blob/master/README.en.md" aria-current="page">English</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/wikis/Home">Wiki (Chinese)</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/wikis/index">AI reading guide</a>
</p>

**PMR (Per Module Revolution)** provides business layers, Global / Scene lifecycles, command execution and Undo, and runtime debugging tools for Unity. Configure scenes and assets in the editor; the framework assembles and manages business instances at runtime.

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

<a id="getting-started"></a>

## Getting started

### 1. Set up the framework

1. Place the framework directory under your project's `Assets`, preserving `.meta` files.
2. Install Addressables, uGUI, and TextMeshPro through Unity Package Manager. Unity 6 includes TMP in uGUI; import TMP Essential Resources when prompted.
3. Reference `PMRFramework` from business asmdefs. Editor extensions also reference `PMRFrameworkEditor`; consumers of optional modules reference their assemblies.
4. In the startup scene, select `GameObject > PMR_Framework > MainFrameWork` and save. Keep one global entry point; it persists across scenes.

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

The framework creates these registered types automatically. Pre-place and configure a System before initialization when it needs Inspector references. Wait for `MainFrameWork.Current != null && MainFrameWork.Current.IsReady` before calling:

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

Slots are optional, mainly for medium and large projects. Models retain `SlotPosition` handles and use the base `DigSlot/GetSlot/FillSlot` APIs for fixed-shape data and cache lifetimes; ordinary fields and Data APIs remain available. Slots need no registration; optional `SlotAlias/Tag` metadata controls presentation. Play Mode Editor commands `/DigSlot <Model,Slot>` and `/FillSlot <Model,Slot>` support CLI Undo; undoable fills require a restorable Slot snapshot. See the [Slot contract and examples](Base/Models/Slots.md).

<a id="source"></a>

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
