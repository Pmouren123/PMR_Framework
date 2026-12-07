<p align="center">
  <img src="https://gitee.com/PXY2333/pmr_-framework/raw/master/Branding/PMR_Logo.svg" alt="PMR Framework logo" width="128" height="128">
</p>

<h1 align="center">PMR Framework</h1>

<p align="center"><strong>v2.0.0</strong> · Unity 分层双态开发框架</p>

<p align="center">
  <a href="https://gitee.com/PXY2333/pmr_-framework/blob/master/README.md" aria-current="page">简体中文</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/blob/master/README.en.md">English</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/wikis/Home">完整文档 Wiki</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/wikis/index">AI 阅读入口</a>
</p>

**PMR（Per Module Revolution）** 为 Unity 项目提供业务分层、Global / Scene 生命周期、命令执行与撤销，以及配套的运行调试工具。编辑态配置场景和资源，运行态由框架装配并管理业务实例。

支持 Unity 2022.3 LTS 与 Unity 6，适用于 2D 和 3D 项目。核心不绑定相机投影、2D/3D 物理、渲染管线或输入系统；这些由项目选择。各版本的实测范围见 [IL2CPP 验证记录](Skills/pmr-framework/references/aot.md#verification)。

## 核心能力

| 能力 | 用途 |
| --- | --- |
| System / Model / Command / Event | System 组织流程，Model 保存状态，Command 封装操作，Event 通知变化 |
| Global / Scene 归属 | 管理跨场景对象与场景内对象的初始化、更新和释放 |
| Command 与 CLI | 业务代码、调试面板与文本入口复用同一操作，按次登记撤销 |
| 运行调试 | 检查 System、查看 Model 的 Slot 实时数据、查看事件和执行命令 |
| 图与编辑器基础 | 扩展业务图、数据窗口、Inspector 和节点编辑器 |
| 基础工具 | 对象池、消息容器、集合、服务容器与场景对象路由 |

UI、音频、存储、网络等可选功能按需安装，用法见各模块 README。内置 CLI 和 `CLIRuntimeHelper` 随核心提供。

## 推荐工作流

1. 按业务模块确定配置、Model 状态、System/Command 操作和事件中心，并明确各自的 Global / Scene 归属。
2. 新增共享业务通知优先定义 `PMR_EventCenter`：构造函数用 `CreateEvent` 定义具名事件，启动前声明注册，通过 MainFrameWork 或明确的 ScenesFramework 获取所属实例。
3. UI、玩法与 CLI 复用同一业务入口：校验 → 修改 Model → 发布变化通知。成功 Undo 恢复状态后也通知；每次变化由一个入口负责发布。
4. Panel/View 在自身有效期间订阅，打开时先订阅再查询完整状态，关闭或回收时从同一中心解绑。Scene 重进重新获取中心。
5. 验证执行、拒绝、Undo、界面重开与场景退出/重进；使用事件统计检查实际订阅，需要次数和调用点时主动开启录制。

需要返回值或必须完成的业务继续通过 System/Command 明确调用，事件用于通知已发生的事实，权威状态保存在 Model。完整规划与交付见[项目开发流程](Skills/pmr-framework/references/game-development-workflow.md)，代码示例见[业务闭环](Skills/pmr-framework/references/workflows.md#recommended-business-loop)。

<a id="getting-started"></a>

## 快速开始

### 1. 接入框架

1. 将框架目录放入项目 `Assets`，保留 `.meta` 文件。
2. 在 Unity Package Manager 安装 Addressables、uGUI 和 TextMeshPro。Unity 6 的 TMP 随 uGUI 提供，首次使用时按提示导入 TMP Essential Resources。
3. 业务 asmdef 引用 `PMRFramework`；编辑器扩展另引 `PMRFrameworkEditor`，使用可选模块时另引对应程序集。
4. 在启动场景选择 `GameObject > PMR_Framework > MainFrameWork`，保存场景。项目保留一个全局入口，它会跨场景保留。

| Unity 版本 | 核心依赖配置 |
| --- | --- |
| 2022.3 LTS | Addressables 1.22.3、uGUI 1.0.0、TextMeshPro 3.0.7 |
| Unity 6 | 使用对应 Editor 支持的 Addressables 2.x 与 uGUI 2.x；TMP 随 uGUI 提供 |

以上是验证基线，不代表其他包版本均不兼容。导入后 Unity 自动编译核心为 `PMRFramework.dll`，现有业务和模块 asmdef 继续引用 `PMRFramework`。

### 2. 定义状态和业务

以下脚本分别保存到自己的业务目录。

`PlayerModel.cs`：

```csharp
using PMR;
using PMR_Model;

[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
}
```

`PlayerSystem.cs`：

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

将 `PlayerSystem` 挂到启动场景中的 GameObject 并配置 Inspector 引用。`RegisterSystem` 只声明归属并注册已挂载组件，不会创建缺失的 System；`PlayerModel` 仍由框架自动创建。调用前等待 `MainFrameWork.Current != null && MainFrameWork.Current.IsReady`，然后使用：

```csharp
MainFrameWork.Call<PlayerSystem>(system => system.TryAdjustCoins(10));
int coins = MainFrameWork.Query((PlayerSystem system) => system.CurrentCoins);
```

进入 Play Mode，通过上面的 Query 读取金币。`Model Panel` 展示 Model 元信息与可选 Slot；普通字段不再在面板实时监控。包含就绪等待脚本的完整示例见 Wiki 的[接入指南](https://gitee.com/PXY2333/pmr_-framework/wikis/01-快速开始/接入指南)。

<a id="lifecycle"></a>

### 生命周期约定

- `MainFrameWork` 管理 Global 对象；场景对象由该场景的 `ScenesFramework` 管理，使用 `[RegisterSystem(FrameworkType.Scene, "场景Key")]` 和对应的 `RegisterModel`，与入口的 `Framework Key` 保持一致。
- 每个 Unity Scene 只接受一个 `ScenesFramework`，并存入口使用唯一 Key。通过明确的场景入口访问对象；查询不会创建对象或跨归属回退。
- System 初始化与释放写在 `OnInitSystem` / `OnDisposeSystem`，帧逻辑使用 PMR 更新接口。释放钩子也可能用于部分初始化失败的对象。
- `IsReady` / `Ready` 只表示同步初始化完成；依赖异步资源时，还需等待业务就绪信号。

<a id="commands"></a>
<a id="cli"></a>

## Command、CLI 与撤销

将下面代码保存为 `AdjustCoinsCommand.cs`，复用前面的 System 和 Model：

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

`RegisterCLICommand` 同时注册宿主与文本入口。仅供业务调用的命令可继承 `PMR_Command.BaseCommand` / `BaseCommand<T>`，使用 `[RegisterCommand(typeof(PlayerSystem))]`；异步操作可用 `AsyncCliCommand<TSystem, TParameter>`。

进入 Play Mode，在 `PMR_Framework > Debug > PMR CLI` 中依次输入：

```text
/gm -1
/coins 10
/coins 20
/undo
/undo
```

金币相对执行前依次变化 `+10 → +30 → +10 → 0`。`/help` 查看帮助，`/Player Help` 查看分类；Tab 补全命令，↑↓ 切换输入历史。默认运行时调试权限为 `Debug.isDebugBuild`，命令仍需自行校验业务权限与参数。

<a id="command-undo"></a>
<a id="cli-undo"></a>

业务代码通过宿主执行，并从同一通道撤销：

```csharp
var system = MainFrameWork.GetSystem<PlayerSystem>();
system.ExecuteCommand<AdjustCoinsCommand, int>(10);
system.UndoCommand<AdjustCoinsCommand>();
```

- 修改成功后用 `RegisterUndo(...)` 保存本次目标和变化量；撤销回调返回 `true` 消费记录，返回 `false` 保留供重试。
- 每个通道保留最近 5 条成功、非只读且有撤销凭据的记录，只能撤销最新一条。无凭据操作不改变已有撤销栈。
- 编辑器 CLI 与 System Panel 共用历史；运行时 CLI、各 System 的直接调用历史分别独立。异步命令通过 `ExecuteCommandAsync` 等待完成后再撤销。

<a id="runtime-cli-ui"></a>

游戏内控制台可在自己的 Canvas 添加 `PMR > CLI > CLI Runtime Helper`，设置 TMP `Input` 和可选按钮、输出引用，即可接入提交、补全和历史。详细接线、执行结果和旧版迁移见 Wiki 的[CLI 运行时接入](https://gitee.com/PXY2333/pmr_-framework/wikis/02-核心功能/04-命令与CLI/CLI运行时接入)。

<a id="editor-tools"></a>

## 调试与扩展

| Unity 菜单（`PMR_Framework > Debug` 下） | 用途 |
| --- | --- |
| `System Panel` | 选择 System，执行 Command 并撤销 |
| `Model Panel` | 查看 Model 的 Slot 列表，选中 Slot 查看实时数据并填坑释放 |
| `事件统计` | 查看事件与监听 |
| `PMR CLI` | 命令输入、日志和撤销 |
| `PMR CLI 命令查询` | 搜索命令、查看用法、收藏与创建命令脚本 |

Editor 专用命令继承 `PMR.Editor.EditorCommand`，无需 System 宿主；是否需要 Play Mode 由具体命令决定。面板名称和目录分别用 `SystemAlias/Tag`、`ModelAlias/Tag`、`CommandAlias/Tag` 配置，与 CLI 执行名独立。

Slot 是可选的数据与缓存生命周期能力。继承 `PMR_BaseSlot` 声明普通字段/属性；Model 可手动 `DigSlot<TSlot>()`，或在 `SlotPosition<TSlot>` 字段加可选的 `[DigOnInit]`，在 `OnInitModel()` 前自动挖坑；非泛型字段用 `[DigOnInit(typeof(TSlot))]`，无需传 `this`，不会自动加载。生成器提供具体工厂与私有字段的 AOT 保留路径。业务直接调用 `LoadAsync/GetSlot/Release`。Model 就绪与 Slot 加载完全独立；填坑自动清理显式登记的资源凭证。原有 `BaseSlot<TData>` 和 Model Get/Fill API 仍可使用。Slot 不注册，可用 `SlotAlias/Tag` 设置展示信息。Play Mode 的 `/DigSlot`、`/FillSlot` 支持 CLI Undo，填坑撤销需显式快照与恢复。详见 [Slot 契约与示例](Base/Models/Slots.md)。

## 框架事件中心

业务事件中心继承 `PMR_EventCenter`，在构造函数用 `CreateEvent` 定义事件。`[RegisterEventCenter]` 注册到全局，`[RegisterEventCenter(FrameworkType.Scene)]` 为每个场景框架创建独立实例；第二个参数可指定 FrameworkKey。

通过 `MainFrameWork.GetEventCenter<T>()` 或指定 `ScenesFramework` 的 `GetEventCenter<T>()` 获取，查询不跨归属回退。场景退出和全局关闭会自动清空所属中心的订阅与计数。旧的独立 PMR_Event 和静态事件保持可用。完整示例、手动创建及清理规则见 [事件中心](Base/Events/EventCenters.md)。

<a id="il2cpp"></a>

## IL2CPP 与编译期注册

框架随附 Roslyn 代码生成器，将注册特性编译为各程序集内的类型工厂、CLI 元数据和类型化调用。IL2CPP Player 不再扫描程序集注册类型；Editor / Mono 保留反射兼容路径。保留 `Analyzers/PMR.RegistrationGenerator.dll` 及其 `.meta` 中的 `RoslynAnalyzer` 标签。

用户无需自行构建生成器、安装 .NET SDK 或运行脚本。随附 DLL 只在 Unity 编译时工作，不进入 Player；生成的核心代码编入 `PMRFramework.dll`，业务代码编入各自程序集。构建游戏时 Unity 自动处理这些程序集；IL2CPP 会进一步转换为原生代码，因此最终游戏目录不一定保留同名 DLL。`Tools~/RegistrationGenerator/build.ps1` 仅供框架维护者修改生成器后重建发布 DLL。

构建顺序是 **生成注册代码并编译 C# → Unity Linker 裁剪 → IL2CPP 转换**。生成器在裁剪前已写入启动入口、`RegisterSystem<T>()` 和直接 `new Model/Command()` 工厂；Linker 沿入口与委托引用保留注册所需代码，无需等游戏运行时才发现类型。此机制不代表注册类型的所有反射成员都会保留，其他反射用途仍需单独处理。

IL2CPP 编译中的 `PMRAOT001` 会指出无法静态访问的注册类型或 CLI 参数字段等问题。迁移规则、裁剪边界与实测范围见 [IL2CPP 指南](Skills/pmr-framework/references/aot.md)。其他目标平台的 Player 构建和运行仍需单独验证。

统一 AOT 入口 `PMR_AotProcessor` 负责注册提供器的安装、Reset 重放和 CLI 静态注册。CLI 的专用处理器位于 `CLIRunTimeCore/Registration/CliAotProcessor.cs`；生成代码通过 `RegisterCli` 一并注册工厂、元数据和类型化调用。IL2CPP 缺少静态声明时明确报错，不再回退到反射。显式接入方式见 [统一处理器](Skills/pmr-framework/references/aot.md#unified-aot-processor-and-cli-handler)。

<a id="source"></a>

## 项目构建设置

通过 `PMR_Framework > Settings > PMR Setting` 打开配置页，默认目标为 Windows x64，支持 Android、iOS、Windows、macOS 和 WebGL。选择平台、切换 Unity 目标后，点击“应用到 Unity Project Settings”，实际更新脚本后端、托管裁剪级别及 Android 的 APK/AAB、ARM 架构设置；随后仍从 Unity 构建界面打包。

“资源”页的“Slot 资源加载”统一选择加载器及其配置。框架提供 `Addressables`、`Customer`，模块通过 `PMR_SlotLoaderConfiguration` 自动增加选项和内嵌配置；选择后点击“应用资源加载设置”。扩展契约见 [Slot 加载器配置](Editor/Build/README.md#slot-resource-loaders)。

所有构建必须与 PMR 配置一致，目标或设置不一致会在构建前报错，此规则不可关闭。各端模板保存于 `ProjectSettings/PMR_Setting.asset`；Windows/macOS 共用 Unity 的 Standalone 后端与裁剪设置，换端后需重新应用模板。运行时代码通过 `PMR_Environment` 读取 Unity 宏确定的实际环境，编辑器配置不会进入 Player。详见 [构建设置与平台隔离](Editor/Build/README.md)。

## 文档与源码

[完整使用手册与架构图 → Wiki](https://gitee.com/PXY2333/pmr_-framework/wikis/Home)

首次使用从[接入指南](https://gitee.com/PXY2333/pmr_-framework/wikis/01-快速开始/接入指南)开始；详细 API、生命周期、CLI、包管理和常见问题见[完整文档索引](https://gitee.com/PXY2333/pmr_-framework/wikis/文档索引)。

给 AI 阅读时，从 [AI 阅读入口](https://gitee.com/PXY2333/pmr_-framework/wikis/index)开始，按任务选择文档。该页汇总框架约定、推荐阅读顺序与全部页面的完整 Wiki 页面 URL。

- [项目开发流程](https://gitee.com/PXY2333/pmr_-framework/blob/master/Skills/pmr-framework/references/game-development-workflow.md)：需求、模块选择、实现与交付。
- [图基础与编辑器扩展](https://gitee.com/PXY2333/pmr_-framework/blob/master/Base/Editor/BaseGraph.md)：运行时图驱动、独立窗口与嵌入式编辑器。
- [源码](https://gitee.com/PXY2333/pmr_-framework/tree/master/Core) / [编辑器目录](https://gitee.com/PXY2333/pmr_-framework/blob/master/Editor/README.md) / [程序集归属](https://gitee.com/PXY2333/pmr_-framework/blob/master/Skills/pmr-framework/references/assemblies.md)。
- AI 开发入口：[AGENTS.md](https://gitee.com/PXY2333/pmr_-framework/blob/master/AGENTS.md) → [Skill Bus](https://gitee.com/PXY2333/pmr_-framework/blob/master/Skills/skill-bus/SKILL.md)。

## 许可证

[LICENSE](https://gitee.com/PXY2333/pmr_-framework/blob/master/LICENSE)
