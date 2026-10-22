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
4. 创建继承 `BaseCommand` 的具体命令子类，加上 `[RegisterCommand(typeof(所属System))]`。System 生成时会自动 `new` 出 Command 实例。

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

`Command` 用 `[RegisterCommand(typeof(所属System))]` 绑定到 System。System 生成时框架会 `new` 出 Command 实例，由该 System 持有、查找和执行。System 销毁或注销时会自动注销仍挂在它上面的 Command。

## 三、完整示例：玩家金币

下面的示例展示一个常见的全局玩家数据流程：按标签注册 Model，由 System 修改数据。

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

也可以把注册写在类声明上。带 `[RegisterSystem]` 的类型会在启动时自动创建，直接 `GetSystem`，不必再 `CreateSystem` 或手动挂组件：

```csharp
[RegisterSystem(FrameworkType.Main)]
```

需要序列化配置时，再预先把组件挂到 `MainFrameWork` 上。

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

同样可以直接标记场景 key。带标签的场景 System 会在对应 `ScenesFramework` 进入时自动创建，直接 `GetSystem`：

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

带 `[RegisterModel]` 的类型由框架在对应入口启动时自动创建，直接 `GetModel`，不要再 `CreateModel`：

```csharp
[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel { }

PlayerModel globalModel = MainFrameWork.GetModel<PlayerModel>();

[RegisterModel(FrameworkType.Scene, "BattleRoom")]
public sealed class BattleModel : PMR_BaseModel { }

ScenesFramework scene = ScenesFramework.Current;
BattleModel sceneModel = scene.GetModel<BattleModel>();
```

没有标签的 Model 才通过 `CreateModel<T>()` 显式创建。`CreateModel` 在目标入口已有同类型实例时会失败。

如果已经有一个 Model 实例，也可以显式登记：

```csharp
PMR_Framework.RegisterModel(FrameworkType.Main, model);
PMR_Framework.RegisterModel(FrameworkType.Scene, "BattleRoom", sceneModel);
```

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
MainFrameWork.GetModel<PlayerModel>();
MainFrameWork.TryGetModel(out PlayerModel player);
MainFrameWork.HasModel<PlayerModel>();
MainFrameWork.DestroyModel<PlayerModel>();
```

已按 `[RegisterModel]` 注册的类型直接 `GetModel`。`CreateModel<T>()` 只用于没有标签的类型；`GetModel` 查询已有实例。Model 必须继承 `PMR_BaseModel`。

场景 Model 使用同名 API：

```csharp
ScenesFramework scene = ScenesFramework.Current;
scene.GetModel<PlayerModel>();
scene.TryGetModel(out PlayerModel player);
scene.HasModel<PlayerModel>();
scene.DestroyModel<PlayerModel>();
```

### Command

Command API 位于 `PMR_Command` 命名空间：

- 业务 Command 继承 `BaseCommand`（或 `PMR_BaseCommand`），并保留公开无参构造函数。
- 在 Command 类上加 `[RegisterCommand(typeof(所属System))]`。
- System 生成时，框架会自动 `new` 出该 Command 并挂到这个 System 上。
- 在所属 System 中调用 `ExecuteCommand<T>()` 执行，调用 `UndoCommand<T>()` 撤回。
- 如果 Command 没有使用 `[RegisterCommand]`，不要在每次执行时直接 `new`。在所属 System 中调用 `RegisterCommand<T>()`：已有实例会复用，没有实例时才会 `new` 并注册到当前 System。
- 推荐把按需创建写成“获取或注册”方法，再由执行和撤销共用。这样 Command 会设置正确的 `Owner`，执行注册回调，并在 System 销毁时统一注销。

```csharp
using PMR;
using PMR_Command;
using PMR_Model;

[RegisterCommand(typeof(PlayerSystem))]
public sealed class AddCoinsCommand : BaseCommand
{
    public override void Execute()
    {
        PlayerModel player = MainFrameWork.GetModel<PlayerModel>();
        if (player != null)
            player.Coins += 100;
    }

    public override void Undo()
    {
        PlayerModel player = MainFrameWork.GetModel<PlayerModel>();
        if (player != null)
            player.Coins -= 100;
    }
}
```

```csharp
public sealed class PlayerSystem : PMR_BaseSystem
{
    private AddCoinsCommand GetOrCreateAddCoinsCommand()
    {
        return RegisterCommand<AddCoinsCommand>();
    }

    public void GrantCoins()
    {
        GetOrCreateAddCoinsCommand()?.Execute();
    }

    public void UndoGrantCoins()
    {
        GetOrCreateAddCoinsCommand()?.Undo();
    }
}
```

一个 System 对每种具体 Command 类型只持有一个实例。查找和执行都走持有该 Command 的 System。

`RegisterCommand<T>()` 只适用于继承 `BaseCommand` 且具有公开无参构造函数的 Command。不要把 `new T()` 直接丢给 `Execute` 或 `Undo`：未注册的临时实例不属于 System，不会出现在 Command 查询中，也不会触发注册回调或随 System 生命周期自动清理。已经使用 `[RegisterCommand]` 的 Command 通常会在 System 创建或初始化时自动注册，无需再次调用 `RegisterCommand<T>()`。

### System Debug Panel

通过菜单 `PMR_Framework/Debug/System Panel` 打开 System 调试面板。运行时面板分为两栏：左栏显示当前 Play Mode 中已经注册的 System，右栏按所属 System 显示已经注册的 Command。顶部的搜索和 Global / Scene / Enabled 筛选会同时作用于两栏。Command 面板只显示运行时已经挂载到 System 的实例；未注册的 Command 不会出现在这里。

### 信箱

信箱用来按投递顺序放东西、再按顺序取出。自己在 System 或其他对象上持有实例，不走 `MainFrameWork` 注册。

四种信箱：

| 类型 | 用途 |
| --- | --- |
| `PMR_Mailbox<T>` | FIFO 队列信箱，可设容量 |
| `PMR_SingleSlotMailbox<T>` | 单槽信箱，只保留一件 |
| `PMR_ConcurrentMailbox<T>` | 线程安全 FIFO，内部是 `ConcurrentQueue<T>` |
| `PMR_PooledMailbox` | 池化信箱，按类型租用内部 FIFO 信箱 |
| `PMR_ShareBox` | 共享盒，按类型 + id 精确存取 |

#### FIFO 信箱

```csharp
var box = new PMR_Mailbox<int>();
box.Post(1);
box.Post(2);

if (box.TryPeek(out int next))
{
    // next == 1，还在信箱里
}

while (box.TryReceive(out int item))
{
    // 依次得到 1、2
}
```

构造时传入容量可以限长，`0` 表示不限制：

```csharp
var box = new PMR_Mailbox<int>(2);
box.Post(1);
box.Post(2);
box.TryPost(3); // false，信箱已满，内容不变
box.Post(3);    // 丢掉最旧的 1，再放入 3
```

`Drain` 会一次取出全部：

```csharp
using System.Collections.Generic;

var items = new List<int>();
box.Drain(items);
```

#### 单槽信箱

只放一件。`Post` 覆盖已有内容，`TryPost` 在槽已占用时失败。

```csharp
var slot = new PMR_SingleSlotMailbox<string>();
slot.Post("a");
slot.TryPost("b"); // false
slot.Post("c");    // 槽里变成 "c"

slot.TryPeek(out string seen);    // seen == "c"，还在槽里
slot.TryReceive(out string got);  // got == "c"，槽空了
```

#### 线程安全信箱

多个线程同时投递时用 `PMR_ConcurrentMailbox<T>`：

```csharp
var inbox = new PMR_ConcurrentMailbox<int>();
inbox.Post(1);

if (inbox.TryReceive(out int item))
{
    // 处理 item
}
```

接口与 FIFO 信箱相同：`Post`、`TryPost`、`TryReceive`、`TryPeek`、`Drain`、`Clear`。无容量上限，`TryPost` 始终能放进去。

#### 池化信箱

一个容器按类型挂多只内部 FIFO 信箱。第一次 `Put<T>` 时从对象池租用 `PMR_Mailbox<T>`；该类型取空后，内部信箱还回对象池，再查返回空。

```csharp
var box = new PMR_PooledMailbox();

box.Put("hello");
box.Put("world");
box.Put(3);

string text = box.Get<string>();  // "hello"，不取出
text = box.Take<string>();        // "hello"
text = box.Take<string>();        // "world"
text = box.Take<string>();        // null，string 这只信箱已经还池

box.TryTake(out int n);           // n == 3
box.Has<string>();                // false
box.Count<int>();                 // 0
```

引用类型空箱时 `Get<T>()` / `Take<T>()` 返回 `null`。值类型用 `TryGet` / `TryTake`。`Clear()` 会把当前所有内部信箱还回对象池。

挂在 System 上按帧取出：

```csharp
public sealed class CombatSystem : PMR_BaseSystem, IUpdateSystem
{
    private readonly PMR_PooledMailbox inbox = new PMR_PooledMailbox();

    public void ReportHit(string targetId)
    {
        inbox.Put(targetId);
    }

    public void OnSystemUpdate()
    {
        while (inbox.TryTake(out string targetId))
            HandleHit(targetId);
    }

    private void HandleHit(string targetId) { }
}
```

#### 共享盒

需要按 id 精确取回同一件东西时用 `PMR_ShareBox`。第一次 `Put<T>(id, item)` 会为该类型租用内部字典；这个 id 被 `Take` 走、该类型没有剩余条目后，字典还回对象池，再按 id 查询返回空。同一 id 再次 `Put` 会覆盖。

```csharp
var box = new PMR_ShareBox();
box.Put("player", playerObject);
box.Put("hud", hudObject);

GameObject player = box.Get<GameObject>("player"); // 还在盒里
player = box.Take<GameObject>("player");           // 取出
player = box.Take<GameObject>("player");           // null

box.Has<GameObject>("hud");                        // true
box.Count<GameObject>();                           // 1
```

引用类型找不到 id 时 `Get<T>(id)` / `Take<T>(id)` 返回 `null`。值类型用 `TryGet` / `TryTake`。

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
