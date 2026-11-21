<p align="center">
  <img src="Branding/PMR_Logo.svg" alt="PMR Framework logo" width="128" height="128">
</p>

<h1 align="center">PMR Framework</h1>

<p align="center"><strong>v2.0.0</strong></p>

<p align="center">面向 Unity 的模块化核心运行时框架</p>

<p align="center">
  <a href="./README.md" aria-current="page"><img src="https://img.shields.io/badge/简体中文-当前语言-2F81F7?style=flat-square" alt="简体中文（当前语言）"></a>
  <a href="./README.en.md"><img src="https://img.shields.io/badge/English-555555?style=flat-square" alt="English"></a>
</p>

PMR Framework 为 Unity 项目提供一套明确的运行时边界：

- `MainFrameWork` 管理全局 System、Model、服务和生命周期。
- `ScenesFramework` 管理一个 Unity Scene 内的场景 System、Model 和对象路由。
- `Command` 封装可执行操作，`Event` 负责通知，Model 保存权威状态。
- 模块通过独立程序集接入，核心不直接依赖网络、UI、存储等可选实现。

## 快速开始

### 1. 添加全局入口

在启动场景选择：

`GameObject > PMR_Framework > MainFrameWork`

项目只应保留一个 `MainFrameWork`。它会跨场景保留，并在初始化时创建全局管理器和已注册的 Global System、Global Model。

### 2. 创建业务类型

业务代码放在使用框架的项目或模块中，不要修改框架基类：

```csharp
using PMR;
using PMR_Model;

[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
}

[RegisterSystem(FrameworkType.Main)]
public sealed class PlayerSystem : PMR_BaseSystem
{
    private PlayerModel player;

    protected override void OnInitSystem()
    {
        player = MainFrameWork.GetModel<PlayerModel>();
    }

    public void AddCoins(int amount)
    {
        player.Coins += amount;
    }
}
```

带 `[RegisterSystem]` 或 `[RegisterModel]` 的类型由框架在对应入口创建。使用 `GetSystem`、`GetModel` 查询，不要再次调用 `CreateSystem` 或 `CreateModel`。

### 3. 调用 System

```csharp
PlayerSystem player = MainFrameWork.GetSystem<PlayerSystem>();
player.AddCoins(100);
```

如果类型没有注册特性，才使用显式创建：

```csharp
UnregisteredSystem system = PMR_Framework.CreateSystem<UnregisteredSystem>();
UnregisteredModel model = PMR_Framework.CreateModel<UnregisteredModel>();
```

显式创建要求目标归属域中还没有同类型实例；创建失败时 `TryCreateSystem` / `TryCreateModel` 返回 `false`。

## 核心概念

| 类型 | 职责 | 说明 |
| --- | --- | --- |
| `System` | 执行逻辑 | `MonoBehaviour`，连接 Unity 生命周期和服务 |
| `Model` | 保存状态 | 纯 C# 对象，只保存业务数据 |
| `Command` | 执行操作 | 由 System 持有，可执行和撤销 |
| `Event` | 发送通知 | 告知状态变化，不作为状态存储 |

建议保持以下边界：System 负责行为，Model 负责状态，Command 负责一次操作，Event 负责通知。持久化由 Storage 等独立模块负责。

### 业务代码结构建议

推荐采用 `System / Command` 结构组织业务：System 负责业务入口、流程编排、依赖获取和 Unity 生命周期；Command 负责一个明确的可执行操作，并在需要时实现撤销；Model 只保存业务状态，不承载流程编排或 Unity 对象引用。复杂流程可以由 System 组合多个 Command，Command 再通过 Model 读写状态。

## 全局与场景归属

PMR 有两个独立的注册域：`Global` 和 `Scene`。

- `MainFrameWork.GetSystem<T>()`、`MainFrameWork.GetModel<T>()` 默认只查 Global。
- `ScenesFramework` 的同名 API 只查该实例所属 Scene。
- 查询不会跨域回退，也不会因为查询失败而创建对象或启动其他场景。
- 同一个类型可以同时存在一个 Global 实例和多个 Scene 实例。
- 场景卸载时，该场景的 System、Model 会被清理；Global 对象继续存在。

当场景拥有自己的运行时对象时，在场景中选择：

`GameObject > PMR_Framework > ScenesFramework`

在 Inspector 中设置唯一的 `Framework Key`，例如 `BattleRoom`。场景 System 可以显式注册：

```csharp
private void Awake()
{
    PMR_Framework.RegisterSystem(FrameworkType.Scene, "BattleRoom", this);
}
```

也可以使用自动注册：

```csharp
[RegisterSystem(FrameworkType.Scene, "BattleRoom")]
public sealed class BattleSystem : PMR_BaseSystem { }

[RegisterModel(FrameworkType.Scene, "BattleRoom")]
public sealed class BattleModel : PMR_BaseModel { }
```

进入场景后使用对应入口查询：

```csharp
ScenesFramework scene = ScenesFramework.Current;
BattleSystem system = scene.GetSystem<BattleSystem>();
BattleModel model = scene.GetModel<BattleModel>();
```

叠加加载多个 Scene 时，每个 Unity Scene 最多接受一个 `ScenesFramework`。需要明确选择时使用 `ScenesFramework.GetSceneFrameworks()` 或 `MainFrameWork.Current.SceneFrameworks`，不要依赖 `Current` 推断归属。

## 查询与初始化规则

默认查询没有生命周期副作用：

```csharp
PlayerSystem system = MainFrameWork.GetSystem<PlayerSystem>();
MainFrameWork.TryGetModel(out PlayerModel model);
bool exists = MainFrameWork.HasSystem<PlayerSystem>();
```

只有显式传入 `initializeIfNeeded: true` 才会初始化已经找到的对象：

```csharp
PlayerSystem system = MainFrameWork.GetSystem<PlayerSystem>(initializeIfNeeded: true);
MainFrameWork.TryGetModel(out PlayerModel model, initializeIfNeeded: true);
```

这个开关不会创建缺失对象、改变对象归属或初始化其他 Scene。`HasSystem` 和 `HasModel` 始终只检查注册状态。

## 生命周期与更新

`PMR_BaseSystem` 提供以下生命周期钩子：

```csharp
protected override void OnRegisterSystem(PMR_SystemRegistrationInfo registration) { }
protected override void OnInitSystem() { }
protected override void OnDisposeSystem() { }
protected override void OnUnregisterSystem(PMR_SystemRegistrationInfo registration) { }
protected override void OnSceneRuntimeDestroying() { }
```

只有需要框架统一排序的逻辑才实现更新接口：

```csharp
public sealed class TickSystem : PMR_BaseSystem, IUpdateSystem, ILateUpdateSystem
{
    public void OnSystemUpdate() { }
    public void OnSystemLateUpdate() { }
}
```

可用接口：

- `IUpdateSystem.OnSystemUpdate()`
- `ILateUpdateSystem.OnSystemLateUpdate()`
- `IFixedUpdateSystem.OnSystemFixedUpdate()`
- `IAsyncInitSystem.OnAsyncInit()`

`Priority` 越小越早执行；相同优先级按注册顺序执行。`MainFrameWork.Ready` 只表示同步管理器已建立，不等于所有异步初始化已经完成。需要等待异步阶段时，读取 `PMR_SystemMgr.IsAsyncInitializing` / `AsyncInitProgress`，或建立项目自己的就绪屏障。

## Model

Model 必须继承 `PMR_BaseModel`，并保留公开无参构造函数：

```csharp
[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;

    protected override void OnInitModel() { }
    protected override void OnDisposeModel() { }
}
```

`PMR_BaseModel` 也提供简单的键值数据存储：

```csharp
model.Set("LastReward", 100);
int reward = model.Get("LastReward", 0);
model.TryGet("LastReward", out int value);
model.Remove("LastReward");
model.ClearData();
```

直接 `new` 出来的 Model 不受框架管理。需要由框架持有的实例，应通过 `MainFrameWork` 或所属 `ScenesFramework` 创建、查询和销毁：

```csharp
MainFrameWork.DestroyModel<PlayerModel>();
scene.DestroyModel<BattleModel>();
```

## Command

Command 是纯 C# 操作，由 System 持有。使用 `[RegisterCommand]` 时，System 创建后框架会自动构造 Command。一个 Command 也可以同时注册到多个 System：

```csharp
using PMR_Command;

[RegisterCommand(typeof(PlayerSystem))]
[CommandTag("资源")]
[CommandInstruction("增加金币", "填写金币数量后点击 Execute；Undo 撤销最近一次成功执行。")]
public sealed class AddCoinsCommand : BaseCommand<int>
{
    private PlayerModel executedModel;
    private int lastAmount;

    public override void Execute(int parameter)
    {
        PlayerModel model = MainFrameWork.GetModel<PlayerModel>();
        if (model == null) return;
        executedModel = model;
        lastAmount = parameter;
        model.Coins += parameter;
    }

    public override void Undo()
    {
        if (executedModel == null) return;
        executedModel.Coins -= lastAmount;
        executedModel = null;
    }
}
```

`CommandTag` 和 `CommandInstruction` 位于 `PMR` 命名空间，仅提供编辑器显示元数据，不改变注册或执行行为。运行时打开 `PMR_Framework/Debug/System Panel` 并选中宿主 System，命令卡片会显示标签、标题和说明。`CommandTag` 可重复添加；两种特性均可继承，派生类的 `CommandInstruction` 覆盖基类说明。未填写标题时显示命令类名，未添加特性的命令保持原有显示。

多个 System 可以一次填写：

```csharp
[RegisterCommand(typeof(PlayerSystem), typeof(BattleSystem))]
public sealed class AddCoinsCommand : BaseCommand<int> { /* ... */ }
```

框架会为每个 System 实例分别创建并托管一个 Command 实例。

在所属 System 中执行：

```csharp
ExecuteCommand<AddCoinsCommand, int>(10);
UndoCommand<AddCoinsCommand>();
```

每个 System 对同一种具体 Command 只持有一个实例。不要在每次执行时直接 `new` 一个临时 Command；未注册实例没有 Owner，也不会参与 System 生命周期清理。

Command 自行保存撤销所需的目标和执行状态；框架不会自动维护撤销历史。此示例只撤销最近一次成功执行，重复 Undo 不会再次扣除；多次执行的完整撤销需要 Command 自行保存历史。

无参命令继续使用 `BaseCommand` 和 `ExecuteCommand<TCommand>()`。有参命令使用 `BaseCommand<T>`（或 `PMR_BaseCommand<T>` 别名），实现 `Execute(T parameter)`；`Undo()` 仍然无参。有参命令的无参 `Execute()` 会抛出 `InvalidOperationException`，不会用默认参数执行。两种 System 执行 API 都只查找已注册实例，不会自动创建；只有需要按需创建未标记的命令时，才显式调用 `RegisterCommand<TCommand>()`。

## Event

事件只传递通知，权威数据仍放在 Model：

```csharp
public static class PlayerEvents
{
    public static readonly PMR_Event<int> CoinsChanged = new PMR_Event<int>();
}

private void OnEnable()
{
    PlayerEvents.CoinsChanged.Register(OnCoinsChanged);
}

private void OnDisable()
{
    PlayerEvents.CoinsChanged.UnRegister(OnCoinsChanged);
}

private void OnCoinsChanged(int value) { }
```

事件会使用调用快照分发，并隔离单个监听器异常。Unity 对象销毁后监听会自动移除；普通 C# 对象仍需在生命周期结束时显式取消监听。`Register` 的 scope 参数只是诊断元数据，不会自动替代 `UnRegister`。

## SceneGameObjectRouter（可选）

在场景任意物体上添加 `SceneGameObjectRouter`，它会自动注册到**自身 Unity Scene 中已接受的第一个 `ScenesFramework`**。它不会创建框架，也不会跨场景寻找目标。

Inspector 可以从同场景物体生成路径，例如：

```text
BattleRoom/Root/Player
```

也可以使用自定义别名。路径区分大小写，重复路径查询返回空；被销毁、移动到其他 Scene 的目标不会返回。每个 `ScenesFramework` 只接受一个 Router。

```csharp
ScenesFramework scene = ScenesFramework.Current;
GameObject player = scene.Router("BattleRoom/Root/Player");
scene.TryGetGameObject("Player", out player);
scene.RegisterGameObject("Player", player);
scene.UpdateGameObject("Player", replacement);
scene.UnregisterGameObject("Player");
scene.ClearGameObjects();
```

路由操作只修改映射，不会创建、销毁或移动 GameObject。没有 Router 时，查询返回 `null` / `false`，清空操作为空操作。

## 服务与显式注册

框架提供全局服务容器，也支持 Scene 容器。需要在 `MainFrameWork.Awake` 前注册的服务、System 工厂、注入器或流程元数据，应通过 `PMR_RuntimeRegistry` 的显式 API 注册。核心运行时不会扫描玩家程序集或使用反射发现这些内容。

常见入口包括：

```csharp
PMR_RuntimeRegistry.RegisterService<IClock>(
    "game-clock",
    () => new GameClock());
PMR_RuntimeRegistry.RegisterSystem<GameplaySystem>(PMR_RegistrationScope.Global);
PMR_RuntimeRegistry.RegisterModel<PlayerModel>(PMR_RegistrationScope.Global);
```

属性注册（`[RegisterSystem]`、`[RegisterModel]`、`[RegisterCommand]`）由 `AttributeRegistration` 在框架启动前写入运行时注册表。

## 编辑器工具

- `GameObject > PMR_Framework > MainFrameWork`：创建全局入口。
- `GameObject > PMR_Framework > ScenesFramework`：创建场景入口。
- `PMR_Framework/Debug/System Panel`：Play Mode 下左侧点选一个运行时 System，右侧才读取并绘制该 System 已注册的 Command；未选择 System 或仅选择分类时不加载命令。保留 Global/Scene 分类、搜索、刷新、All/Global/Scene scope 筛选和可拖动分割线；选中 System 可用 Script/Object，命令行可用 Script/Execute/Undo。
- `PMR_Framework > 模块 > 包管理器`：扫描、导入、更新和删除本地 PMR 模块。
- `PMR_Framework > 模块 > 模块编辑器`：编辑模块配置、官方注册表和整合包。
- `PMR_Framework > 模块 > 创建器`：生成模块工作区骨架。

面板的泛型参数输入支持 `string`、`bool`、`int`、`long`、`float`、`double`、枚举、`Vector2`、`Vector3`、`Vector4`、`Vector2Int`、`Vector3Int`、`Color`、`Rect`、`Bounds`，以及 `UnityEngine.Object` 和其派生类型。其他参数类型显示不支持并禁用 Execute，Undo 和 Script 仍可用；运行时代码不受面板输入类型限制，可以传入任意 T。

模块 JSON 的依赖关系属于编辑器侧包管理信息，不会改变运行时 System 的注册或启用。模块的运行时配置应由具体模块 System 或资源持有。

## 目录结构

```text
Base/                 可复用基类：System、Model、Command、Event
Core/                 入口、生命周期、注册、服务和场景运行时
Interfaces/           System、Model、Command、更新接口
Utilities/            对象池、集合、数学和诊断工具
AttributeRegistration/属性注册到 PMR_RuntimeRegistry 的启动代码
Editor/               Unity 编辑器工具，不进入 PMRFramework 运行时程序集
Modules/              可选模块；模块协议和实现由各模块维护
```

核心程序集是 `PMRFramework`；编辑器代码位于 `PMRFrameworkEditor`。可选模块应通过自己的程序集引用核心，核心不反向引用模块实现。

## 常见问题

### `GetSystem<T>()` 返回 `null`

确认：

1. 启动场景存在 `MainFrameWork`。
2. 类型继承 `PMR_BaseSystem`。
3. 类型带 `[RegisterSystem]`，或组件在 `Awake` 中显式调用 `PMR_Framework.RegisterSystem(...)`。
4. 查询入口与对象归属一致：Global 使用 `MainFrameWork`，Scene 使用对应 `ScenesFramework`。

### `GetModel<T>()` 查不到场景数据

确认场景中存在已接受的 `ScenesFramework`，并且 Model 使用了相同的 Scene key。Scene 查询不会回退到 Global。

### `MainFrameWork.Ready` 后仍有系统未完成

`Ready` 只代表同步框架已建立。异步系统仍可能在初始化；使用 `PMR_SystemMgr.IsAsyncInitializing`、`AsyncInitProgress` 或项目级就绪信号。

### 场景卸载后对象仍存在

只有登记到该 `ScenesFramework` 的对象会随场景退出清理。Global System、Global Model 会跨场景保留；未登记的普通 MonoBehaviour 不由 PMR 管理。

## 许可证

详见 [LICENSE](LICENSE)。
