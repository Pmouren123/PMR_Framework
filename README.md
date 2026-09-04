# PMR Framework

PMR Framework 是一套 Unity 运行时框架，用来统一管理游戏系统、游戏数据、事件和场景生命周期。

普通项目只需要记住三件事：

1. 启动场景放一个 `MainFrameWork`。
2. 业务逻辑写在 `PMR_BaseSystem` 中。
3. 游戏状态写在 `PMR_BaseModel` 中。

## 一、开始使用

### 1. 放置全局入口

在 Unity 菜单中选择：

`GameObject > PMR_Framework > MainFrameWork`

整个项目只放一个。它会跨场景保留。

### 2. （需要存档时）添加 Storage System

选中 `MainFrameWork` 对象，点击 **Add Component**，添加 `PMR_StorageSystem`。

Storage System 默认支持 JSON、Binary 和 PlayerPrefs。它不需要额外的注册脚本。

### 3. 管理场景对象（可选）

场景有自己的 System 或 Model 时，在该场景选择：

`GameObject > PMR_Framework > ScenesFramework`

场景卸载时，属于它的 System 和 Model 会自动清理。没有 `ScenesFramework` 的对象按全局对象管理。

## 二、三个核心概念

| 类型 | 负责什么 | 常见例子 |
| --- | --- | --- |
| `System` | 执行逻辑，连接 Unity 生命周期 | 战斗、输入、计时、任务 |
| `Model` | 保存状态，只放数据 | 玩家金币、关卡进度、背包 |
| `Event` | 通知状态发生变化 | 金币变化、任务完成 |

简单判断：需要“做事”就写 System，需要“记住数据”就写 Model，需要“告诉别人”就发 Event。

## 三、完整示例：玩家金币

下面的示例展示一个常见的全局玩家数据流程：创建 Model、由 System 修改数据、保存和读取。

### PlayerModel.cs

```csharp
using PMR;
using PMR_Model;

[System.Serializable]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
    public int Level = 1;
}
```

`PMR_BaseModel` 子类由框架直接创建，不需要 Bootstrap、工厂或其他注册代码。普通类保留公开无参构造函数即可（不写构造函数就是公开无参构造）。

### PlayerSystem.cs

```csharp
using PMR;

public sealed class PlayerSystem : PMR_BaseSystem
{
    private PlayerModel player;
    private ModelStorageSkill storage;

    protected override void OnInitSystem()
    {
        player = MainFrameWork.GetModel<PlayerModel>();
        if (player == null)
            player = MainFrameWork.CreateModel<PlayerModel>();
        storage = new ModelStorageSkill(player);
    }

    public void AddCoins(int amount)
    {
        player.Coins += amount;
    }

    public void Save()
    {
        storage.Save("player", StorageBackend.Json);
    }

    public bool Load()
    {
        return storage.Load("player", StorageBackend.Json);
    }
}
```

### 在 Unity 中放置

1. 将 `PlayerSystem` 挂到 `MainFrameWork` 对象上，使它成为全局 System。
2. 确认同一个对象上有 `PMR_StorageSystem`（不需要存档时可以省略）。
3. 在其他脚本中调用：

```csharp
PlayerSystem player = MainFrameWork.GetSystem<PlayerSystem>();
player.AddCoins(100);
player.Save();
bool success = player.Load();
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

// 修改金币后通知其他系统
PlayerEvents.CoinsChanged.Invoke(player.Coins);

// 监听和取消监听
PlayerEvents.CoinsChanged.Register(OnCoinsChanged);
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

### 存档能力

`ModelStorageSkill` 是一个装饰器，不是 Model 基类。它实现 `IModelSkill`，包装一个 Model 后提供 `Save` 和 `Load` 方法。普通 Model 不需要实现任何存档接口：

```csharp
ModelStorageSkill storage = new ModelStorageSkill(player);
storage.Save("player", StorageBackend.Json);
storage.Load("player", StorageBackend.Json);
```

不需要存档的 Model 只继承 `PMR_BaseModel` 即可。

## 七、可选模块

| 模块 | 用途 | 目录 |
| --- | --- | --- |
| `pmr_-audio` | 音频播放、配置和对象池 | `Modules/pmr_-audio/` |
| `pmr_-excel` | ScriptableObject 与 Excel 互相导入导出 | `Modules/pmr_-excel/` |
| `pmr_-storage` | JSON、Binary、PlayerPrefs 存档 | `Modules/pmr_-storage/` |
| `pmr_-ui` | 面板、弹窗、层级和 UI 对象池 | `Modules/pmr_-ui/` |

## 八、常见问题

**System 获取不到？**

确认场景中存在 `MainFrameWork`，脚本继承了 `PMR_BaseSystem`，并使用了正确的入口。全局 System 用 `MainFrameWork.GetSystem<T>()`，场景 System 用 `ScenesFramework.Current.GetSystem<T>()`。

**Model 创建失败？**

确认类型继承 `PMR_BaseModel`，并且有公开无参构造函数。不要用 `GetModel` 代替 `CreateModel`。

**保存失败？**

确认已经安装 `pmr_-storage` 模块，并把 `PMR_StorageSystem` 挂到 `MainFrameWork` 对象上。使用存档时用 `ModelStorageSkill` 包装 Model。

**场景卸载后数据没有清理？**

确认场景中放置了 `ScenesFramework`。全局 Model 和全局 System 本来就会跨场景保留。

## 目录速览

- `Base/`：System、Model、Event 和通用工具
- `Core/`：框架入口、场景管理、注册和生命周期
- `Interfaces/`：公共接口
- `Modules/`：可选模块
- `Editor/`：Unity 编辑器工具

## 许可证

详见 [LICENSE](LICENSE)。
