<p align="center">
  <img src="https://gitee.com/PXY2333/pmr_-framework/raw/master/Branding/PMR_Logo.svg" alt="PMR Framework logo" width="128" height="128">
</p>

<h1 align="center">PMR Framework</h1>

<p align="center"><strong>v2.0.0</strong> · Unity 分层双态开发框架</p>

<p align="center">
  <a href="https://gitee.com/PXY2333/pmr_-framework/blob/master/README.md" aria-current="page">简体中文</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/blob/master/README.en.md">English</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/wikis/Home">完整文档 Wiki</a> · <a href="https://gitee.com/PXY2333/pmr_-framework/wikis/index">AI 阅读入口</a>
</p>

**PMR（Per Module Revolution）** 为 Unity 项目提供业务分层、Global / Scene 生命周期、命令执行与撤销，以及配套的运行调试工具。编辑态配置场景和资源，运行态由框架装配并管理业务实例。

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

<a id="getting-started"></a>

## 快速开始

### 1. 接入框架

1. 将框架目录放入项目 `Assets`，保留 `.meta` 文件。
2. 在 Unity Package Manager 安装 Addressables、uGUI 和 TextMeshPro。Unity 6 的 TMP 随 uGUI 提供，首次使用时按提示导入 TMP Essential Resources。
3. 业务 asmdef 引用 `PMRFramework`；编辑器扩展另引 `PMRFrameworkEditor`，使用可选模块时另引对应程序集。
4. 在启动场景选择 `GameObject > PMR_Framework > MainFrameWork`，保存场景。项目保留一个全局入口，它会跨场景保留。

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

框架自动创建这两个已注册类型。需要 Inspector 引用的 System 可在初始化前预放到场景并配置。调用前等待 `MainFrameWork.Current != null && MainFrameWork.Current.IsReady`，然后使用：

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

Slot 是主要面向中大型项目的可选能力，不影响普通 Model 字段与 Data API。Model 保存 `SlotPosition`，通过基类 `DigSlot/GetSlot/FillSlot` 管理固定结构的数据与缓存。Slot 不注册，可用 `SlotAlias/Tag` 设置展示信息。Play Mode 下的 `/DigSlot <Model,Slot>` 和 `/FillSlot <Model,Slot>` 支持 CLI Undo；填坑撤销需要 Slot 提供可恢复快照。详见 [Slot 契约与示例](Base/Models/Slots.md)。

<a id="source"></a>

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
