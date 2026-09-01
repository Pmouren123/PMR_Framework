# Per Module Rendezvous (PMR)

<p align="center">
  <img src="Branding/PMR_Logo.svg" alt="Per Module Rendezvous Logo" width="168" />
</p>

Per Module Rendezvous（简称 PMR）是一个面向 Unity 项目的模块化运行时与编辑器工具框架。核心包以 `Model` 管理状态、`System` 管理行为、`PMR_Event` 负责跨模块通知；UI、音频、存储、服务器网络、局域网同步和 Excel 工具由官方模块提供，并通过内置包管理器按需安装。

当前项目环境：Unity `6000.5.3f1`、UGUI `2.5.0`。运行时代码位于 `PMRFramework` 程序集，编辑器代码与运行时隔离。

> 本文档描述当前源码，而不是历史兼容层的理想设计。涉及生命周期、存储格式或联网协议的改动，应始终以对应 `.cs` 文件为最终依据。

## 目录

- [架构总览](#架构总览)
- [框架优势](#框架优势)
- [入口与生命周期](#入口与生命周期)
- [快速开始](#快速开始)
- [核心编程模型](#核心编程模型)
- [模块与包管理](#模块与包管理)
- [组件配置](#组件配置)
- [功能模块](#功能模块)
- [基础设施与序列化](#基础设施与序列化)
- [编辑器工具](#编辑器工具)
- [程序集与目录](#程序集与目录)
- [AI Skills](#ai-skills)
- [使用约束](#使用约束)

## 架构总览

```mermaid
flowchart TB
    Main[PMR_MainEntry<br/>应用级入口与 Ready]
    Framework[PMR_Framework<br/>持久化引导器与公共 Facade]
    Scene[PMR_SceneEntry<br/>场景级 System 所有权]
    Services[PMR_ServiceContainer]
    ModelMgr[PMR_ModelMgr]
    SystemMgr[PMR_SystemMgr]

    Main --> Framework
    Framework --> ModelMgr
    Framework --> SystemMgr
    Framework --> Services
    Scene --> SystemMgr

    SystemMgr --> GameSystems[项目 System]
    SystemMgr -. 已安装模块 .-> Audio[PMR_AudioMgr]
    SystemMgr -. 已安装模块 .-> UI[PMR_UIMgr]
    SystemMgr -. 已安装模块 .-> Storage[PMR_StorageMgr]
    SystemMgr -. 已安装模块 .-> ServerNet[PMR_NetMgr]
    SystemMgr -. 已安装模块 .-> LocalNet[PMR_LocalNetMgr]
    LocalNet --> Sync[PMR_NetworkSync]

    GameSystems --> Models[项目 Model]
    GameSystems -. PMR_Event .-> GameSystems
```

框架有三种不同的所有权层级：

| 层级 | 类型 | 职责 |
| --- | --- | --- |
| 应用级 | `PMR_MainEntry` + `PMR_Framework` | 建立唯一持久化入口、初始化管理器与服务容器、创建已加载的 Global System |
| 场景级 | `PMR_SceneEntry` | 收集本场景的 `PMR_BaseSystem`，按场景作用域注册，并在场景退出时反向注销 |
| 数据级 | `PMR_ModelMgr` | 由 Framework 持有，按 Global/Scene 所有者保存纯 C# Model，负责创建、查询和销毁 |

## 框架优势

### 模块按程序集组合

`PMR_Framework` 只读取 `PMR_RuntimeRegistry` 中的显式注册，为尚未存在的 Global System 创建实例，不扫描程序集或运行时特性。包管理器负责把可选模块工作区导入项目；每个内置模块在 `BeforeSceneLoad` 注册自己的 System。官方注册表与模块 JSON 都不直接参与运行时启停。公共调用仍统一经过 `PMR_Framework` Facade。

### 生命周期与所有权清晰

System 的注册、Priority 排序、同步/异步初始化、统一 Tick 和反向释放集中在 `PMR_SystemMgr`。`PMR_MainEntry`、`PMR_Framework` 与 `PMR_SceneEntry` 分别表达应用信号、全局运行时和场景所有权，Additive Scene 中的模块边界可以被诊断和追踪。

### Model、System、Event 分工明确

Model 保存纯数据，System 持有行为和 Unity 生命周期，Event 负责状态变化通知。Model 通过 Framework 或 Scene Runtime 获取和销毁；同类型 Global 与 Scene 实例彼此隔离，同时支持精确契约与可赋值类型查询。

### 从本地工具到联机玩法的一体化能力

官方模块提供 UI、音频、存储、HTTP、WebSocket、Host/Client、TCP/UDP/KCP 与 WebSocket 客户端传输、房间发现、网络场景、对象生成、SyncVar、RPC、同步集合及物理/动画同步。项目可以只安装当前需要的模块，后续仍在同一 System 模型下扩展能力。

### 编辑器工作流完整

模块包管理和 System/Event 诊断由核心编辑器程序集提供；安装对应官方模块后，还可获得 Panel Database、音频配置和 SO/Excel 双向转换等可视化入口。`PMR_InspectorGUI` 与搜索树编辑器基类还能直接复用到项目工具，减少重复搭建 Inspector Tab、分级栏和左树右编辑窗口。

### 面向自动化与 AI

UI 面板数据库提供结构化 AI 桥；仓库内的 Skill Bus 会把任务路由到框架、Editor Toolkit 或 UI AI 的最小知识域。自动化不需要从非结构化 Inspector 状态重新猜测项目模型。

### 可扩展而不强绑实现

自定义 System/Model 可以直接接入生命周期，Storage 通过 `IPMR_StorageProvider` 替换后端，LocalNet 通过 `ITransport` 隔离传输层。运行时与编辑器程序集分离，业务程序集只需引用 `PMRFramework`。

## 入口与生命周期

### 三种入口组件

| 组件 | 行为 | 适用场景 |
| --- | --- | --- |
| `PMR_Framework` | 真正执行初始化的 `DontDestroyOnLoad` 单例，也是 `GetSystem/GetModel` 公共入口 | 所有运行 PMR 的项目 |
| `PMR_MainEntry` | 要求同物体存在 `PMR_Framework`，提供 `Current`、`IsReady` 和 `Ready` 事件 | 需要显式“同步初始化已发起”信号的可选包装器 |
| `PMR_SceneEntry` | 管理单个 Scene 内的 System；初始化时使用 `InitSystem(false)`，退出时注销 | Additive Scene 或需要明确场景所有权的功能 |

Hierarchy 菜单：

| 菜单 | 创建内容 |
| --- | --- |
| `GameObject/PMR_Framework/创建主入口（兼容模式）` | `PMR_MainEntry` + `PMR_Framework` |
| `GameObject/PMR_Framework/创建场景入口` | `PMR_SceneEntry` |
| `GameObject/PMR_Framework/创建框架入口` | 仅 `PMR_Framework`，用于现有兼容路径 |

### 启动顺序

1. `PMR_Framework.Awake` 建立单例、进入 `DontDestroyOnLoad` 并订阅 Unity Scene 事件。
2. 建立 Model 管理器、框架拥有的 System 管理器和全局服务容器。
3. `PMR_SystemMgr` 收集已存在的 `PMR_BaseSystem`，并按 Priority 从小到大排序。
4. `PMR_RuntimeRegistry` 把显式注册的 Global Service、System Binding 与 Injector 应用到服务容器。
5. 框架按显式 System 注册表为缺失的 Global System 创建子物体，随后按管理器顺序注入并同步初始化。
6. 所有 `IAsyncInitSystem` 按 System 顺序逐个执行，进度暴露为 `AsyncInitProgress`。
7. 框架将 `Update/LateUpdate/FixedUpdate` 转发给对应 PMR 更新接口。
8. `Shutdown` 反向释放 System、清空 Model 和服务容器。

`PMR_Framework.OnBeforeSceneLoad/OnAfterSceneLoad/OnBeforeSceneUnload/OnAfterSceneUnload` 提供场景通知。`OnBefore...` 仅在通过 `PMR_Framework.LoadScene*` 或 `UnloadScene` 时触发；直接调用 `SceneManager` 不会补发这些前置事件。

### 当前 PF 工程的作用域映射

`Scenes/StartInterface.unity` 是应用启动场景：`PMR_MainEntry` 与 `PMR_Framework` 同物体，`GameSystem`、自动创建的 Audio/UI/Storage System 作为 Global 持久运行时。`Scenes/ForgeRoom.unity` 放置独立的 `PMR_SceneEntry`，其中的 `RoundMgr`、`RoundService`、`RoundViewService`、`TimeSystem` 与 `CustomerSystem` 按 Scene 注册，并在场景退出时反向注销。普通 `OrderSystem`、`PackSystem` 和 View 组件仍由 Unity 场景生命周期管理，不需要强行升级为 PMR System。

没有 `PMR_SceneEntry` 的旧场景继续使用 Global 兼容路径；因此新增场景级 System 时，应先放置 Scene Entry，再让 System 通过 `PMR_Framework.GetSystem/TryGetSystem` 获取依赖。场景 System 不应持有跨场景对象，也不应自行调用默认 `InitSystem()` 把根物体搬入 `DontDestroyOnLoad`。

`PMR_Framework.IsInitialized` 在同步管理器建立后、自动模块与异步初始化完成前就会设为 `true`。因此 `PMR_MainEntry.Ready` 也不代表所有 `IAsyncInitSystem` 已完成；需要完整异步就绪时应观察 `PMR_SystemMgr.IsAsyncInitializing/AsyncInitProgress` 或建立项目自己的完成屏障。

## 快速开始

### 1. 创建应用入口

使用 `GameObject/PMR_Framework/创建框架入口` 创建 `PMR_Framework`。需要 `PMR_MainEntry.Current/Ready` 时使用 `创建主入口（兼容模式）`；两者都由 `PMR_Framework` 执行真正初始化，不需要绑定全局配置资产。

### 2. 安装可选模块

核心的 Model/System/Event 与多场景能力无需额外模块。需要 UI、Audio、Storage、Net、LocalNet 或 Excel 时，打开 `PMR_Framework/模块/包管理器`，从“官方模块”中选择模块并执行“快速克隆”，也可以通过工具栏从磁盘或 Git 导入完整模块工作区。

导入完成后，模块位于 `Modules/<模块目录>`，Unity 刷新并编译其程序集。干净检出的 `Modules/` 可以为空，这只表示当前没有本地模块实例；官方模块仍会由注册表展示并可随时安装。

### 3. 配置需要的 System

只使用默认值时无需额外操作。需要绑定资源或覆盖序列化参数时，在启动场景预先放置对应 System 组件；框架初始化会复用已有实例，不再自动创建同类型组件。

- `PMR_UIMgr` 直接引用 `PMR_Panel`。
- `PMR_AudioMgr` 直接引用 `PMR_AudioConfig`。
- `PMR_StorageMgr`、`PMR_LocalNetMgr` 与 `PMR_NetworkSync` 的参数直接序列化在组件上。

Panel Database 和 Audio Config 可分别通过 `Create/PMR_Framework/Panel Database` 与 `Create/PMR_Framework/Audio Config` 创建。对应编辑器窗口会直接查找这些资产，不经过中央资产注册表。

### 4. 编写 Model、事件和 System

```csharp
using System;
using PMR;
using PMR_Model;
using PMR_System;
using UnityEngine;

[Serializable]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Gold;

    protected override void OnLoadComplete()
    {
        GameEvents.GoldChanged.Invoke(Gold);
    }
}

public static class GameRuntimeRegistration
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        PMR_RuntimeRegistry.RegisterModelFactory<PlayerModel>(
            () => new PlayerModel());
        PMR_RuntimeRegistry.RegisterSystem<EconomySystem>();
    }
}

public static class GameEvents
{
    public static readonly PMR_Event<int> GoldChanged = new PMR_Event<int>();
}

public sealed class EconomySystem : PMR_BaseSystem, IUpdateSystem
{
    private PlayerModel model;

    protected override void OnInitSystem()
    {
        model = PMR_Framework.GetOrCreateModel<PlayerModel>();
    }

    public void AddGold(int amount)
    {
        model.Gold += amount;
        GameEvents.GoldChanged.Invoke(model.Gold);
    }

    public void OnSystemUpdate() { }
}
```

把 `EconomySystem` 放入主场景，或放入带 `PMR_SceneEntry` 的功能场景。外部代码通过 Facade 获取依赖：

```csharp
PMR_Framework.TryGetSystem(out EconomySystem economy);
PlayerModel player = PMR_Framework.GetOrCreateModel<PlayerModel>();
```

## 核心编程模型

### System

`PMR_BaseSystem` 是带 Unity 生命周期的行为模块，实现 `ISystem`。

- `Awake` 自动注册；重复注册会被管理器忽略。
- `Priority` 越小越先更新；相同 Priority 保持注册顺序。
- `GetSystem<T>` 与 `TryGetSystem<T>` 支持接口或基类查询，并在首次取得时确保初始化。
- 实现 `IUpdateSystem`、`ILateUpdateSystem`、`IFixedUpdateSystem` 接入统一更新顺序。
- 实现 `IAsyncInitSystem` 执行顺序异步初始化；多个异步 System 不并发。
- `OnDisposeSystem` 必须释放静态事件、网络回调和非 Unity 资源。

无父级的根 System 在默认初始化时进入 `DontDestroyOnLoad`；已有父级的 System 不会被自动搬移。由 `PMR_SceneEntry` 管理的 System 使用 Scene 作用域和 `InitSystem(false)`，不应自行跨场景持有场景对象。

### Model

`PMR_BaseModel` 是纯 C# 状态对象，实现公开的 `IModel` 标记契约；生命周期接口由框架内部持有，它本身不静态注册，也不公开独立 Dispose 入口。

- `PMR_Framework.GetOrCreateModel<T>()` 获取 Framework 持有的 Global 实例。
- `PMR_SceneRuntime.GetOrCreateModel<T>()` 获取当前 Scene Runtime 持有的 Scene 实例。
- `GetOrCreateModel<T>` 使用 `PMR_RuntimeRegistry.RegisterModelFactory` 预先登记的创建方式；Registry 只保存 Factory，不保存 Model 实例。
- 同类型 Global 与 Scene Model 使用不同所有者键，不会互相覆盖或隐式回退。
- `DestroyModel<T>` 主动销毁对应所有者实例；Scene 退出清理自己的 Model，Framework 关闭清理全部剩余 Model。
- 精确类型优先于可赋值类型，子类型查询结果会按所有者缓存。
- Model 完成构造并进入管理器后才调用 `OnInitModel`。
- `Save/Load` 依赖持久化服务；加载优先使用 Factory 一并登记的 `copyState`，否则通过 `JsonUtility` 覆盖当前托管实例。
- 内置 `Set/Get/TryGet` 数据仓库是运行时辅助状态，不应默认视为可持久化 schema。

### Event

`PMR_Event` 与 `PMR_Event<T>` 提供唯一订阅、限次触发、异常隔离和调试统计。

```csharp
GameEvents.GoldChanged.Register(OnGoldChanged);
GameEvents.GoldChanged.Register(ShowTutorialOnce, 1);
GameEvents.GoldChanged.UnRegister(OnGoldChanged);
```

事件调用使用监听器快照，一个监听器抛异常不会阻断后续监听器。已销毁的 Unity Object 目标会在调用时清理。`PMR_RegistrationScope` 是所有权和调试信息，不替代普通 C# 对象的显式注销。

## 模块与包管理

核心仓库内置包管理器和官方注册表，但不要求把所有可选模块源码一并提交。`Editor/PMR_PackageManager/PMR_OfficialPackageRegistry.json` 当前注册以下官方模块：

| 模块 | 模块 ID | 主要能力 |
| --- | --- | --- |
| PMR Audio | `PMR.Audio` | SFX/BGM、池化播放与音频配置 |
| PMR Excel | `PMR.Excel` | ScriptableObject 与 Excel 双向转换 |
| PMR LocalNet | `PMR.LocalNet` | Host/Client、Transport、房间与 NetworkSync |
| PMR Net | `PMR.Net` | HTTP 与 WebSocket 客户端 |
| PMR Storage | `PMR.Storage` | Json、Binary、PlayerPrefs 与自定义 Provider |
| PMR UI | `PMR.UI` | 轻量 UI、UIKit、Panel Database 与编辑器工具 |

包管理器区分两类数据：

- **官方注册项**来自内置注册表，描述模块身份、本地候选路径、Git 来源和分段详情；包管理器直接引用注册项的 `descriptionParagraphs` 逐段显示，列表中出现不代表已经安装。旧的单字符串 `description` 仍可作为兼容回退。
- **本地模块实例**来自 `Modules/` 直属子目录中的 `PMR.<Name>Module.json`；包管理器可从官方 Git、其他 Git 地址或磁盘目录导入完整工作区。

导入后，包管理器会根据本地模块实例生成 `ProjectSettings/PMRModuleCatalog.json`。这个目录文件是派生数据，不应手工维护。模块 JSON 的 `enabled` 是包目录元数据；一个模块是否参与运行时，由其程序集是否存在、是否被加载以及是否执行显式 Runtime 注册决定。

AI 自动化通过 `PMR_ModulePackageAI.Execute(json)` 查询和操作包管理器。它提供 `status/list/get/sync/install/import/uninstall`，所有写操作都需要显式确认；卸载还会校验导入来源与工作区路径。完整契约见 [pmr-package-ai Skill](Skills/pmr-package-ai/SKILL.md)。

包管理器窗口支持多选删除、快速克隆和拉取 Git；这些操作按选择顺序进入串行队列，队列完成后统一刷新 AssetDatabase 和模块目录。

## 组件配置

运行时没有全局模块配置对象。已安装模块通过 `PMR_RuntimeRegistry.RegisterSystem<T>` 声明参与 Global 或 Scene 生命周期；仅仅定义一个 `PMR_BaseSystem` 类型不会触发自动创建。模块 JSON 中的 `enabled` 仅是编辑器包目录元数据，不会关闭运行时 System。

| 组件 | 主要配置 |
| --- | --- |
| `PMR_AudioMgr` | Audio Config、SFX 池容量、音量与静音状态 |
| `PMR_UIMgr` | Panel Database、缺失 Canvas 时是否自动创建 |
| `PMR_StorageMgr` | PlayerPrefs 前缀与存储根目录 |
| `PMR_LocalNetMgr` | Transport、端口、心跳、房间发现、压缩与批处理上限 |
| `PMR_NetworkSync` | 玩家/相机 Prefab、自动或手动 Spawn、Interest 与同步参数 |

自动创建的 System 使用源码默认值。需要项目资产或非默认参数时，应在入口初始化前预放并配置组件。若项目不需要某个可选模块，应从项目程序集依赖中移除该模块代码，而不是修改模块 JSON。

## 功能模块

以下能力由官方可选模块提供。对应 API、组件和菜单只会在模块已导入且程序集编译成功后出现。

### UI

PMR 当前保留两套 UI 管理器，职责不同：

| 管理器 | 状态 | 能力 |
| --- | --- | --- |
| `PMR_UIMgr` | 类型加载后作为 Global System 自动创建；可预放组件绑定数据库 | 注册表、跨场景查找、Show/Hide、淡入淡出、Overlay Canvas、静态快捷 API |
| `PMR_UIKitMgr` | 同为具体 System，会参与 Global 自动创建 | Normal/Popup/TopMost 三层 Canvas、Panel 栈、模态遮罩、过渡、LRU 面板池、`PMR_BasePanel` 生命周期 |

当前项目代码使用轻量路径：

```csharp
PMR_UIMgr.Show("InventoryPanel");
PMR_UIMgr.Hide("InventoryPanel");
bool visible = PMR_UIMgr.IsVisible("InventoryPanel");
```

高级 UIKit 面板继承 `PMR_BasePanel`，通过 `OnInit/OnOpen/OnShow/OnHide/OnClose/OnPoolReuse` 管理状态。两套管理器可以读取同一个 `PMR_Panel` 数据库，但不要让它们同时拥有同一个运行时面板实例。

UIKit 的 Layer/Modal 同时存在于 Database Entry 与 `PMR_BasePanel` 组件配置中，使用前应保持两边一致。`PMR_UIMgr` 不要求面板继承 `PMR_BasePanel`。

### Audio

`PMR_AudioMgr` 从组件自身序列化的 `config` 字段读取 `PMR_AudioConfig` 中分组后的 SFX/BGM：

- SFX 池化播放、3D 位置播放、音量与 Pitch 变化效果。
- 连击音效序列。
- BGM 播放、暂停、淡出、CrossFade、播放列表前后切换。
- API 可按 `clipId`，或按 `groupId + clipId` 查找。

配置入口：`PMR_Framework/Audio/音频配置`。

AudioMgr 初始化时会在框架物体上添加 `AudioListener`；场景已有 Listener 时应检查并处理重复 Listener。

### Storage

`PMR_StorageMgr` 提供统一的 `Save/Load/Exists/Delete/ClearAll`：

```csharp
var storage = PMR_Framework.GetSystem<PMR_StorageMgr>();
var playerData = new PlayerData();
storage.Save("player", playerData, StorageBackend.Json);

if (storage.Load("player", out PlayerData loaded, StorageBackend.Json))
{
    // 使用 loaded
}
```

| 后端 | 实现 | 注意事项 |
| --- | --- | --- |
| `Json` | `JsonUtility` + `.json` 文件 | 人类可读，遵循 Unity 字段序列化规则 |
| `Binary` | `BinaryFormatter` + `.bin` 文件 | 类型需可序列化；只用于可信本地数据，不读取不可信文件 |
| `PlayerPrefs` | JSON 字符串 | 适合少量设置；当前 `ClearAll` 会调用 `PlayerPrefs.DeleteAll()` |

带 `StorageBackend` 的重载会按后端创建并缓存 Provider。使用不带后端的重载前，必须先 `SwitchProvider` 或 `SetProvider`。

`PMR_BaseModel.Save/Load` 默认选择 Binary，但只有满足二进制序列化要求的具体 Model 才能成功；保存失败只记录日志，不能把 `Save()` 调用本身视为成功确认。

### ServerNet

`PMR_NetMgr` 用于远程 HTTP/WebSocket 服务，不等同于局域网联机：

- Fluent HTTP：GET/POST/PUT/DELETE、Header、Query、JSON/Form/Raw Body、Timeout 与 Retry。
- WebSocket：多 URL 连接、二进制/文本发送、连接状态与事件回调。
- 主线程调度由内部 Dispatcher 处理。

### LocalNet 与 NetworkSync

`PMR_LocalNetMgr` 负责 Host/Client、传输、心跳、类型化消息、房间发现和网络场景；`PMR_NetworkSync` 负责网络对象和状态同步。

| 层 | 能力 |
| --- | --- |
| Transport | TCP、带可靠层的 UDP、KCP、WebSocket Client；当前 WebSocket Host 仍是占位实现 |
| Message | `RegisterMsg<T>`、`Send/SendTo/Broadcast`、可靠或非可靠通道 |
| Room | 创建/关闭房间、UDP 扫描、加入/离开、房间广告 |
| Scene | Host 驱动 `LoadSceneNetwork`，Client 接收进度 |
| Object | Prefab 注册、Spawn/Despawn、Owner、Interest 范围 |
| Behaviour | Transform、客户端预测与调和、`SyncVar`、Server/Client/Target RPC |
| Collection | `SyncList<T>`、`SyncDict<TKey,TValue>` |
| Component | Animator、Rigidbody、Rigidbody2D、网络时间 |
| Optimize | 消息合并、GZip 压缩、Byte Pool |

```csharp
[Serializable]
public sealed class ReadyMessage
{
    public string PlayerId;
}

var lan = PMR_Framework.GetSystem<PMR_LocalNetMgr>();
lan.RegisterMsg<ReadyMessage>(100);
lan.StartHost(7777); // Client 使用 lan.Connect(ip, 7777)
```

双方应为共享消息显式分配相同 ID；依赖自动 ID 时，注册顺序必须完全一致。项目消息应避开 NetworkSync 的 `10-14` 和框架控制段 `0xFFF0-0xFFFE`。`PMR_NetMonoBehaviour` 会自动补充 `PMR_NetworkIdentity`；需要稳定 Scene ID 的场景对象应预先配置 Identity。联网改动必须分别验证 Host 与 Client 路径。

RPC 通过 `PMR_NetMonoBehaviour.RegisterRpc` 注册类型安全的调用委托，并通过 `InvokeServerRpc/InvokeClientRpc/InvokeTargetRpc` 发送。SyncVar 通过 `RegisterSyncVar` 注册 getter、setter 与可选 hook；玩家运行时不会扫描 RPC/SyncVar 特性。

网络消息优先使用带 `[Serializable]` 且包含 public instance fields 的 DTO。`PMR_NetSerializer` 与 Unity/Storage 序列化契约不同：private 字段、List/Dictionary 和本文的可序列化字典/元组不会自动成为可靠网络载荷；标量 RPC 参数和同步集合元素也应先做双端 round-trip 测试。多个长度前缀使用 `ushort`，单项数据保持在 65536 字节以内。

## 基础设施与序列化

### 序列化工具箱

`PMR_SerializableDictionary<TKey,TValue>` 与 2/3/4 元 `PMR_SerializableTuple<T...>` 可直接用于 `MonoBehaviour`、`ScriptableObject` 和普通 `[Serializable]` 数据，并有专用 Inspector Drawer。

```csharp
using System;
using PMR;
using UnityEngine;

[Serializable]
public sealed class PlayerData
{
    public PMR_SerializableDictionary<string, int> Attributes = new();
    public PMR_SerializableTuple<string, int, Color> Profile =
        PMR_SerializableTuple.Create("Player", 1, Color.white);
}
```

- 字典实现 `IDictionary<TKey,TValue>`，支持索引器、增删、枚举和 `ToDictionary()`。
- Inspector 会校验空键与重复键；反序列化时重复键以后项为准。
- 元组支持属性访问、解构、值比较以及与 C# ValueTuple 的隐式转换。
- 这些容器面向 Unity Inspector、JsonUtility 和 PMR Storage；用于 LocalNet 前需要转换为经过验证的 public-field DTO。

### 通用设施

| 工具 | 用途 |
| --- | --- |
| `PMR_ObjectPool<T>` | 托管对象池 |
| `PMR_GameObjectPool` / `PMR_ComponentPool<T>` | GameObject/Component 预热、获取、归还和容量限制 |
| `PMR_LRUCache<TKey,TValue>` | 固定容量 LRU 缓存 |
| `PMR_Interpolator` | None、Linear、Spring 位置/旋转插值 |
| `PMR_BinaryWriter/PMR_BinaryReader` | 池化 Writer 与基础二进制读写 |
| `PMR_NetSerializer` | 显式注册的零反射网络 Codec，未知结构回退 `JsonUtility` |
| `PMR_ColorDebug` | 带条件编译的彩色日志 |
| `[LogCall]` / `[ProfileCall]` | AOP 调用与耗时日志标记 |

`PMR_BinaryWriter` 的静态池不是线程安全的，只应在主线程使用。

## 编辑器工具

### 菜单索引

| 菜单 | 功能 |
| --- | --- |
| `PMR_Framework/模块/包管理器` | 浏览官方注册项与本地实例，从磁盘或 Git 导入模块工作区 |
| `PMR_Framework/模块/创建器` | 在 `Modules` 下生成 Editor 模块元数据骨架 |
| `PMR_Framework/Debug/系统面板` | System 类型、运行状态、Priority、Global/Scene 作用域 |
| `PMR_Framework/Debug/事件统计` | 事件、订阅者、剩余次数、作用域和触发统计 |
| `PMR_Framework/Audio/音频配置` | Audio Group 与 Clip 配置（需 PMR Audio） |
| `PMR_Framework/UI/UI面板配置` | Panel Database 搜索、校验和编辑（需 PMR UI） |
| `PMR_Framework/UI/UIKit` | UIKit 脚本生成与配置（需 PMR UI） |
| `PMR_Framework/UI/UI排序工具` | Sorting Layer 辅助（需 PMR UI） |
| `PMR_Framework/Tools/Excel/SO 转 Excel` | 批量导出 ScriptableObject（需 PMR Excel） |
| `PMR_Framework/Tools/Excel/Excel 转 SO` | 写回已有 ScriptableObject，支持 Undo（需 PMR Excel） |

### Excel 双向转换

SO/Excel 工具使用一个 Sheet 表示一个 ScriptableObject。首列通过 `$PMR`、`$SO`、`$CLASS`、`$LIST`、`$ITEM` 与 `$TEMPLATE` 表达层级；两个空格表示一级嵌套。

- `SO 转 Excel` 可一次导出多个 SO，并控制隐藏字段、脚本引用和显示名。
- `Excel 转 SO` 只写回已有资产，不生成新 C# 类型或 SO 资产。
- `$SO` 路径决定导入目标 Sheet；对象引用优先按 `Assets/...` 路径解析。
- 空 List 导出为不参与导入的 `$TEMPLATE`，复制并改为 `$ITEM` 后可增加元素。
- Project 右键菜单 `Assets/PMR Excel` 提供选中资产的快捷导入/导出。

安装 PMR Excel 后，格式细节见 `Modules/pmr_-excel/README.txt`。

### PMR Editor Toolkit

`PMRFrameworkEditor` 提供 `PMR.Editor` 命名空间下的复用控件：

- `PMR_InspectorGUI`：TabBar、Primary/Secondary/Tertiary 分级栏、Breadcrumb。
- `PMR_SearchTreeNode<T>`：稳定键、分组、搜索文本和图标。
- `PMR_SearchTreeEditorWindow<T>`：左侧搜索树、右侧 Inspector、可拖动分隔条、刷新、定位、双击、创建/删除和上下文菜单钩子。

```csharp
selectedTab = PMR_InspectorGUI.TabBar(selectedTab, "基础", "高级");
expanded = PMR_InspectorGUI.SectionBar(
    expanded, "角色属性", PMR_InspectorSectionLevel.Primary);
```

树节点必须使用 Asset GUID 或数据库 ID 等稳定键。`BuildTree()` 保持只读，创建、删除、Undo 与保存放在明确的命令钩子中。完整示例见 [PMR Editor Toolkit API](Skills/pmr-editor-toolkit/references/api.md)。

### AI 面板桥

`PMR_UIAI.Execute(json)` 提供 Panel Database 的结构化 `status/list/get/validate/upsert/unregister` 操作。修改前应先 validate，并通过 UI 模块自带的 [pmr-ui-ai Skill](Modules/pmr_-ui/Skills/pmr-ui-ai/SKILL.md) 获取请求契约。

## 程序集与目录

| 程序集 | 路径 | 职责 |
| --- | --- | --- |
| `PMRFramework` | 根目录及 `Base/Core/Interfaces/Utilities` | 核心运行时代码，无 `UnityEditor` 依赖 |
| `PMRFrameworkEditor` | `Editor` | 模块元数据/包管理、诊断、序列化 Drawer、Editor Toolkit |
| 各模块 Runtime 程序集 | `Modules/<模块>/Runtime` | 模块运行时能力；安装后独立编译并引用核心程序集 |
| 各模块 Editor 程序集 | `Modules/<模块>/Editor` | 模块专属编辑器工具，如 `PMRUIEditor`、`PMRExcelEditor` |

```text
pmr_-framework/
|-- Base/                 生命周期基类、事件、池、插值、网络序列化
|-- Core/                 入口、管理器、运行时上下文和服务容器
|-- Interfaces/           System、Model、更新和存储契约
|-- Modules/              包管理器导入的可选模块工作区；未安装时可为空
|-- Utilities/            日志与 Unity 可序列化容器
|-- Editor/               模块元数据、包管理和核心编辑器工具
`-- Skills/               AI 路由与领域知识
```

消费项目的运行时 `.asmdef` 引用 `PMRFramework`，并按实际使用能力引用已安装模块的 Runtime 程序集。编辑器扩展同时引用自己的运行时程序集和所需 PMR Editor 程序集，禁止从运行时代码引用 `UnityEditor`。

## AI Skills

AI 处理框架任务时先读取 [Skill Bus](Skills/skill-bus/SKILL.md)，由它选择最小领域 Skill：

| Skill | 用途 |
| --- | --- |
| `pmr-framework` | 生命周期、Model/System/Event、配置和所有运行时模块 |
| `pmr-editor-toolkit` | Inspector Tab/分级栏和搜索树编辑器 |
| `pmr-package-ai` | 结构化查询、安装、导入和安全卸载 PMR 模块包 |
| `pmr-audio` / `pmr-excel` / `pmr-local-net` | 对应已安装模块的领域实现与验证规则 |
| `pmr-net` / `pmr-storage` / `pmr-ui` | 对应已安装模块的领域实现与验证规则 |
| `pmr-ui-ai` | 结构化查询、校验和修改 Panel Database |
| `skill-accumulator` | 修复或沉淀可复用的 PMR Skill 知识 |

源码优先于 README 和 Skill；当源码改变稳定契约时，应同步更新对应 Skill 参考。

## 使用约束

- 不要把 Model 当场景对象容器；Unity Scene 引用应由 System 或 View 持有。
- 不要在需要框架排序时另写普通 Unity `Update`；实现 PMR 更新接口。
- 不要混用 `PMR_UIMgr` 与 `PMR_UIKitMgr` 对同一面板的所有权。
- 不要从不可信来源加载 Binary Storage；当前实现使用 `BinaryFormatter`。
- 不要依赖 LocalNet 自动消息 ID 跨不同注册顺序保持一致。
- 不要在 `PMR_SearchTreeEditorWindow.BuildTree()` 中修改资产。
- 官方注册项表示可安装模块，不表示本地已经存在对应模块实例。
- 模块 JSON 是 Editor 包目录协议，不是运行时配置或启停机制。
- 不要在启动场景入口建立前过早访问 `PMR_Framework.Instance`；Singleton getter 可能创建入口并抢占后续场景中配置好的实例。
- 框架会复用初始化时已经注册的同类型 System；需要自定义序列化配置时，必须在入口初始化前预放组件。
- `Shutdown()` 调用已注册生命周期并清空注册表，但不会自动销毁所有 GameObject、清空所有静态事件或释放框架外资源。
- 修改网络、持久化或生命周期后，至少验证初始化、查询、场景切换、重复注册和反向释放路径。

## License

见 [LICENSE](LICENSE)。
