# PMR Framework

PMR Framework 是一套 Unity 核心运行时框架，用来管理游戏系统、游戏数据、命令、事件和场景生命周期。

普通项目只需要记住四件事：

1. 启动场景放一个 `MainFrameWork`。
2. 业务逻辑写在 `PMR_BaseSystem` 中。
3. 游戏状态写在 `PMR_BaseModel` 中。
4. 可复用的操作写成 `BaseCommand`，由调用方直接 `new`。

## 一、开始使用

### 1. 放置全局入口

在 Unity 菜单中选择：

`GameObject > PMR_Framework > MainFrameWork`

整个项目只放一个。它会跨场景保留。

### 2. 管理场景对象（可选）

场景有自己的 System 或 Model 时，在该场景选择：

`GameObject > PMR_Framework > ScenesFramework`

场景卸载时，属于它的 System 和 Model 会自动清理。没有 `ScenesFramework` 的对象按全局对象管理。

## 二、四个核心概念

| 类型 | 负责什么 | 常见例子 |
| --- | --- | --- |
| `System` | 执行逻辑，连接 Unity 生命周期 | 战斗、输入、计时、任务 |
| `Model` | 保存状态，只放数据 | 玩家金币、关卡进度、背包 |
| `Command` | 封装一次可直接执行的操作 | 修改数据、提交请求、触发操作 |
| `Event` | 通知状态发生变化 | 金币变化、任务完成 |

简单判断：需要连接 Unity 生命周期就写 System，需要“记住数据”就写 Model，需要封装一次操作就写 Command，需要“告诉别人”就发 Event。

`Command` 是框架自带的核心类型，但不进入 `PMR_Framework` 管理。Command 实例由业务代码直接创建和持有，框架不会自动注册、初始化或销毁它。

## 三、完整示例：玩家金币

下面的示例展示一个常见的全局玩家数据流程：创建 Model，由 System 修改数据。

### PlayerModel.cs

```csharp
using PMR_Model;

[System.Serializable]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
    public int Level = 1;
}
```

`PMR_BaseModel` 子类由框架直接创建，不需要 Bootstrap、工厂或其他注册代码。普通类保留公开无参构造函数即可。

### PlayerSystem.cs

```csharp
using PMR;

public sealed class PlayerSystem : PMR_BaseSystem
{
    private PlayerModel player;

    protected override void OnInitSystem()
    {
        player = MainFrameWork.GetModel<PlayerModel>();
        if (player == null)
            player = MainFrameWork.CreateModel<PlayerModel>();
    }

    public void AddCoins(int amount)
    {
        player.Coins += amount;
    }
}
```

### 在 Unity 中放置

1. 将 `PlayerSystem` 挂到 `MainFrameWork` 对象上，使它成为全局 System。
2. 在其他脚本中调用：

```csharp
PlayerSystem player = MainFrameWork.GetSystem<PlayerSystem>();
player.AddCoins(100);
```

### 场景数据

场景专属 Model 使用该场景的 `ScenesFramework`：

```csharp
ScenesFramework scene = ScenesFramework.Current;
PlayerModel model = scene.CreateModel<PlayerModel>();
PlayerModel sameModel = scene.GetModel<PlayerModel>();
```

同一个 Model 类型可以同时有一个全局实例和多个场景实例，它们互不影响。

## 四、事件通知（可选）

事件只传递通知，数据仍然放在 Model 中。建议按功能建立一个静态事件类：

```csharp
using PMR;

public static class PlayerEvents
{
    public static readonly PMR_Event<int> CoinsChanged = new PMR_Event<int>();
}

PlayerEvents.CoinsChanged.Register(OnCoinsChanged);
PlayerEvents.CoinsChanged.Invoke(100);
PlayerEvents.CoinsChanged.UnRegister(OnCoinsChanged);
```

非 Unity 对象的监听者必须在自己的生命周期结束时取消监听。System 可以在 `OnDisposeSystem` 中完成这件事。

## 五、更新顺序

只有需要框架统一排序的逻辑才实现以下接口：

| 接口 | 方法 | 用途 |
| --- | --- | --- |
| `IUpdateSystem` | `OnSystemUpdate()` | 普通帧更新 |
| `ILateUpdateSystem` | `OnSystemLateUpdate()` | LateUpdate 阶段 |
| `IFixedUpdateSystem` | `OnSystemFixedUpdate()` | 物理帧更新 |

`Priority` 越小越早执行；相同 Priority 按注册顺序执行。不需要每帧执行的 System 不必实现这些接口。

## 六、常用 API

### 全局 System

```csharp
MainFrameWork.GetSystem<PlayerSystem>();
MainFrameWork.TryGetSystem(out PlayerSystem player);
MainFrameWork.HasSystem<PlayerSystem>();
```

### Model

```csharp
MainFrameWork.CreateModel<PlayerModel>();
MainFrameWork.GetModel<PlayerModel>();
MainFrameWork.TryGetModel(out PlayerModel player);
MainFrameWork.HasModel<PlayerModel>();
MainFrameWork.DestroyModel<PlayerModel>();
```

`GetModel` 只查询，不会自动创建；创建时使用 `CreateModel<T>()`。Model 必须继承 `PMR_BaseModel`。

### Command

Command API 位于 `PMR_Command` 命名空间：

- 业务 Command 继承 `BaseCommand`（或 `PMR_BaseCommand`）。
- 通过 `new` 创建具体 Command 实例。
- 调用 `Execute()` 执行 Command。
- 调用 `Undo()` 撤回 Command。

Command 使用 `BaseCommand`（或兼容命名的 `PMR_BaseCommand`），直接通过 `new` 创建：

```csharp
using PMR_Command;

public sealed class AddCoinsCommand : BaseCommand
{
    private readonly PlayerModel player;
    private readonly int amount;

    public AddCoinsCommand(PlayerModel player, int amount)
    {
        this.player = player;
        this.amount = amount;
    }

    public override void Execute()
    {
        player.Coins += amount;
    }

    public override void Undo()
    {
        player.Coins -= amount;
    }
}

var command = new AddCoinsCommand(player, 100);
command.Execute();
command.Undo();
```

Command 不需要 `MainFrameWork.CreateCommand` 或其他注册代码；谁创建实例，谁负责它的引用和使用范围。

## 七、常见问题

**System 获取不到？**

确认场景中存在 `MainFrameWork`，脚本继承了 `PMR_BaseSystem`，并使用了正确的入口。全局 System 用 `MainFrameWork.GetSystem<T>()`，场景 System 用 `ScenesFramework.Current.GetSystem<T>()`。

**Model 创建失败？**

确认类型继承 `PMR_BaseModel`，并且有公开无参构造函数。不要用 `GetModel` 代替 `CreateModel`。

**场景卸载后数据没有清理？**

确认场景中放置了 `ScenesFramework`。全局 Model 和全局 System 本来就会跨场景保留。

## 目录速览

- `Base/`：System、Model、Command、Event 和通用工具
- `Core/`：框架入口、场景管理、注册和生命周期
- `Interfaces/`：公共接口
- `Editor/`：Unity 编辑器工具

## 许可证

详见 [LICENSE](LICENSE)。
