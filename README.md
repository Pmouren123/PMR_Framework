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
| 从游戏需求开始规划、选模块、开发与交付 | [游戏项目开发流程](Skills/pmr-framework/references/game-development-workflow.md) |
| 确定对象归属、初始化和销毁时机 | [核心对象与生命周期](#lifecycle) |
| 选择 Command 基类、注册和撤销操作 | [Command](#commands) |
| 为普通 Command 接入多步撤销 | [统一撤销](#command-undo) |
| 设置 System、Model、Command 的面板名称和分类 | [面板名称与分类](#panel-metadata) |
| 查看和修改运行中的 Model 数据 | [Model 调试](#model-debugging) |
| 为 CliCommand 编写并调用撤销 | [CliCommand 如何撤销](#cli-undo) |
| 注册控制台命令、使用 Tag 和分页帮助 | [CLI](#cli) |
| 在游戏内连接输入框、按钮、输出和补全 | [运行时 CLI 接入](#runtime-cli-ui) |
| 使用事件、对象路由、服务和消息容器 | [其他核心能力](#core-utilities) |
| 查找调试面板或源码 | [核心编辑器工具](#editor-tools)、[源码与文档](#source) |
| 排查查询、CLI 和撤销问题 | [常见问题](#faq) |

<a id="getting-started"></a>

## 快速开始

### 1. 接入与入口

将框架目录放入 Unity 项目的 `Assets`，保留 `.meta` 文件。当前 [PMRFramework.asmdef](PMRFramework.asmdef) 直接引用 `Unity.Addressables`、`Unity.ResourceManager`、`UnityEngine.UI` 和 `Unity.TextMeshPro`，请先通过 Unity Package Manager 安装 Addressables、uGUI 和 TextMeshPro（Unity 6 中 TMP 随 uGUI 提供）。首次使用 TMP 控件时按提示导入 TMP Essential Resources。业务程序集引用 `PMRFramework`，编辑器集成引用 `PMRFrameworkEditor`。

可选模块拥有独立运行时程序集。业务 asmdef 除 `PMRFramework` 外，需显式引用实际使用的模块；目录归属、依赖图和迁移步骤见[程序集归属](Skills/pmr-framework/references/assemblies.md)。内置 CLI 及 `CLIRuntimeHelper` 始终归核心。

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

框架自动创建带注册特性的类型。框架初始化完成后查询并调用：

```csharp
var player = MainFrameWork.GetSystem<PlayerSystem>();
bool succeeded = player != null && player.TryAdjustCoins(100);
```

`MainFrameWork` 使用 `DefaultExecutionOrder(11000)`，普通脚本的 `Awake` / `Start` 可能早于框架就绪。启动调用可放在协程中，等待 `MainFrameWork.Current != null && MainFrameWork.Current.IsReady`；或在取得入口后先检查 `IsReady`，尚未就绪时订阅实例事件 `Ready`，避免错过已发出的通知。依赖异步 System 时，还需要等待业务自己的就绪条件。

<a id="lifecycle"></a>

## 核心对象与生命周期

### 职责

| 对象 | 职责 | 使用方式 |
| --- | --- | --- |
| `System` | 业务入口、流程编排、依赖和 PMR 生命周期 | 继承 `PMR_BaseSystem` |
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

- `MainFrameWork.GetSystem/GetModel` 只查询 Global；`scene.GetSystem/GetModel` 只查询该 `ScenesFramework` 所属场景。查询不跨域回退。
- 每个 Unity Scene 最多接受一个 `ScenesFramework`。叠加场景可以各有一个，并存的入口应使用唯一的 `Framework Key`。
- `ScenesFramework.Current` 返回已加载场景中的首个匹配入口，不保证属于 Unity 当前活动场景。明确选择时使用 `ScenesFramework.GetSceneFrameworks()` 或 `MainFrameWork.Current.SceneFrameworks`。

### 查询、初始化、创建与销毁

```csharp
var system = MainFrameWork.GetSystem<PlayerSystem>();
MainFrameWork.TryGetModel(out PlayerModel model);
bool registered = MainFrameWork.HasSystem<PlayerSystem>();

// 只初始化已找到的实例，不创建缺失对象。
bool ready = MainFrameWork.InitializeSystem<PlayerSystem>();
```

| 操作 | 规则 |
| --- | --- |
| `Get` / `TryGet` | 只查询，不初始化或创建；找不到返回 `null` / `false` |
| `InitializeSystem` / `InitializeModel` | 只初始化该归属中已存在的对象，不创建、不跨域回退 |
| `Has` | 只检查注册状态，不初始化 |
| `Create` / `TryCreate` | 显式创建没有自动注册特性的类型；同归属已存在时失败 |
| `DestroyModel<T>()` | 通过持有该 Model 的 `MainFrameWork` 或 `ScenesFramework` 销毁 |

旧 API 迁移：System 内部的 `GetModel/GetSystem` 改为 `GetLocalModel/GetLocalSystem`；移除查询上的初始化开关和 MainFrameWork 的 scope/key 重载，分别使用显式初始化方法和指定的场景入口。

不要对带 `[RegisterSystem]` / `[RegisterModel]` 的类型再次 `Create`。直接 `new` 的 Model 不受框架管理。

### 初始化与更新

业务调用直接交给框架，由调度器定位该归属中已经完成同步初始化的 System 并调用：

```csharp
MainFrameWork.Call<PlayerSystem>(system => system.TryAdjustCoins(10));
int coins = MainFrameWork.Query((PlayerSystem system) => system.CurrentCoins);
// 场景业务使用同一接口：scene.Call<BattleSystem>(system => system.BeginRound());
```

示例中的 `CurrentCoins` 是业务 System 自己暴露的查询属性。`Call` / `Query` 不初始化或创建对象，找不到或未就绪时抛出异常；允许目标暂时不存在时使用 `TryCall` / `TryQuery`。业务方法抛出的异常会原样传播。System 内部可直接用受保护的 `GetLocalModel<T>()` / `GetLocalSystem<T>()` 获取自身归属内的依赖，Local 指当前 System 注册时绑定的框架，不使用 `Current` 或 Unity 活动场景，也不跨场景回退。跨归属访问显式使用 `MainFrameWork.GetModel/GetSystem` 或指定的 `ScenesFramework` 实例。

直接调用业务方法不会自动生成撤销记录；需要撤销的操作仍由 System 通过 `ExecuteCommand` 托管执行。

System 可重写 `OnRegisterSystem`、`OnInitSystem`、`OnDisposeSystem`、`OnUnregisterSystem` 和 `OnSceneRuntimeDestroying`。Model 可重写 `OnInitModel` 和 `OnDisposeModel`。事件订阅与其他资源应在对应的释放阶段清理。

调用链为 `MainFrameWork / ScenesFramework → PMR_RuntimeScheduler → System / Model`。框架创建并持有调度器，管理器负责对象注册、归属与查询；初始化、释放、异步初始化和帧更新统一进入调度器。可通过 `MainFrameWork.Instance.Scheduler` 读取异步初始化状态。

同步启动全部成功后 `IsInitialized` 才为 true，`Ready` 才会触发。全局启动失败会回滚本次 System、Model、CLI、服务注册和框架创建的 System 对象；场景进入失败只回滚该场景归属，并移除入口注册，保留其他归属。

初始化中途失败也会调用对应的 `OnDisposeSystem` / `OnDisposeModel`，释放已经申请的资源，因此释放钩子应允许字段尚未赋值。注销、场景退出和全局关闭会继续执行剩余清理，最后通过 `AggregateException` 报告失败步骤及原始异常；初始化异常在回滚成功时保持原样，回滚也失败时二者一起保留。Unity 销毁回调会在清理结束后记录异常。失败不自动重试，帧更新异常仍按原有规则传播。

`PMR_BaseSystem` 保留 `MonoBehaviour` 和 Inspector 配置能力，但不再声明可重写的 Unity `Awake` / `OnDestroy`。独立的 `PMR_SystemLifecycleBridge` 只接收 Unity 通知并转交框架。业务初始化和清理写在 PMR 钩子中，帧逻辑实现下面的接口；不要通过 Unity 消息驱动同一套业务生命周期。Unity 启用/禁用组件不会初始化或释放 PMR 对象。

迁移旧 System 时，将 `Awake` / `OnDestroy` 的业务逻辑移入 `OnInitSystem` / `OnDisposeSystem`，移除 `base.Awake()` / `base.OnDestroy()`。`InitSystem` / `DisposeSystem` 已收为框架内部生命周期接口；业务通过所属框架的创建、`InitializeSystem/InitializeModel` 和注销 API 控制对象。运行时动态增加 System 应使用框架的 `CreateSystem` 或显式注册 API。

| 接口 | 回调 |
| --- | --- |
| `IUpdateSystem` | `OnSystemUpdate()` |
| `ILateUpdateSystem` | `OnSystemLateUpdate()` |
| `IFixedUpdateSystem` | `OnSystemFixedUpdate()` |
| `IAsyncInitSystem` | `OnAsyncInit()` |

`Priority` 越小越早执行，同优先级按注册顺序执行。只有已初始化且仍注册的 System 接收帧更新。每个更新阶段使用独立快照：阶段中注销的对象跳过，新注册的对象从下一次阶段调用加入。场景退出和全局关闭按逆序释放 System，再清理对应 Model；所有注销路径都会触发注销钩子与事件。`MainFrameWork.Ready` 只表示同步框架已建立；异步进度通过调度器的 `IsAsyncInitializing` / `AsyncInitProgress` 判断。System/Model 管理器均为内部实现，不向业务层暴露。

<a id="commands"></a>

## Command

### BaseCommand 与 CliCommand 怎么选

`CliCommand<TSystem, TParameter>` 继承 `PMR_BaseCommand<TParameter>`，最终继承 `BaseCommand<TParameter>`，在普通 Command 上增加结果、宿主校验和撤销凭据管理。它也能从业务代码调用。

| 对比 | `BaseCommand` / `BaseCommand<T>` | `CliCommand<TSystem, TParameter>` |
| --- | --- | --- |
| 实现入口 | `void Execute()` / `void Execute(T)` | `bool OnExecute(TSystem, TParameter)` |
| 业务成功状态 | 需要自行实现 `ICommandStatus` | 自动维护 `LastSucceeded` |
| 宿主访问 | 使用 `Owner`，自行转换和检查 | 提供指定类型的 System，检查初始化、注册和托管关系 |
| 撤销 | `RegisterUndo(() => ...)` 捕获本次执行的恢复动作 | `RegisterUndo(host => ...)` 是同一机制的类型化便捷入口 |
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

System、运行时 CLI、编辑器都通过 `CommandExecutor` 执行，并使用 `CommandHistory<TContext>` 保存最近五次成功的修改。每个调用通道拥有自己的历史；执行后从原通道撤销。无参、有参、同步、异步命令使用相同的撤销契约。

- 命令成功修改后调用 `RegisterUndo(() => ...)`，在局部变量中捕获本次目标、旧值或实际变化量。类型化 CLI 基类另提供 `RegisterUndo(host => ...)`，底层使用同一份记录。
- 撤销回调返回 `true` 后消费记录；返回 `false` 或抛异常保留记录供重试。失败执行、取消和失效的异步完成不入历史。
- 只读命令覆盖 `IsReadOnly => true`，不占历史。没有注册 `RegisterUndo(...)` 的操作也不进入撤销栈，不占容量，也不影响已有的撤销记录。
- `UndoCommand()` 只撤销 System 历史的最新记录；`UndoCommand<T>()` 还要求最新记录属于 T，不会跳过其他入栈记录。CLI 和编辑器同样只撤销最新记录。
- 异步业务调用使用 `await system.ExecuteCommandAsync<TCommand, TParameter>(parameter)`。同步 `ExecuteCommand` 会在执行前拒绝异步命令。待完成时拒绝撤销；命令注销再注册会使旧记录失效。

<a id="command-undo"></a>

### 统一撤销

普通 `PMR_BaseCommand` 无需实现 `Undo()`，也不需要额外撤销标签。下面保存为 `AddCoinsCommand.cs`，复用快速开始中的 `PlayerSystem` 和 `PlayerModel`：

```csharp
using PMR;
using PMR_Command;

[RegisterCLICommand(typeof(PlayerSystem), "addcoins", "<amount>")]
public sealed class AddCoinsCommand : PMR_BaseCommand<int>, ICommandStatus
{
    public bool LastSucceeded { get; private set; }

    public override void Execute(int value)
    {
        LastSucceeded = false;
        var target = MainFrameWork.GetModel<PlayerModel>();
        if (!(Owner is PlayerSystem system) || !system.TryAdjustCoins(value)) return;
        RegisterUndo(() => ReferenceEquals(MainFrameWork.GetModel<PlayerModel>(), target)
            && system.TryAdjustCoins(-value));
        LastSucceeded = true;
    }
}
```

依次执行 `/addcoins 10`、`/addcoins 20`、`/undo`、`/undo`，会分别扣回 20 和 10。System 的连续 `ExecuteCommand` / `UndoCommand` 使用同样的记录和顺序规则。闭包应捕获本次局部值，避免引用会被下次执行改写的命令字段；框架不再浅拷贝命令。

`ICommandStatus.LastSucceeded` 报告执行结果；未实现该接口时，`void Execute` 正常返回视为已调用。业务拒绝应返回明确状态或抛出异常。撤销结果由回调的 `bool` 决定。

迁移旧命令：删除 `[RegisterCommandUndo]` 和 `Undo()` / `OnUndo()`，把恢复逻辑放入本次执行的 `RegisterUndo` 回调。`ICliUndoSource`、`CliUndoAction` 和 `CanUndo` 已移除；完成和结果接口统一为 `PMR_Command.IAsyncCommand` / `ICommandStatus`。直接业务调用改用宿主的执行 API；原始 `Execute` 是业务实现入口，绕过执行器不会建立历史，且不能登记撤销动作。自定义集成使用 `CommandExecutor.Execute[Async]`，将返回结果交给自己的 `CommandHistory`，或释放结果。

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

`CliCommand` 只需要实现 `OnExecute` 并登记回调；撤销由所有命令共用的执行历史负责。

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

System 同样保存最近五次成功修改的独立记录，连续两次执行可分别撤销。`UndoCommand()` 返回 `CommandUndoResult`；带类型的版本只允许撤销最新且类型匹配的记录。不同通道的历史相互独立。

### 查询与执行

Editor 测试命令继承 `PMR.Editor.EditorCommand`，添加 `[EditorCommandAttribute("name", "<参数>", "说明")]` 并实现 `Execute(CliContext context)`。代码放入 Editor 专用程序集，引用 `PMRFrameworkEditor` 和 `PMRFramework`；不注册到 System，也不会进入 Player 构建。它与 CLICommand 共用控制台和查询面板，固定归入 `EditorCommand` 分组，非 Play 状态也可执行，无需 `/gm -1`。查询命令覆盖 `IsReadOnly => true`，可撤销修改调用 `RegisterUndo(() => ...)`。

`/editor.echo test` 可测试 Editor 通道输出。AI 复用 `pmr_cli` 的 `list/execute/result/history/undo`，或调用 `PMR.Editor.PMR_CLIBridge.Execute(...)`；列表的 `group="EditorCommand"`、`requiresAuthority=false` 标明此类命令。

| EditorCommand 输入 | 用途 |
| --- | --- |
| `ToolBarUse Window/General/Console` | 执行 Unity 顶部菜单路径，示例打开 Console |
| `ToolBarUse PMR_Framework/Debug/PMR CLI 命令查询` | 打开 PMR CLI 命令查询面板，路径包含空格也可直接输入 |
| `AssetPing "Assets/My Folder/Config.asset"` | 在 Project 中定位资源；也支持 Packages 路径 |
| `SelectionInfo` | 查看当前选中对象的名称、类型、ID 和资源路径 |

为接收单个路径参数的 EditorCommand 添加 `[EditorCommandPathMapping]`，即可启用独立的名称映射。通用 SO 类型为 `EditorCommandPathMappingConfig`，每个命令的数据位于 `Assets/PMRProjectSettings/CLI/<命令名>PathMappings.asset`。在 CLI 控制台展开“EditorCommand 路径映射”并选择命令，或在命令查询中选中该命令，即可创建 SO、增删“名称 → 路径”。

AI 也可通过 `pmr_cli` 的 `mapping_get`、`mapping_set`、`mapping_remove` 读写同一份 SO。以命令名作为 `command`，用 `mapping_alias` / `mapping_path` 修改单条映射，其他条目会保留。读取返回 `revision`，写入时传入 `expected_revision` 可检测期间的人工修改；冲突会返回最新配置而不写入。修改保存后立即生效，支持 Unity 的 Edit/Undo，不进入 CLI 撤销栈。详见 [AI 映射接口](Skills/pmr-cli-ai/SKILL.md#edit-path-mappings)。

ToolBarUse 和 AssetPing 已接入；前者的 `ToolBarUsePathMappings.asset` 默认提供 `Console`、`CLI`、`CLICommands`，例如输入 `ToolBarUse Console` 打开 Console。名称不区分大小写，支持中文和空格；改动保存后下一次执行立即生效。执行前自动把完整参数文本匹配为路径，不递归展开；未命中或缺少 SO 时保留原参数。重复名称或空目标路径会报错。AI 列表通过 `supportsPathMapping` 标记能力，并在 `pathMappingConfigs` 中返回各命令的资源路径和映射，数据互不混用。

控制台可省略前导 `/`；AI 桥的 `execute.command` 使用 `/ToolBarUse 路径` 等完整 CLI 文本。路径可用成对单/双引号包裹。`ToolBarUse` 返回菜单是否成功触发，不能保证菜单后续异步工作已经完成；菜单不存在或当前不可执行时报告失败。它不注册 CLI Undo，因此不进入撤销栈，也不影响之前的撤销记录；如该操作支持 Unity Undo，可用 Unity 的 `Edit/Undo`。`AssetPing` 和 `SelectionInfo` 不修改项目数据，也不进入 CLI 撤销历史。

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
| `/undo` | 撤销当前通道最近一条有 Undo 凭据的记录 |
| `/clear` | 清除当前控制台记录 |

帮助、Tab 补全和查询面板只显示宿主已注册、初始化并处于当前作用域的命令，空分类隐藏；帮助和补全还会按会话权限过滤。Tag 不改变执行名，仍使用 `/coins 10`。直接输入未就绪命令也不会创建宿主。

CLI 默认作用域包含 Global System，以及 Unity 当前活动场景的 Scene System。默认运行时权限谓词为 `Debug.isDebugBuild`，可通过 `RuntimeAuthority` 调整；`/gm -1` 只在谓词允许时开启。业务仍需执行自己的权限和参数校验。

<a id="runtime-cli-ui"></a>

### 接入游戏内 CLI

CLI 执行服务和输入组件都属于框架核心 `CLIRunTimeCore/`，统一编译入 `PMRFramework`。`CLIRuntimeHelper` 无需 PMR UI 模块；可选模块只消费核心 API，不提供另一份 Helper。

1. 满足 Addressables、uGUI 与 TextMeshPro 依赖，在启动场景放置 `MainFrameWork`，等待框架和命令宿主就绪。
2. 在自己的 Canvas 输入区添加 `PMR > CLI > CLI Runtime Helper`，设置 `Input`（TMP 输入框）；按需设置 `Submit Button`、`Hint Text`、`Output Text`。
3. Helper 自动处理 Enter/按钮提交、Tab 补全和 ↑↓ 历史。普通文本通过 `On Text Input` 交回业务；命令输出可通过 `On Output` / `On Log` 追加到自己的显示区域。不要再重复绑定输入框/按钮的提交事件。
4. 业务代码引用 Helper 时使用 `PMRFramework`；直接使用 TMP/uGUI 类型时另引 `Unity.TextMeshPro` / `UnityEngine.UI`。关闭 UI 只解绑监听，不释放核心或重置默认通道。

**旧版迁移：** 新核心中的 `CLIRunTimeCore/CLIRuntimeHelper.cs` 沿用原脚本 GUID。移除旧 `Modules/pmr_-ui/Runtime/CLI/CLIRuntimeHelper.cs` 及旧位置 `.meta`，移除 `PMR.UI.CLI.asmdef` 及 `.meta`，并从业务 asmdef 删除 `PMR.UI.CLI` 引用，只保留核心的一份脚本和原 GUID。手动搬移时同时移动脚本与 `.meta`。框架更新保留 `Modules`，不会自动清理旧模块；重新编译后检查场景、Prefab 和 UnityEvent 引用。详细接线与生命周期见 [CLI 参考](Skills/pmr-framework/references/cli.md#connect-a-runtime-ui)。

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
- `COMMAND_REJECTED`：命令报告业务失败，不加入撤销历史。
- `HOST_UNAVAILABLE`、`AUTHORITY_REQUIRED`、`INVALID_ARGUMENT`：宿主、权限或参数不满足。
- `BUSY`：上一项操作仍未完成。

`Succeeded` 对已完成的 `SUCCEEDED` 和 `INVOKED` 都返回 `true`。需要确认业务成功时，检查 `Completed && HasBusinessResult && BusinessSucceeded`；普通 Command 可实现 `ICommandStatus` 提供该状态。

默认调用器支持一个基础数值、布尔、字符、枚举或字符串参数，或无参 Command 上一个带 `CommandParameter` 的可写字段。复杂语法实现 `ICliArgumentCommand`，继承 `CliCommand` 时通过 `ExecuteWith(...)` 保留校验与结果追踪。

每个通道保留最多 200 条输出，以及最近 5 次执行成功、非只读且注册了 `RegisterUndo(...)` 的操作，只能撤销最新入栈记录。失败、只读和没有撤销凭据的操作均不入栈，不占用容量，也不改变下一条撤销目标。异步完成前拒绝 Undo，撤销失败保留记录。历史超限淘汰或会话重置只释放凭据，不回滚已执行的操作。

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

属性启动代码在 `AttributeRegistration/` 中将注册信息写入运行时注册表；CLI 参数转换由 `CLIRunTimeCore/` 负责。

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
| `PMR_Framework > Debug > PMR CLI 命令查询` | 独立查询窗口：搜索、用法、宿主和脚本定位；常用、自定义文件夹，以及从模板新建 CLICommand / EditorCommand |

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
| [CLIRunTimeCore](CLIRunTimeCore/) | CLI 元数据、解析、会话、结果、撤销凭据及 CLIRuntimeHelper 输入接入 |
| [Editor](Editor/) | 核心编辑器工具与 CLI 编辑器适配 |
| [Skills](Skills/) | 按任务组织的架构与工作流参考 |
| [Tests~/CommandUndo](Tests~/CommandUndo/) | Command 与 CLI 撤销回归检查（.NET 8，使用 Unity/宿主桩） |

运行时代码属于 `PMRFramework`，核心编辑器代码属于 `PMRFrameworkEditor`。进一步阅读：[核心架构](Skills/pmr-framework/references/architecture.md)、[开发流程](Skills/pmr-framework/references/workflows.md)、[CLI 参考](Skills/pmr-framework/references/cli.md)。AI 工作入口见 [AGENTS.md](AGENTS.md) 与 [Skill Bus](Skills/skill-bus/SKILL.md)。

<a id="faq"></a>

## 常见问题

**`GetSystem` / `GetModel` 返回空？** 检查入口是否存在、类型是否注册、查询的 Global / Scene 归属是否正确。查询不会自动创建对象或跨域寻找。

**`Ready` 后异步系统仍未完成？** `Ready` 只代表同步框架已建立；异步阶段需检查初始化进度或项目就绪信号。

**CLI 看不到命令？** 检查 `[RegisterCLICommand]`、宿主注册与初始化、活动场景和会话权限。继承 `CliCommand` 本身不会暴露命令，未就绪宿主和空分类不会显示。

**没有注册 Undo 的命令会怎样？** 命令照常执行，但不进入撤销栈，也不影响之前的撤销记录。`/undo` 撤销最近一条有凭据的记录；没有记录时返回 `UNDO_EMPTY`。只读命令声明 `IsReadOnly => true`；可逆修改调用 `RegisterUndo(...)` 提供恢复回调。

**场景卸载后对象仍存在？** Global 对象跨场景保留。只有登记到该场景入口的对象才按其生命周期清理，普通未登记 MonoBehaviour 不受 PMR 管理。

## 许可证

详见 [LICENSE](LICENSE)。
