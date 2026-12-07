# PMR Unity 项目结构与代码规范

适用于 Unity 项目中的多业务模块、多 PMR System 开发。以 Unity 资源和业务归属组织目录，同时说明脚本如何挂载、配置、注册和协作。模块内同时管理相关代码、Prefab、配置和表现资源。

`Game` 是推荐的自有游戏内容根目录名，可以沿用项目已有名称。本文是新增与整理内容的约定，不自动搬迁现有 Assets/Scripts、Scenes、Addressables 或框架目录。

新游戏、一句话需求和较大的新功能，应先执行[游戏项目开发流程](game-development-workflow.md)：完成项目规划、本地与官方模块调查、关键用户选择，再按本文组织实现；交付前清理一次性生成/验证代码，并验证正式资产独立可用。

## 1. Unity 项目总目录

```text
Assets/
├── Game/                               自己制作的游戏内容
│   ├── Scenes/                         启动、主菜单、关卡等游戏场景
│   ├── GameFlow/                       游戏启动、切场景、结算等项目流程
│   │   ├── Scripts/
│   │   ├── Prefabs/
│   │   └── Data/
│   ├── Modules/                        按游戏业务分模块
│   │   ├── Player/
│   │   ├── Combat/
│   │   ├── Inventory/
│   │   ├── Trading/
│   │   └── Settings/
│   └── Shared/                         多模块实际共用的内容
│       ├── Scripts/
│       ├── Prefabs/UI/
│       ├── Art/
│       ├── Audio/
│       └── Data/
├── pmr_-framework/                     PMR 框架及其可选模块
├── PMRProjectSettings/                 已有 PMR 项目配置
├── AddressableAssetsData/              Addressables 自己管理的内容
└── ...                                插件、包生成内容及既有项目目录
```

- 游戏业务模块放 Game/Modules；PMR 可安装模块仍放框架 Modules。它们是不同用途的目录，不因叫 Modules 就自动具有包管理、注册或运行时隔离能力。
- 模块是游戏能力的组织单位，例如 Combat 同时包含伤害、回合、敌人生成等多个 System，不要求一模块一个 System。
- 每个资源有明确归属：背包专用图标放 Inventory，真正被多个模块共用的字体、按钮、材质等放 Shared。不要复制同一个共享 Prefab 或配置到多个模块。
- 入口和游戏主场景放 Game/Scenes；模块专用预览/测试场景可以放模块内 Scenes。第三方内容保留原有目录，避免升级覆盖游戏业务。
- 目录按需创建，没有资源或代码时不建空文件夹。现有项目已经统一使用 Assets/Scripts、Assets/Prefabs 等目录时，可以在各目录下采用一致模块名，不必强制改根目录。

## 2. 一个 Unity 业务模块的完整结构

以包含多个 System 的 Combat 为例：

```text
Game/Modules/Combat/
├── Scripts/
│   ├── Systems/                        PMR 系统，负责不同运行职责
│   │   ├── CombatSystem.cs             战斗开始、结束与本模块流程
│   │   ├── DamageSystem.cs             伤害结算、生命状态写入口
│   │   ├── TurnSystem.cs               回合和行动顺序
│   │   └── EnemySpawnSystem.cs         敌人生成与回收组织
│   ├── Models/                         框架管理的运行状态
│   │   ├── CombatModel.cs
│   │   └── TurnModel.cs
│   ├── Commands/                       具体操作，一类一文件
│   │   ├── ApplyDamageCommand.cs
│   │   ├── AdvanceTurnCommand.cs
│   │   └── SpawnEnemyCommand.cs
│   ├── Components/                     挂在物体上的 MonoBehaviour
│   │   ├── HitReceiver.cs
│   │   ├── EnemyView.cs
│   │   └── SpawnPoint.cs
│   ├── UI/                             本模块界面脚本
│   │   ├── Panels/CombatPanel.cs
│   │   ├── Items/TurnOrderItem.cs
│   │   └── Widgets/HealthBarWidget.cs
│   ├── Data/                           普通 C# 数据类型
│   │   ├── DamageRequest.cs
│   │   └── CombatResult.cs
│   ├── Configs/                        配置类型源码
│   │   └── EnemyConfigSO.cs
│   ├── Events/
│   │   └── CombatEvents.cs
│   └── Editor/                         本模块专用 Unity 编辑器工具
│       └── EnemyConfigEditor.cs
├── Prefabs/
│   ├── Characters/Enemy.prefab
│   ├── Effects/HitEffect.prefab
│   └── UI/
│       ├── Panels/CombatPanel.prefab
│       ├── Items/TurnOrderItem.prefab
│       └── Widgets/HealthBarWidget.prefab
├── Data/                               实际配置资产
│   └── Enemies/Slime.asset
├── Art/
│   ├── Sprites/
│   ├── Materials/
│   └── Animations/
├── Audio/
└── Scenes/                             模块专用场景，按需
```

- `Scripts/Configs/EnemyConfigSO.cs` 是 ScriptableObject 类型；`Data/Enemies/Slime.asset` 是该类型的实例资产，两者不能混为一类文件。
- `Scripts/Data` 放请求、结果、条目等 C# 数据类型；模块根下 Data 放配置资产。Model 保存本次运行状态，不是一个可拖入 Inspector 的 .asset。
- EnemyView、HitReceiver、SpawnPoint 等由 Unity 物体承载；PMR System 负责汇总、调度和业务，不为每个敌人再建一个全局 System。
- 模块 UI 脚本与 UI Prefab 同属该模块，按名称对应。一个 Panel 可以使用多个相关 System，不强制一个 System 配一个 Panel。
- System、Model、Command 也不要求数量相同：DamageSystem 可以修改 CombatModel 中归其负责的生命状态；TurnSystem 管理 TurnModel；EnemySpawnSystem 不一定需要独立 Model。
- 代码增长后，可在模块 Scripts 内按稳定功能继续分子目录，例如 Battle、Targeting；不要一开始强制 Contracts/Runtime/Features/Presentation 等多层目录。编辑器代码始终保留正确 Editor 编译边界。

## 3. 代码和 Unity 对象的对应关系

| 内容 | 形式 | 放置与使用 |
| --- | --- | --- |
| System | PMR_BaseSystem，仍是 MonoBehaviour | 预放到场景/Prefab 的适当对象上并配置；注册不补建实例，动态创建须显式调用 CreateSystem |
| Model | PMR_BaseModel，纯 C# 对象 | 由对应框架创建、管理、查询；不挂 GameObject，不直接拖进 Inspector |
| Command | BaseCommand 或 BaseCommand<T> | 由注册宿主 System 托管；不挂 GameObject，不制作 Prefab |
| EventCenter | PMR_EventCenter，纯 C# 对象 | 按业务放 Scripts/Events；声明后由 Global/Scene owner 创建，不挂 GameObject；构造函数定义事件，运行状态仍放 Model |
| Component / View | MonoBehaviour | 挂角色、交互物、特效、生成点等对象上，保存局部引用和表现 |
| Panel | PMR_BasePanel 派生类 | 挂 UI Prefab 根，注册到 PMR UI 数据库 |
| Item / Widget | 按需使用 MonoBehaviour | 挂独立 UI Prefab，保存内部控件引用和交互，不因可复用就注册成 Panel |
| Config | ScriptableObject 类型与 .asset | 在编辑器配置，通过序列化字段或项目加载方案提供给使用者 |
| Request / Result / Entry | 普通 class / struct | 传递业务参数、结果和数据，不必继承 PMR 类型 |

文件目录不决定组件应该挂在哪个对象上，也不决定生命周期。Prefab 内部仍遵循既有的 UI/非 UI 层级规则，不能照着 Scripts 文件夹创建 GameObject。

## 4. 场景中怎么放多个 System

以下是推荐的手工预放结构，名称可按项目调整；System 注册声明不会自动创建或挂载组件。

```text
Bootstrap 场景
└── MainFrameWork                       唯一全局入口，保持跨场景
    ├── InventorySystem                 长期背包
    ├── SettingsSystem                  游戏设置
    └── PMR_UISystem                    UI 模块系统及其数据库配置

Battle 场景
├── ScenesFramework                     本场景入口，配置 FrameworkKey
│   └── Systems
│       ├── CombatSystem
│       ├── DamageSystem
│       ├── TurnSystem
│       └── EnemySpawnSystem
├── Environment
├── SpawnPoints                         场景生成点，挂 SpawnPoint 等组件
└── Cameras
```

- 上图只是对象组织方式；挂在 MainFrameWork/ScenesFramework 子节点下不等于完成注册。使用对应 RegisterSystem 声明或明确的框架注册 API。
- Global/Scene 按实际寿命选择。长期背包通常 Global，当局背包也可以 Scene；同一代码模块内允许两种归属并存。
- System 应在框架初始化前预放，通过 Inspector 配置 SpawnPoints、场景相机、配置资产或 Prefab 等引用。注册声明不会补建缺失组件；显式 CreateSystem 创建的实例也不会凭文件名获得这些引用。
- Global System 不长期保存会随 Battle 场景卸载的生成点和相机引用。切场景时由场景所有者管理这些对象的接入、退出和任务取消。
- 同一 Unity Scene 只保留一个有效 ScenesFramework；多个已加载场景可以各有一个，FrameworkKey 应唯一。业务调用先选明确的场景框架，不靠 Current 猜目标。
- MonoBehaviour 的 enabled 或 GameObject 激活状态不等于 PMR System 的注销/暂停；需要暂停行为时使用明确业务状态或框架注册生命周期。

## 5. 多 System 如何分工

每种权威状态有明确的修改入口，每段流程有明确组织者。多个 System 可以查询同一个 Model，但不各存一份互相竞争的状态。

| System | 负责的内容 | 对其他内容的访问 |
| --- | --- | --- |
| CombatSystem | 开始、结束战斗及本模块流程 | 协调 Damage、Turn、EnemySpawn |
| DamageSystem | 伤害、生命状态变更 | 是生命变化的业务写入口 |
| TurnSystem | 回合状态、行动顺序 | 请求伤害等能力，不复制一套生命值 |
| EnemySpawnSystem | 敌人 Prefab 生成、回收、活动实例登记 | 使用配置和场景点位，不承接所有敌人表现 |
| InventorySystem | 物品数量与格子 | 是库存变化的业务写入口 |
| ItemUseSystem | 使用物品的条件与流程 | 通过 InventorySystem 扣除，不绕过它改库存 |

- 业务 System 内同归属查询用 GetLocalSystem/GetLocalModel；Scene System 读取 Global 背包时显式使用 MainFrameWork。
- 同归属存在多个同类 System 时，类型查询返回首个匹配者，不自动按模块名或实体 ID 路由。大量同类对象用一个 System 内的实体集合或明确实例引用管理。
- 依赖初始化按 Priority 从低到高，同优先级按注册顺序；文件顺序、Hierarchy 分组名不定义启动顺序。拿到引用不等于对方已就绪，不在初始化时相互调用未就绪业务。
- 状态简单读写与完整性检查可以保留在 Model；跨功能流程放 System。纯算法可以拆普通 C# 类，不要求所有类都是 System。

## 6. 多模块怎么调用

模块默认通过明确的 System 公共方法协作；先使用简单、可定位的调用方式，有替换或程序集隔离需求时再抽接口。

```text
拾取物品：
场景中的 Pickup 组件
    → 对应 System 的拾取入口
    → InventorySystem 增加物品
    → Global InventoryEvents 发布库存变化通知
    → InventoryPanel 查询状态并刷新

战斗结算：
CombatSystem 提供 CombatResult
    → GameFlow 中的结算组织者
    → InventorySystem 发奖励
    → ProgressionSystem 更新进度（项目有此系统时）
    → 保存并打开结果界面
```

- 只协调 Combat 内部多个 System 的流程放 Combat；贯穿战斗、背包、进度且不归属某一个模块的结算流程放 GameFlow。组织者可以是适合生命周期的 PMR System 或普通辅助类，不需要额外框架基类。
- UI/其他消费者可使用 MainFrameWork.Call<TSystem>(system => system.BusinessMethod())，需要结果时用 Query；Scene 业务使用明确 ScenesFramework 的对应 API。这些 API 不创建或初始化目标，不自动提供 Undo。
- 必需依赖缺失应明确报告；可以合法不存在的目标用 TryCall/TryQuery。Try 成功表示目标调用完成，业务是否成功通过明确结果表达。
- 外部模块不直接改另一个模块的 Model，也不通过引用某个 Panel 完成业务。System 不持有具体 UI 对象来修改文字，状态变化通过事件通知，界面重新查询。
- 事件发布已经发生的事实；需要返回值或可靠完成状态的操作不改成无约束广播。跨模块调用保持明确方向，出现相互依赖时识别共同流程，交给合适的组织者。
- 新增跨 System、模块或 UI 的业务通知优先使用归属框架管理的 `PMR_EventCenter`，按业务职责放入所属模块的 `Scripts/Events`。在构造函数用 `CreateEvent` 定义具名事件，通过 `[RegisterEventCenter(FrameworkType.Main)]` 或 `[RegisterEventCenter(FrameworkType.Scene)]` 声明归属。长期库存与当局战斗按实际寿命选择 Global/Scene，不集中到一个全局静态类；旧静态事件仍支持，但共享实例。
- 通过 MainFrameWork 或明确的 ScenesFramework 的 `GetEventCenter<T>()` 获取实际实例，查询不补建、不跨归属回退。中心先于所属 Models/Systems 初始化；Scene 退出后重新进入会创建新实例，消费者必须重新获取。具体订阅、发布和清理见 [推荐业务闭环](workflows.md#recommended-business-loop)，API 见 [事件中心契约](architecture.md#event-contract)。
- 跨模块多步骤流程定义失败、重复请求、保存和补偿行为，不假定多个 Command 或事件自动成为事务。

## 7. 脚本生命周期与 Command

- System 业务使用 OnInitSystem/OnDisposeSystem；逐帧执行使用 IUpdateSystem、ILateUpdateSystem、IFixedUpdateSystem。不在 System 中添加 Unity Awake/Start/Update/OnDestroy 等消息，框架入口与普通 C# 调度器统一负责生命周期，不额外挂载生命周期桥组件。
- 普通 Component、View、Item 可以使用 Unity 生命周期；Panel 优先使用面板 OnInit/OnOpen/Refresh/OnClose，具体订阅与解绑按实际寿命配对。
- OnDisposeSystem 可能用于部分初始化失败，允许字段尚未赋值；清理事件订阅、自有任务和资源。普通同步就绪也不代表异步初始化完成，需要异步资源时检查 Scheduler 或明确的项目启动条件。
- 标记 RegisterModel 的类型由框架按归属创建，业务查询获取；不重复 Create。RegisterSystem 只声明已有组件归属，需要预放或显式 CreateSystem，缺失时不补建。不直接 new Model 充当托管实例。
- Command 一类一文件，放所属模块 Scripts/Commands，通过 RegisterCommand 指定实际宿主。参数化操作使用 BaseCommand<T> 和宿主 ExecuteCommand<TCommand,T>，不直接调用裸 Execute。
- System 公开入口可以执行 Command，Command 不能再次调用该入口形成递归。同宿主执行期间再次 ExecuteCommand 会触发忙碌保护；复合操作在单个 Command 内组合普通内部方法，或由 System 在执行管道外顺序组织。
- 可撤销操作通过 RegisterUndo 登记本次执行的准确目标和变化，捕获局部信息。多次登记会替换前一个凭据，不是自动累积多步撤销。
- 只有成功、非只读且有撤销凭据的执行进入历史。不同 System、CLI 和编辑器渠道的历史不自动合并，跨模块撤销须明确拥有者及逆操作；不可逆操作说明原因。
- 异步 Command 走 ExecuteCommandAsync 并 await，处理取消及目标失效；简单属性查询和辅助方法无需全部拆 Command。

## 8. Inspector、配置、Prefab 与 UI

- 物体、组件、Prefab、SO 资产等配置引用优先使用 [SerializeField] private，在 Inspector 配好；运行时依赖与业务状态保存在普通字段。避免到处用 Find 或 Resources.Load 按字符串寻找已知引用。
- 资源通过序列化引用、Addressables 或项目既定加载方式取得，按实际用途选择。放在 Game/Modules 不意味着自动打包、自动异步加载或自动进入 Resources。
- SO 配置与运行状态分开。修改玩家生命、库存、选择状态不直接修改作为共享模板的 .asset，避免 Editor Play Mode 中污染配置。需要存档时验证所用 Storage 后端和数据格式。
- 项目专属面板留在自己的模块，PMR UI 是公共运行能力。跨模块主界面可以由 GameFlow 的界面控制器组织多个 System 查询。
- Panel 脚本挂 Prefab 根；Item/Widget 保存自身控件引用。Item 使用独立 Prefab，不运行时逐节点拼装，也不为每个动态 Item 内部控件都生成面板字段。
- Panel 的 OnOpen/OnClose 订阅成对：打开时获取明确 owner 的中心，先订阅再 Refresh 查询完整状态；关闭时从缓存的同一实例解绑。监听 Global 中心的 Scene UI 也必须如此，不等全局退出。OnInit 注册的固定按钮监听不要重开时重复添加。派生 OnDestroy 调用基类实现；Item 池化时清理旧数据、临时效果和回调。
- UI 制作和装饰器依照已安装 UI 模块的 [UI Prefab 规范](../../../Modules/pmr_-ui/Skills/pmr-ui/references/ui-prefab.md)；未安装该模块时先确认可用能力。普通物件依照 [非 UI Prefab 规范](../../pmr-prefab/SKILL.md)。

## 9. 命名、类内顺序与 Unity 文件保护

- 类名/文件名按用途对应，例如 DamageSystem、HitReceiver、CombatPanel、EnemyConfigSO。业务命名空间推荐 项目名.Combat、项目名.Inventory；目录不是强制逐级命名空间。
- 推荐类内顺序：Inspector 配置引用 → 运行字段 → 对外属性/事件 → 生命周期 → 公共业务方法 → 内部实现 → 事件处理与清理辅助方法。保持项目现有字段风格，不为统一外观破坏生成绑定。
- Component 名称要表达挂载职责，System 名称表达管理范围；避免每个类都叫 Controller/Manager，也不为每个方法造一个 System。
- 在 Unity Project 窗口移动资源，或通过 AssetDatabase/项目工具移动并保留 .meta GUID。重命名序列化字段使用 FormerlySerializedAs 或明确迁移；类型改名还要检查序列化兼容。
- 移动后检查 Prefab/场景脚本引用、UnityEvent、生成 UI 路径、动画绑定、Resources 路径、Addressables 地址和编辑器路径配置，不能只看 C# 编译通过。

## 10. Editor、程序集与可安装模块

- 模块先按 Unity 文件夹组织。没有实际隔离需求时保留当前编译方式，不因有多个 System/模块就强制拆 Contracts、Runtime、Presentation 等程序集。
- Editor 源码放 Editor 目录。父级已有 asmdef 时，目录名本身不保证排除玩家构建，须设置独立 Editor-only asmdef 或正确的编译条件，并核对引用。
- 真需要独立编译/发布时，再给模块或其稳定边界建立 asmdef。业务 runtime 显式引用 PMRFramework 和实际需要的程序集，Editor 引用 runtime；运行时不依赖 UnityEditor，引用不得成环。
- 自定义 asmdef 不能引用 Assembly-CSharp 中的类型；拆分前检查 Shared、接口与消费者的实际编译归属。模块文件夹名也不一定等于程序集名。
- 同一程序集下 Contracts 文件夹只是一种代码约定，不产生访问隔离。对外接口有真实价值时再建立，不强制每个 System 配一套接口/请求/结果包装。
- 测试确有需要时增加模块 Tests 并配置对应测试程序集，目录名本身不排除玩家构建。
- 要把业务模块转为 PMR 包管理器可安装模块时，再遵循 [模块集成说明](modules.md) 的工作区、元数据与依赖规则；普通游戏业务模块不必先制作 PMR 模块包。
- 完整内置 CLI 及 CLIRuntimeHelper 仍属于框架 CLIRunTimeCore、编译进 PMRFramework，UI/业务只使用核心公共 API，不复制实现。

## 11. 新增与整理时的验收

1. 先确定业务模块、需要的多个 System 及状态归属，再放脚本和对应资源；不为凑目录生成空层级。
2. 区分挂场景/Prefab 的组件、纯 C# Model/Command、SO 类型及配置实例，Inspector 引用已配置，Global/Scene 注册正确。
3. 多 System 有明确分工和状态写入口，跨模块流程有组织者，没有循环调用或重复状态仓库。
4. Prefab/UI 引用有效，首次打开可查询已有状态；正常业务、CLI 与成功 Undo 后视图一致，拒绝操作不发成功通知。面板重开、Item 复用无重复订阅，多场景中心隔离，Scene 重进重新绑定；短寿命对象退出后不残留 Global 订阅与场景引用。
5. 移动脚本与资源保留 GUID；涉及 C#/asmdef 变化验证 Unity 编译，涉及资产与生命周期变化验证实际场景、开关界面和场景重进。
6. 本文是制作规范，变更文档不等于已经重组项目。仅修改文档时报告格式与链接检查，未做的 Unity 运行验证不宣称通过。

## 实现依据

- [PMR 架构与生命周期](architecture.md)
- [Model/System/Command 开发流程](workflows.md)
- [CLI 与统一 Undo](cli.md)
- [System 的归属查询、命令与生命周期](../../../Base/Systems/PMR_BaseSystem.cs)
- [Model 基类](../../../Base/Models/PMR_BaseModel.cs)
- [Command 与撤销凭据](../../../Base/Commands/PMR_BaseCommand.cs)
- [Global 公共入口](../../../Core/Runtime/PMR_Framework.cs)
- [场景入口](../../../Core/Bootstrap/ScenesFramework.cs)
- [事件中心及生命周期](../../../Base/Events/PMR_EventCenter.cs)
- [事件广播](../../../Base/Events/PMR_Event.cs)
