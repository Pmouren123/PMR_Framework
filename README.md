<p align="center">
  <img src="Branding/PMR_Logo.svg" alt="PMR Framework logo" width="128" height="128">
</p>

<h1 align="center">PMR Framework</h1>

<p align="center"><strong>v2.0.0</strong> · Unity 核心运行时框架</p>

<p align="center">
  <a href="./README.md" aria-current="page">简体中文</a> · <a href="./README.en.md">English</a>
</p>

PMR Framework 管理 System、Model、Command、Event 和场景生命周期。本文介绍核心运行时、内置 CLI 与核心编辑器工具。

## 阅读导航

| 你要做什么 | 从这里开始 |
| --- | --- |
| 第一次接入框架 | [快速开始](#getting-started) |
| 确定对象归属、初始化和销毁时机 | [核心对象与生命周期](#lifecycle) |
| 选择 Command 基类、注册和撤销操作 | [Command](#commands) |
| 设置 System、Model、Command 的面板名称和分类 | [面板名称与分类](#panel-metadata) |
| 查看和修改运行中的 Model 数据 | [Model 调试](#model-debugging) |
| 为 CliCommand 编写并调用撤销 | [CliCommand 如何撤销](#cli-undo) |
| 注册控制台命令、使用 Tag 和分页帮助 | [CLI](#cli) |
| 使用事件、对象路由、服务和消息容器 | [其他核心能力](#core-utilities) |
| 查找调试面板或源码 | [核心编辑器工具](#editor-tools)、[源码与文档](#source) |
| 排查查询、CLI 和撤销问题 | [常见问题](#faq) |

<a id="getting-started"></a>

## 快速开始

### 1. 接入与入口

将框架目录放入 Unity 项目的 `Assets`，保留 `.meta` 文件。当前 [PMRFramework.asmdef](PMRFramework.asmdef) 引用 `Unity.Addressables` 和 `Unity.ResourceManager`，请先通过 Unity Package Manager 安装 Addressables。业务程序集引用 `PMRFramework`，编辑器集成引用 `PMRFrameworkEditor`。

在启动场景选择 `GameObject > PMR_Framework > MainFrameWork`。项目只保留一个全局入口，它会跨场景保留。

### 2. 定义状态与业务入口

下面两个类型分别保存为 `PlayerModel.cs` 和 `PlayerSystem.cs`，放在项目业务目录中：

```csharp
using PMR;
using PMR_Model;

[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
}
```

```csharp
using PMR;

[RegisterSystem(FrameworkType.Main)]
public sealed class PlayerSystem : PMR_BaseSystem
{
    public bool TryAdjustCoins(int amount)
    {
        var model = MainFrameWork.GetModel<PlayerModel>();
        if (model == null) return false;

        long next = (long)model.Coins + amount;
        if (next < 0 || next > int.MaxValue) return false;
        model.Coins = (int)next;
        return true;
    }
}
```

框架自动创建带注册特性的类型。框架初始化完成后查询并调用：

```csharp
var player = MainFrameWork.GetSystem<PlayerSystem>();
bool succeeded = player != null && player.TryAdjustCoins(100);
```

<a id="lifecycle"></a>

## 核心对象与生命周期

### 职责

| 对象 | 职责 | 使用方式 |
| --- | --- | --- |
| `System` | 业务入口、流程编排、依赖和 Unity 生命周期 | 继承 `PMR_BaseSystem` |
| `Model` | 保存业务状态 | 继承 `PMR_BaseModel`，保留公开无参构造函数 |
| `Command` | 执行一次明确操作，保存该操作的撤销凭据 | 由宿主 System 托管 |
| `Event` | 通知状态变化 | 接收方读取 Model 中的权威状态 |

System 可以组合多个 Command；Model 不承载流程编排。Command 是纯 C# 对象，每个宿主分别持有自己的实例。

### Global 与 Scene

| 归属 | 入口 | 注册示例 | 退出时机 |
| --- | --- | --- | --- |
| Global | `MainFrameWork` | `[RegisterSystem(FrameworkType.Main)]` | 全局框架关闭 |
| Scene | 所属场景的 `ScenesFramework` | `[RegisterSystem(FrameworkType.Scene, "BattleRoom")]` | 所属场景退出 |

Model 使用对应的 `[RegisterModel(...)]`。需要场景归属时，在该场景选择 `GameObject > PMR_Framework > ScenesFramework`，设置 `Framework Key`，并让注册特性的 key 与它一致。

- `MainFrameWork.GetSystem/GetModel` 默认只查询 Global；`scene.GetSystem/GetModel` 只查询该 `ScenesFramework` 所属场景。查询不跨域回退。
- 每个 Unity Scene 最多接受一个 `ScenesFramework`。叠加场景可以各有一个，并存的入口应使用唯一的 `Framework Key`。
- `ScenesFramework.Current` 返回已加载场景中的首个匹配入口，不保证属于 Unity 当前活动场景。明确选择时使用 `ScenesFramework.GetSceneFrameworks()` 或 `MainFrameWork.Current.SceneFrameworks`。

### 查询、创建与销毁

```csharp
var system = MainFrameWork.GetSystem<PlayerSystem>();
MainFrameWork.TryGetModel(out PlayerModel model);
bool registered = MainFrameWork.HasSystem<PlayerSystem>();

// 只初始化已找到的实例，不创建缺失对象。
var ready = MainFrameWork.GetSystem<PlayerSystem>(initializeIfNeeded: true);
```

| 操作 | 规则 |
| --- | --- |
| `Get` / `TryGet` | 默认只查询；找不到返回 `null` / `false` |
| `Has` | 只检查注册状态，不初始化 |
| `Create` / `TryCreate` | 显式创建没有自动注册特性的类型；同归属已存在时失败 |
| `DestroyModel<T>()` | 通过持有该 Model 的 `MainFrameWork` 或 `ScenesFramework` 销毁 |

不要对带 `[RegisterSystem]` / `[RegisterModel]` 的类型再次 `Create`。直接 `new` 的 Model 不受框架管理。

### 初始化与更新

System 可重写 `OnRegisterSystem`、`OnInitSystem`、`OnDisposeSystem`、`OnUnregisterSystem` 和 `OnSceneRuntimeDestroying`。Model 可重写 `OnInitModel` 和 `OnDisposeModel`。事件订阅与其他资源应在对应的释放阶段清理。

| 接口 | 回调 |
| --- | --- |
| `IUpdateSystem` | `OnSystemUpdate()` |
| `ILateUpdateSystem` | `OnSystemLateUpdate()` |
| `IFixedUpdateSystem` | `OnSystemFixedUpdate()` |
| `IAsyncInitSystem` | `OnAsyncInit()` |

`Priority` 越小越早执行，同优先级按注册顺序执行。`MainFrameWork.Ready` 只表示同步框架已建立；异步进度通过 `PMR_SystemMgr.IsAsyncInitializing` / `AsyncInitProgress` 或项目自己的就绪信号判断。

<a id="commands"></a>

## Command

### BaseCommand 与 CliCommand 怎么选

`CliCommand<TSystem, TParameter>` 继承 `PMR_BaseCommand<TParameter>`，最终继承 `BaseCommand<TParameter>`，在普通 Command 上增加结果、宿主校验和撤销凭据管理。它也能从业务代码调用。

| 对比 | `BaseCommand` / `BaseCommand<T>` | `CliCommand<TSystem, TParameter>` |
| --- | --- | --- |
| 实现入口 | `void Execute()` / `void Execute(T)` | `bool OnExecute(TSystem, TParameter)` |
| 业务成功状态 | 需要自行实现 `ICliCommandStatus` | 自动维护 `LastSucceeded` |
| 宿主访问 | 使用 `Owner`，自行转换和检查 | 提供指定类型的 System，检查初始化、注册和托管关系 |
| 撤销 | 实现 `Undo()`，加 `[RegisterCommandUndo]` 自动接入共享历史，或自行提供 `ICliUndoSource` | 通过 `RegisterUndo(host => ...)` 提供本次执行的撤销操作 |
| 适用情况 | 普通内部操作、自行管理执行状态的命令 | 需要统一成功反馈、宿主检查和撤销凭据的参数化命令 |

无参命令使用 `BaseCommand`；普通有参命令使用 `BaseCommand<T>`。需要跟踪异步完成时使用 `AsyncCliCommand<TSystem, TParameter>`，实现 `Task<bool> OnExecuteAsync(...)`。`PMR_BaseCommand` 和 `PMR_BaseCommand<T>` 是普通基类的命名别名。

**继承关系决定命令具备哪些能力；注册特性决定它由谁持有、是否暴露到 CLI。**

| 注册方式 | 结果 |
| --- | --- |
| `[RegisterCommand(typeof(PlayerSystem))]` | 注册到 System，供业务代码和 System Panel 使用 |
| `[RegisterCLICommand(typeof(PlayerSystem), "coins", "<数量>")]` | 注册到 System，并暴露为 CLI 命令 |

`BaseCommand` 也能添加 `[RegisterCLICommand]`；继承 `CliCommand` 不会自动暴露到 CLI。`[RegisterCLICommand]` 已包含宿主注册，无需再叠加 `[RegisterCommand]`。参数文本转换由 CLI 调用器完成，不是 `CliCommand` 基类独有的能力。

### 托管与业务调用

在同名独立 `.cs` 文件中声明 Command，保留公开无参构造函数。框架为每个宿主构造一个实例，同一 System 对同一具体 Command 类型只持有一个实例。也可通过 `[RegisterCommand(typeof(FirstSystem), typeof(SecondSystem))]` 指定多个宿主。

在宿主 System 内调用已经注册的实例：

```csharp
ExecuteCommand<AdjustCoinsCommand, int>(10);
UndoCommand<AdjustCoinsCommand>();
```

`AdjustCoinsCommand` 的完整实现见下一节。执行和查询不会创建缺失命令。按需创建未标记的 Command 时才显式调用 `RegisterCommand<TCommand>()`；不要每次直接 `new` 临时命令。

有参命令必须调用 `Execute(T)`；它的无参 `Execute()` 会抛出异常。业务直接执行不会自动进入 CLI / 编辑器的撤销历史。

### 撤销与异步边界

- `BaseCommand.Undo()` 的具体行为、状态和重复调用保护由业务代码实现。System 自身不维护撤销栈。
- 普通 `BaseCommand` / `PMR_BaseCommand` 可在类上加 `[RegisterCommandUndo]`，执行成功后自动保存 Command 字段的浅副本，撤销时调用该副本的 `Undo()`，无需显式调用 `RegisterUndo`。在 `Execute` 中保存本次撤销所需的参数；引用类型仍共享，列表、字典等可变数据需要业务自行保存独立副本。该标签只接入经 CLI / 编辑器执行的历史。
- `CliCommand` 在成功修改后调用 `RegisterUndo(...)`，捕获本次操作的准确目标和实际变化量；未登记撤销操作不会自动获得回滚能力。
- CLI / 编辑器通过 `ICliUndoSource.TakeUndo()` 接管独立凭据。凭据交给通道后，应通过该通道 Undo；直接 `UndoCommand` 与通道历史不能混作同一条撤销路径。
- `AsyncCliCommand` 跟踪整个异步操作，并拒绝同一实例并发执行。取消、补偿、业务权限以及目标失效条件仍由业务代码负责。

<a id="panel-metadata"></a>

### 面板名称与分类

System、Command、Model 使用独立的面板属性，注册特性只负责生命周期和宿主：

| 类型 | 条目名称 | 分类文件夹 |
| --- | --- | --- |
| System | `[SystemAlias("玩家系统")]` | `[SystemTag("游戏", "玩家")]` |
| Model | `[ModelAlias("单局数据")]` | `[ModelTag("关卡", "资源")]` |
| Command | `[CommandAlias("调整木材")]` | `[CommandTag("GM", "资源")]` |

属性直接标在对应类上。例如：

```csharp
using PMR;
using PMR_Model;

[RegisterModel(FrameworkType.Main)]
[ModelAlias("单局数据")]
[ModelTag("关卡", "资源")]
public sealed class RoundModel : PMR_BaseModel
{
    public int Wood { get; set; } = 100;
}
```

Model 面板会在 Global 所属组下显示 `关卡 / 资源 / 单局数据`。这两个显示属性本身不会创建或初始化 Model。

`XXAlias("名称")` 控制面板中的条目/文件式节点名称；`XXTag("外层", "内层")` 控制分类文件夹路径。例如命令显示为 `GM / 资源 / 调整木材`，不会修改磁盘文件名。没有 Alias 时显示类型名，没有 Tag 时直接放在所属框架下。别名和路径都可搜索。Model 仍只列已实例化对象，选中和展开时读取当前数据。

CLI 的 `Aliases` 仍只负责可执行的替代命令名，`RegisterCLICommand.Tag` 仍负责 CLI 帮助分类；两者与面板属性独立。

以下专用特性位于 `PMR` 命名空间：

| 特性 | 用途 |
| --- | --- |
| `[CommandInstruction("说明")]` | Command 操作说明；面板名称由 `CommandAlias` 设置 |
| `[HideCommandInPanel]` | 隐藏命令卡片，不影响运行时调用 |
| `[CommandParameter("目标")]` | 将可写实例字段作为面板输入，包含私有和继承字段 |

`CommandParameter` 的修改只作用于当前命令实例，不保存到场景或资源。Alias 和 Tag 分别采用最近派生类型的非空声明；目录层级保留顺序，空白项跳过。双参数 `CommandInstruction` 的标题仅在未设置 `CommandAlias` 时作为面板名称后备。

<a id="cli"></a>

## CLI

### 注册一个命令

将下面的代码保存为 `AdjustCoinsCommand.cs`，复用快速开始中的 `PlayerSystem`：

```csharp
using PMR;

[RegisterCLICommand(typeof(PlayerSystem), "coins", "<数量>", Tag = "Player",
    Aliases = new[] { "金币" })]
public sealed class AdjustCoinsCommand : CliCommand<PlayerSystem, int>
{
    protected override bool OnExecute(PlayerSystem system, int amount)
    {
        var target = MainFrameWork.GetModel<PlayerModel>();
        if (!system.TryAdjustCoins(amount)) return false;

        // 登记本次执行的撤销操作；此处不会立即执行回调。
        RegisterUndo(host =>
        {
            // 撤销时检查目标仍是本次操作的 Model。
            if (!ReferenceEquals(MainFrameWork.GetModel<PlayerModel>(), target))
                return false;

            // 只反向应用本次变化量，不覆盖后续操作产生的数据。
            return host.TryAdjustCoins(-amount);
        });
        return true;
    }
}
```

示例按本次变化量撤销，并检查 Model 仍是原实例；实际业务还应检查自己的关卡、目标和权限条件。

注册的前三个参数是宿主类型、命令名和参数提示。`Tag` 可不填，也可作为第四个位置参数传入，用于 CLI 帮助分类；查询面板的目录由独立的 `CommandTag` 属性控制。`Aliases` 是命令执行别名。名称不带 `/`，CLI Tag 使用不带空白或前导 `/` 的单个词元，不能用纯数字页码。

<a id="cli-undo"></a>

### CliCommand 如何撤销

**在 `OnExecute` 成功修改数据后，用 `RegisterUndo(...)` 登记反向操作；执行后从原来的调用通道触发撤销。** 上例的反向操作就是 `host.TryAdjustCoins(-amount)`，不是基类自动推算出来的。

#### 1. 编写撤销操作

`RegisterUndo` 接收一个 `Func<TSystem, bool>` 回调。`host` 是撤销时校验通过的原宿主；闭包中的 `target`、`amount` 保存本次执行的目标和变化量。

- 执行成功后登记回调，再从 `OnExecute` 返回 `true`。执行返回 `false` 或抛出异常时，本次凭据会被清理。
- 回调返回 `true`：撤销完成，凭据被消费，重复调用不会再次反向修改。
- 回调返回 `false`：当前条件不允许撤销，例如金币已经花掉、目标已更换。CLI 保留该记录，可在条件满足后重试。
- 每次执行只保留一份待移交凭据；同一次执行多次调用 `RegisterUndo` 会替换之前的回调。一个操作有多个反向步骤时，放在同一回调中，并由业务保证失败时不会留下部分撤销。

普通 `CliCommand` 的 `Execute` 和 `Undo` 入口已由基类封装，通常只需要实现 `OnExecute` 并登记回调，不需要再重写 `Undo()`。

#### 2. 从 CLI 或编辑器撤销

在同一个 CLI 控制台依次输入：

```text
/gm -1
/coins 10
/undo
```

`/coins 10` 成功后，CLI 接管这次执行的凭据；`/undo` 调用刚才登记的回调，扣回这次增加的 10 金币。编辑器也可以点击控制台或 System Panel 的“撤销上一条”按钮，它们使用同一份编辑器历史。

通过默认运行时 CLI 的代码入口调用时，用同一个核心撤销：

```csharp
var cli = PMR_Framework.Instance.CLI;
cli.Dispatch("/gm -1"); // 需要当前运行时通道具备调试权限。
CliExecutionResult execution = cli.Dispatch("/coins 10");
if (execution.Succeeded)
{
    CliExecutionResult reversal = cli.Undo();
}
```

此处是同步示例。异步命令需要先等待执行完成，再触发撤销。默认运行时通道的 `cli.Undo()` 不会撤销编辑器通道里的命令。

#### 3. 从普通业务代码直接撤销

不经过 CLI / 编辑器历史时，在框架与宿主就绪后，通过 System 成对调用：

```csharp
var system = MainFrameWork.GetSystem<PlayerSystem>();
system.ExecuteCommand<AdjustCoinsCommand, int>(10);
system.UndoCommand<AdjustCoinsCommand>();
```

默认 `OnUndo` 会执行仍保存在这个 Command 上的回调。这条路径只支持当前尚未移交的那份凭据，不维护多步历史；下一次执行会清除或替换它。如果执行来自 CLI / 编辑器，凭据已经交给对应通道，应使用该通道的 Undo。

需要扩展直接调用的撤销行为时，可重写 `protected override bool OnUndo(PlayerSystem system)`。但 **CLI 历史直接执行 `RegisterUndo` 生成的凭据，不调用这个 `OnUndo` 钩子**，所以只重写 `OnUndo`、没有登记凭据，仍无法通过 `/undo` 撤销。

### 查询与执行

进入 Play Mode 后打开 `PMR_Framework > Debug > PMR CLI`：

```text
/gm -1
/help
/Player Help
/coins 10
/undo
```

| 输入 | 用途 |
| --- | --- |
| `/help`、`/help 2` | 一级菜单及指定页，每页 10 项 |
| `/Player Help`、`/Player Help 2` | 展开 Player 分类及指定页 |
| `/help Player 2` | 等价的分类查询 |
| `/gm -1`、`/gm 0` | 开启、关闭当前通道的调试调用 |
| `/undo` | 撤销当前通道最近一次成功操作 |
| `/clear` | 清除当前控制台记录 |

帮助、Tab 补全和查询面板只显示宿主已注册、初始化并处于当前作用域的命令，空分类隐藏；帮助和补全还会按会话权限过滤。Tag 不改变执行名，仍使用 `/coins 10`。直接输入未就绪命令也不会创建宿主。

CLI 默认作用域包含 Global System，以及 Unity 当前活动场景的 Scene System。默认运行时权限谓词为 `Debug.isDebugBuild`，可通过 `RuntimeAuthority` 调整；`/gm -1` 只在谓词允许时开启。业务仍需执行自己的权限和参数校验。

### 核心 API 与结果

框架创建并持有 `PMR_Framework.Instance.CLI`，关闭时先于 System 释放。消费者复用该实例：

```csharp
var cli = PMR_Framework.Instance.CLI;
CliExecutionResult result = cli.Dispatch("/help");
string[] suggestions = cli.Suggestions("/co");
```

`Output` 接收文本，`Logged` 接收分级日志。业务可调用 `CliOutput.TryWrite(message, level)` 将反馈交给发起操作的 CLI 通道；返回 `true` 表示已接收。

`Dispatch` 返回稳定结果对象，异步执行更新同一对象。先检查 `Completed`，再读取 `Code`、`HasBusinessResult` 和 `BusinessSucceeded`：

- `SUCCEEDED`：命令报告业务成功。
- `INVOKED`：调用完成，但没有业务成功状态；不能据此认定业务成功。
- `HOST_UNAVAILABLE`、`AUTHORITY_REQUIRED`、`INVALID_ARGUMENT`：宿主、权限或参数不满足。
- `BUSY`：上一项操作仍未完成。

默认调用器支持一个基础数值、布尔、字符、枚举或字符串参数，或无参 Command 上一个带 `CommandParameter` 的可写字段。复杂语法实现 `ICliArgumentCommand`，继承 `CliCommand` 时通过 `ExecuteWith(...)` 保留校验与结果追踪。

每个通道保留最多 200 条输出和最近 5 次成功操作，只能撤销最新记录。失败操作和帮助不入栈；成功操作没有撤销凭据时返回 `UNDO_UNSUPPORTED`，不能跳过它撤销更早记录。异步完成前拒绝 Undo，撤销失败保留记录。

编辑器 CLI 与 System Panel 共用 `CLIEditorCore.Shared` 的会话；默认运行时通道独立。重置或释放会话会使旧反馈失效，不自动回滚已经提交的修改。高级会话和接口见 [CLI 参考](Skills/pmr-framework/references/cli.md)。

<a id="core-utilities"></a>

## 其他核心能力

### Event

```csharp
using PMR;

public static class PlayerEvents
{
    public static readonly PMR_Event<int> CoinsChanged = new PMR_Event<int>();
}
```

通过 `Register(handler)` 订阅、`UnRegister(handler)` 取消。事件按调用快照分发并隔离单个监听器异常；普通 C# 接收方应在生命周期结束时显式取消订阅。Model 中保存权威状态，事件只传递通知。

### 场景对象路由

`SceneGameObjectRouter` 自动注册到自身 Unity Scene 中被接受的 `ScenesFramework`。在 Inspector 配置同场景对象的路径或别名后，通过 `scene.Router(path)` / `scene.TryGetGameObject(path, out target)` 查询。

路径区分大小写；重复键、销毁对象和跨场景目标查询为空。每个场景入口只接受一个 Router。`RegisterGameObject`、`UpdateGameObject`、`UnregisterGameObject` 和 `ClearGameObjects` 只修改映射，不创建、移动或销毁对象。

### 服务与显式注册

`PMR_ServiceContainer` 提供服务容器；`PMR_RuntimeRegistry` 提供 System、Model、服务、注入和流程元数据的显式注册。启动前的自定义注册应先于 `MainFrameWork.Awake` 完成。

属性启动代码在 `AttributeRegistration/` 中将注册信息写入运行时注册表。`Base/`、`Core/`、`Interfaces/`、`Utilities/` 保持核心运行时无反射；属性发现和 CLI 参数转换位于这些目录之外。

### Model 键值数据与消息容器

Model 除了业务字段，也提供 `Set<T>`、`Get<T>`、`TryGet<T>`、`Remove` 和 `ClearData`。

| 类型 | 用途 |
| --- | --- |
| `PMR_Mailbox<T>` | FIFO 队列；满容量时 `Post` 丢弃最旧项，`TryPost` 拒绝写入 |
| `PMR_SingleSlotMailbox<T>` | 单槽；`Post` 覆盖，已占用时 `TryPost` 拒绝 |
| `PMR_ConcurrentMailbox<T>` | 线程安全 FIFO |
| `PMR_PooledMailbox` | 按类型管理池化 FIFO，清空后归还内部容器 |
| `PMR_ShareBox` | 按类型与 id 存取对象 |

这些容器由使用方持有，无需注册到框架。具体接口见 [Utilities](Utilities/)。

<a id="editor-tools"></a>

## 核心编辑器工具

| 菜单 | 用途 |
| --- | --- |
| `PMR_Framework > Debug > System Panel` | 选择运行时 System 后查看其 Command，输入参数并执行 |
| `PMR_Framework > Debug > Model Panel` | 按需查看已实例化 Model，直接修改可写数据 |
| `PMR_Framework > Debug > 事件统计` | 检查事件和监听情况 |
| `PMR_Framework > Debug > PMR CLI` | 独立控制台：输入、日志、详情复制和最新操作 Undo |
| `PMR_Framework > Debug > PMR CLI 命令查询` | 独立查询窗口：CommandTag 文件夹、搜索、用法、宿主和脚本定位 |

控制台和查询面板是两个独立窗口，可分别停靠和缩放。查询中的“填入 CLI”或命令双击只准备输入，不自动执行；关闭任一窗口不会释放共享会话。

System Panel 只在选中 System 后加载其 Command。Command 按 `CommandTag` 分目录，展开目录后才绘制命令输入。System 提供 Script/Object，Command 提供 Script/Execute；顶部 Undo 撤销共享编辑器历史的最新操作。Script 定位 Project 中的源文件。

System Panel 的命令输入支持基础数值、字符串、布尔、枚举、常见 Unity 向量和几何类型、`UnityEngine.Object` 及其派生类型。其他参数显示不支持并禁用 Execute；运行时代码仍可传入对应泛型参数类型。

<a id="model-debugging"></a>

### Model 调试

进入 Play Mode 后打开 `PMR_Framework > Debug > Model Panel`。左侧只列出框架持有的 Model 实例，按 Global / Scene 归属及 `ModelTag` 目录组织，条目使用 `ModelAlias`。

- 选中 Model 后查看当前数据，每行只显示类型、名称和值。
- 类对象、列表和字典默认收起；展开后才调用对应 getter 并读取内容，嵌套数据逐层展开读取。
- 窗口聚焦时每 0.5 秒刷新选中 Model 的可见数据，不逐帧读取所有 Model。
- 可直接修改可写的标量字段、属性、列表元素、字典值和 Data 键值数据。类和集合本身不能替换，内部可写数据可以修改；只读成员保持只读。

修改立即作用于当前运行实例，保存到磁盘仍需业务自己的持久化流程。

通过 Debugger API 查询时，先列出实例，再使用返回的 `id` 读取目标的当前数据：

```json
{"action":"list_models","registeredOnly":true,"includeState":false}
```

```json
{"action":"get_model","id":"RoundModel@Global"}
```

调用入口为 `PMR.Editor.PMR_DebugAI.Execute(requestJson)`。列表默认只返回摘要；`includeState:true` 才读取匹配结果的数据，`get_model` 始终读取目标当前的字段、公开可读属性和 Data 数据。查询先匹配身份、筛选条件和数量限制，再读取状态；不会创建或初始化 Model。该 API 只读，改值在 Model 面板中进行。完整协议见 [Debug AI API](Skills/pmr-debug-ai/references/api.md)。

<a id="source"></a>

## 源码与文档

| 目录 | 内容 |
| --- | --- |
| [Base](Base/) | System、Model、Command、Event 等基类 |
| [Core](Core/) | 全局与场景入口、生命周期、注册和服务 |
| [Interfaces](Interfaces/) | 对象、更新和调用接口 |
| [Utilities](Utilities/) | 对象池、集合、消息容器、数学和诊断 |
| [AttributeRegistration](AttributeRegistration/) | 属性注册启动代码 |
| [CLIRunTimeCore](CLIRunTimeCore/) | CLI 元数据、解析、会话、结果和撤销凭据 |
| [Editor](Editor/) | 核心编辑器工具与 CLI 编辑器适配 |
| [Skills](Skills/) | 按任务组织的架构与工作流参考 |

运行时代码属于 `PMRFramework`，核心编辑器代码属于 `PMRFrameworkEditor`。进一步阅读：[核心架构](Skills/pmr-framework/references/architecture.md)、[开发流程](Skills/pmr-framework/references/workflows.md)、[CLI 参考](Skills/pmr-framework/references/cli.md)。AI 工作入口见 [AGENTS.md](AGENTS.md) 与 [Skill Bus](Skills/skill-bus/SKILL.md)。

<a id="faq"></a>

## 常见问题

**`GetSystem` / `GetModel` 返回空？** 检查入口是否存在、类型是否注册、查询的 Global / Scene 归属是否正确。查询不会自动创建对象或跨域寻找。

**`Ready` 后异步系统仍未完成？** `Ready` 只代表同步框架已建立；异步阶段需检查初始化进度或项目就绪信号。

**CLI 看不到命令？** 检查 `[RegisterCLICommand]`、宿主注册与初始化、活动场景和会话权限。继承 `CliCommand` 本身不会暴露命令，未就绪宿主和空分类不会显示。

**实现了 `Undo()`，编辑器却提示不支持撤销？** 普通 `BaseCommand` 在类上加 `[RegisterCommandUndo]` 即可自动生成本次执行的撤销凭据。`CliCommand` / `AsyncCliCommand` 仍使用 `RegisterUndo`；已有 `ICliUndoSource` 的命令以其显式凭据为准，不使用标签兜底。

**场景卸载后对象仍存在？** Global 对象跨场景保留。只有登记到该场景入口的对象才按其生命周期清理，普通未登记 MonoBehaviour 不受 PMR 管理。

## 许可证

详见 [LICENSE](LICENSE)。
