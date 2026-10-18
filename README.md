<p align="center">
  <img src="Branding/PMR_Logo.svg" alt="PMR Framework logo" width="128" height="128">
</p>

<h1 align="center">PMR Framework</h1>

<p align="center"><strong>v2.0.0</strong></p>

<p align="center"><strong>Per Moudule Revolution</strong></p>

<p align="center">面向 Unity 的模块化核心运行时框架</p>

<p align="center">
  <a href="./README.md" aria-current="page"><img src="https://img.shields.io/badge/简体中文-当前语言-2F81F7?style=flat-square" alt="简体中文（当前语言）"></a>
  <a href="./README.en.md"><img src="https://img.shields.io/badge/English-555555?style=flat-square" alt="English"></a>
</p>

PMR Framework 是一套 Unity 核心运行时框架，用来管理游戏系统、游戏数据、命令、事件和场景生命周期。

普通项目只需要记住四件事：

1. 启动场景放一个 `MainFrameWork`。
2. 创建继承 `PMR_BaseSystem` 的业务子类，在子类中编写业务逻辑。
3. 创建继承 `PMR_BaseModel` 的数据子类，在子类中定义游戏状态数据。
4. 创建继承 `BaseCommand` 的具体命令子类，在子类中实现可复用的操作，由调用方直接 `new` 该子类。

这些基类由框架提供；项目业务应写在自己定义的子类中，而不是直接修改框架基类。例如：`PlayerSystem : PMR_BaseSystem`、`PlayerModel : PMR_BaseModel`、`AddCoinsCommand : BaseCommand`。

## 一、开始使用

### 1. 放置全局入口

在 Unity 菜单中选择：

`GameObject > PMR_Framework > MainFrameWork`

整个项目只放一个。它会跨场景保留。

### 2. 管理场景对象（可选）

场景有自己的 System 或 Model 时，在该场景选择：

`GameObject > PMR_Framework > ScenesFramework`

场景卸载时，登记到该 `ScenesFramework` 的 System 和 Model 会自动清理。

### 3. 场景物体路由（可选）

在目标场景的任意物体上添加 `SceneGameObjectRouter`，它会自动注册到**自身所在 Unity Scene** 的场景框架；不要求与框架挂在同一物体上。没有场景框架时不注册，也不会自动创建框架。每个场景框架最多接受一个 Router，额外的 Router 会被拒绝注册。

在 Router Inspector 拖入同场景物体，生成 `FrameworkKey/根物体/子层级` 路径，也可编辑为自定义别名。支持未激活物体；路径区分大小写，重复路径查询返回空。跨场景引用及已销毁物体不会被返回。

```csharp
ScenesFramework scene = ScenesFramework.Current;
scene.RegisterGameObject("Player", player);
GameObject target = scene.Router("Player");
scene.TryGetGameObject("Player", out target);
scene.UpdateGameObject("Player", replacement);
scene.UnregisterGameObject("Player");
scene.ClearGameObjects();
```

`GameObjectRouter` 通过 `ISceneGameObjectRouter` 暴露接口；`HasRouter` 可检查是否已配置。未配置时查询返回空，增删改返回 `false`，清空为空操作。增删改只修改路由映射，不创建、销毁或移动目标物体。

叠加加载多个场景时，每个 Unity Scene 只承认第一个 `ScenesFramework`，同场景后续框架会被忽略并记录警告；不同 Scene 的框架可以同时存在。`ScenesFramework.Current` / `ActiveSceneFramework` 返回已承认的第一个，不发出额外警告；需要区分归属时使用 `ScenesFramework.GetSceneFrameworks()` / `MainFrameWork.Current.SceneFrameworks` 获取列表并显式选择。此便捷入口不影响 Router 的注册边界：Router 永远不会向其他 Scene 的框架注册。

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
using PMR;
using PMR_Model;

[System.Serializable]
[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
    public int Level = 1;
}
```

`PMR_BaseModel` 子类由框架直接创建，普通类保留公开无参构造函数即可。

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

### 注册到 MainFrameWork 或 ScenesFramework

`System` 是 `MonoBehaviour`，通过挂载组件注册；`Model` 是普通 C# 对象，通过框架 API 注册。两者的注册方式不同。

#### 全局 System

1. 在场景中创建一个 `MainFrameWork`：`GameObject > PMR_Framework > MainFrameWork`。
2. 将 `PlayerSystem` 挂到 `MainFrameWork` 对象或它的子对象上。

在组件自己的生命周期中显式注册。注册调用可以早于 `MainFrameWork` 初始化，框架会暂存请求；框架初始化后会调用它的 `OnInitSystem`。全局 System 会跨场景保留。

```csharp
private void Awake()
{
    PMR_Framework.RegisterSystem(FrameworkType.Main, this);
}

PlayerSystem playerSystem = PMR_Framework.GetSystem<PlayerSystem>();
```

也可以把注册写在类声明上，组件会按 Attribute 注册：

```csharp
[RegisterSystem(FrameworkType.Main)]
```

#### 场景 System

1. 在目标场景中创建 `ScenesFramework`：`GameObject > PMR_Framework > ScenesFramework`。
2. 在 `ScenesFramework` Inspector 中设置唯一的 `Framework Key`，例如 `BattleRoom`。
3. 将场景 System 挂到该场景任意 GameObject（包括其子对象）上，并使用同一个 key 注册。

场景 System 的显式注册：

```csharp
private void Awake()
{
    PMR_Framework.RegisterSystem(FrameworkType.Scene, "BattleRoom", this);
}
```

同样可以直接标记场景 key：

```csharp
[RegisterSystem(FrameworkType.Scene, "BattleRoom")]
```

场景卸载时，登记到该 key 的 System 会注销并销毁。通过对应的场景入口获取：

```csharp
ScenesFramework scene = ScenesFramework.Current;
PlayerSystem sceneSystem = scene.GetSystem<PlayerSystem>();
```

`ScenesFramework.Current` 是当前场景入口的便捷引用；同时加载多个场景时，应保存并使用对应的 `ScenesFramework` 实例。

#### Model 注册

Model 是普通 C# 对象，由创建它的入口托管：

```csharp
// 全局 Model：跨场景保留
PlayerModel globalModel = MainFrameWork.GetModel<PlayerModel>();
if (globalModel == null)
    globalModel = MainFrameWork.CreateModel<PlayerModel>();

// 场景 Model：随 ScenesFramework 所属场景清理
ScenesFramework scene = ScenesFramework.Current;
PlayerModel sceneModel = scene.GetModel<PlayerModel>();
if (sceneModel == null)
    sceneModel = scene.CreateModel<PlayerModel>();
```

框架托管的 Model 通过 `CreateModel<T>()` 构造、注册和初始化。

如果已经有一个 Model 实例，也可以显式登记：

```csharp
PMR_Framework.RegisterModel(FrameworkType.Main, model);
PMR_Framework.RegisterModel(FrameworkType.Scene, "BattleRoom", sceneModel);
```

`[RegisterModel(...)]` 用于声明 `CreateModel<T>()` 的默认归属；需要把已有实例登记到指定入口时，使用 `RegisterModel` API。

同一个 Model 类型可以同时有一个全局实例和多个场景实例，它们互不影响。

### 在 Unity 中调用

在其他脚本中调用全局 System：

```csharp
PlayerSystem player = MainFrameWork.GetSystem<PlayerSystem>();
player.AddCoins(100);
```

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

### 归属边界与显式懒初始化

全局与场景是两个独立的归属域：`MainFrameWork` 的默认 API 只访问全局对象，具体 `ScenesFramework` 实例的 API 只访问该场景对象。场景查询不会回退到全局，也不会搜索其他场景；同类型对象可以分别存在于不同归属域中。

- `GetSystem`、`GetModel`、`TryGetSystem`、`TryGetModel` 不传 bool 时只查询，不触发初始化。
- 只有通过重载显式传入 `initializeIfNeeded: true`，才会初始化查询到的已有实例；传 `false` 与不传参数一致。
- `HasSystem`、`HasModel` 始终只检查是否已注册，不触发初始化。
- bool 不会创建缺失对象、启动框架、改变对象归属，或初始化其他归属域中的同类型对象。查询失败时 `Get` 返回 `null`，`TryGet` 返回 `false`。
- 启动、场景进入和 `CreateModel` 的显式生命周期初始化保持不变；上述开关只控制查询时是否允许补充初始化。

```csharp
MainFrameWork.GetSystem<PlayerSystem>();
MainFrameWork.GetSystem<PlayerSystem>(initializeIfNeeded: true);
MainFrameWork.TryGetModel(out PlayerModel globalModel, initializeIfNeeded: true);

ScenesFramework scene = ScenesFramework.Current;
scene.GetSystem<PlayerSystem>(initializeIfNeeded: true);
scene.TryGetModel(out PlayerModel sceneModel, initializeIfNeeded: true);
```

同时加载多个场景时，应保存对应的 `ScenesFramework` 实例，不依赖 `Current` 推断归属。底层 scope 重载必须显式指定场景 key；单对象场景查询缺少 key 时不会匹配任意场景。

### 全局 System

```csharp
MainFrameWork.GetSystem<PlayerSystem>();
MainFrameWork.TryGetSystem(out PlayerSystem player);
MainFrameWork.HasSystem<PlayerSystem>();
```

场景 System 使用场景入口查询：

```csharp
ScenesFramework scene = ScenesFramework.Current;
scene.GetSystem<PlayerSystem>();
scene.TryGetSystem(out PlayerSystem player);
scene.HasSystem<PlayerSystem>();
```

### Model

```csharp
MainFrameWork.CreateModel<PlayerModel>();
MainFrameWork.GetModel<PlayerModel>();
MainFrameWork.TryGetModel(out PlayerModel player);
MainFrameWork.HasModel<PlayerModel>();
MainFrameWork.DestroyModel<PlayerModel>();
```

`CreateModel<T>()` 用于创建实例，`GetModel` 用于查询已有实例。Model 必须继承 `PMR_BaseModel`。

场景 Model 使用同名 API，由 `ScenesFramework` 负责创建和销毁：

```csharp
ScenesFramework scene = ScenesFramework.Current;
scene.CreateModel<PlayerModel>();
scene.GetModel<PlayerModel>();
scene.TryGetModel(out PlayerModel player);
scene.HasModel<PlayerModel>();
scene.DestroyModel<PlayerModel>();
```

### Command

Command API 位于 `PMR_Command` 命名空间：

- 业务 Command 继承 `BaseCommand`（或 `PMR_BaseCommand`）。
- 通过 `new` 创建具体 Command 实例。
- 调用 `Execute()` 执行 Command。
- 调用 `Undo()` 撤回 Command。

具体 Command 类继承 `BaseCommand`（或兼容命名的 `PMR_BaseCommand`），在子类中实现 `Execute()` 和 `Undo()`，再通过 `new` 创建该子类的实例：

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

## 七、编辑器工具

### 包管理器

打开菜单：

`PMR_Framework > 模块 > 包管理器`

包管理器用于查看和维护 PMR 模块包。窗口会按来源列出：

- 官方模块
- 本地模块（官方或自有）
- 我的模块（项目中已经导入或创建的模块）

工具栏和右键菜单提供这些操作：

- **磁盘导入**：选择一个模块目录，或包含多个模块的目录。模块会被复制到项目的 `Assets/pmr_-framework/Modules/` 下。
- **Git 导入**：输入 Git 地址或 `git clone` 命令。支持 Unity 的 `?path=` 子目录和 `#revision` 版本后缀。
- **导入整合包**：从 `Config/Bundles` 中的模块整合包 JSON 一键导入其中列出的 Git 模块；整合包里声明了依赖的模块会先装依赖。
- **同步**：重新扫描项目中的模块 JSON，并刷新列表。
- **检查更新**：检查模块的远端版本；Git 模块还可以执行拉取和更新。
- **删除本地模块**：对本地自有模块开放，官方模块不会显示删除操作；删除前会弹出确认框。若其他模块依赖它，确认框会额外列出受影响的模块。

详情页按“概览 / 依赖关系 / 包信息 / 操作”分节。列表行右侧会标出依赖状态；筛选栏可以只看 **全部 / 已安装 / 可安装 / 有问题**。

#### 模块依赖

模块可以在自己的 JSON 里声明依赖：

```json
"dependencies": [
  { "id": "PMR.SaveFileSystem", "version": "0.1.0", "optional": true }
]
```

- `id`：依赖的模块 ID 或注册 ID。
- `version`：**最低**版本要求，留空表示任何已安装版本都可以。
- `optional`：为 `true` 时，依赖缺失只提示不拦截。

包管理器会解析依赖的传递闭包，标出缺失、版本不符、循环依赖，并在详情页逐条列出每个依赖的状态。选中模块后：

- **连带依赖安装**：按依赖顺序先装依赖，再装你选的模块。
- **仅安装缺失依赖**：只补齐当前模块缺的依赖。

依赖关系是编辑器侧的包管理信息，不会改变运行时 System 的注册与启用。

包管理器主要负责发现、导入和维护模块。模块的详细配置仍然保存在模块目录中的 JSON 文件里，选中模块后可以用“定位”按钮直接找到该文件。

### 模块编辑器

打开菜单：

`PMR_Framework > 模块 > 模块编辑器`

这个窗口用三个页签编辑模块相关 JSON：

- **模块配置**：列出 `Modules/` 下的直接工作区，并递归扫描工作区及子文件夹中的模块 JSON。可以改显示名、版本、框架版本、Git 地址、介绍和依赖关系（模块 ID、最低版本、是否可选）；ID 和代码类型保持只读。也可以在 Project 窗口选中该工作区或模块 JSON，再选择 `Assets > PMR > 编辑模块配置`。
- **官方模块**：编辑 `Config/Official/` 下已有的官方注册表，可在表中添加或修改模块（含依赖），不能新建注册表文件。
- **模块整合包**：编辑 `Config/Bundles/` 下的整合包 JSON。每个整合包有包名，以及一组模块名、Git 地址和可选依赖 ID；保存后可在模块编辑器或包管理器里直接导入。

### 创建模块（包）

打开菜单：

`PMR_Framework > 模块 > 创建器`

在创建器中填写模块名称、版本和介绍。模块 ID、注册 ID、显示名、程序集名和脚本名都与模块名自动对齐，框架版本自动写入当前框架版本，都不需要单独填写。点击“生成模块骨架”后，框架会在 `Assets/pmr_-framework/Modules/` 下创建一个模块工作区：

```text
Assets/pmr_-framework/Modules/PMR_Inventory/
├─ Editor/PMR_InventoryModule.cs
├─ Editor/PMR_InventoryModuleEditor.cs
├─ PMR.InventoryModule.json
└─ README.md
```

其中：

- `PMR.InventoryModule.json` 保存包管理器使用的元数据和依赖关系。
- `PMR_InventoryModule.cs` 是模块元数据脚本的起始文件。
- `PMR_InventoryModuleEditor.cs` 提供一个可继续扩展的编辑器窗口入口。
- `README.md` 是该模块自己的说明文档。

创建器默认生成“自有模块”。生成后打开包管理器，模块会出现在“我的模块”中。

### 右键创建模块

在 Unity Project 窗口选中 `Modules` 或其直接子文件夹，然后选择：

`Assets > PMR > 创建PMR模块`

在 `Modules/` 上右键会打开创建器，生成一个直接位于 `Modules/` 下的工作区。在 `Modules/` 的直接子文件夹上右键，会把该文件夹补成同样的模块骨架：JSON、模块脚本、编辑器窗口和 README。显示名、程序集名和脚本名都与文件夹对应的模块名自动对齐，框架版本自动写入当前框架版本。不会修改文件夹里的其他内容。完成后会打开模块编辑器。

## 八、常见问题

**System 获取不到？**

确认场景中存在 `MainFrameWork`，脚本继承了 `PMR_BaseSystem`，并使用了正确的入口。全局 System 用 `MainFrameWork.GetSystem<T>()`，场景 System 用 `ScenesFramework.Current.GetSystem<T>()`。

**Model 创建失败？**

确认类型继承 `PMR_BaseModel`，并且有公开无参构造函数；`GetModel` 用于查询已有实例。

**场景卸载后数据没有清理？**

确认场景中放置了 `ScenesFramework`。全局 Model 和全局 System 本来就会跨场景保留。

## 目录速览

- `Base/`：只放框架基础类型，按 `Systems/`、`Models/`、`Commands/`、`Events/`、`Singletons/` 分类。
- `Core/`：框架入口、场景管理、注册和生命周期；归属枚举与注册信息位于 `Core/Registry/`。
- `Interfaces/`：System、Model、Command 及更新生命周期的核心接口。
- `Utilities/`：通用工具，按 `Pooling/`、`Collections/`、`Math/`、`Diagnostics/` 分类。
- `Modules/pmr_-room-net/Runtime/`：网络能力；`Serialization/` 保存二进制读写与网络编解码，`Sync/` 保存 RPC、SyncVar、同步集合及出生点契约，`Transport/` 保存传输类型。
- `Modules/pmr_-ui/Runtime/UISorting/`：UI 排序与 `PMR_PanelLayer`，不再放进核心 Base。
- `Modules/pmr_-storage/Runtime/Contracts/`：存储后端枚举及接口，由 Storage 模块维护；存储 System 和后端实现位于该模块 `Runtime/`。
- `Editor/`：Unity 编辑器工具。

模块专属协议、枚举和工具应随模块维护，核心不反向引用网络、UI 或存储实现。网络序列化通过通用的 `PMR_RuntimeRegistry.Resetting` 事件以及 Unity 子系统注册回调重置，不再由核心直接调用。

本次分类保持类型名、命名空间及已有 `.meta` GUID，不调整现有 asmdef 边界；目录归属与程序集隔离是两件事。RoomNet 和 UI 为独立 Git 工作区，发布时需同时纳入各自模块的迁移文件。

## 许可证

详见 [LICENSE](LICENSE)。
