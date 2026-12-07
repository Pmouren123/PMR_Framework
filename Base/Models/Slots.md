# Optional Model Slots

Slot 是面向中大型项目的可选数据与缓存生命周期能力。普通 Model 继续使用字段、属性和现有 Data API；同一 Model 可以混合使用。Slot 不需要类型注册，也不属于可安装模块。

## Ownership and API

- 新的属性式 Slot 继承 `PMR_BaseSlot`，直接声明字段或属性，无需实现 `Read/Modify`。`ReadData()` 默认返回当前 Slot，供 Model Panel 只读展示。`BaseSlot<TData>` 的显式 `Read/Modify/OnFill` 契约仍可使用；属性式 Slot 的 `ModifyData` 默认拒绝，需通过具体属性修改。
- `PMR_BaseModel.DigSlot<TSlot>()` 返回 `SlotPosition<TSlot>`。Model 保存这个非序列化句柄，业务使用 `position.GetSlot()` 取得强类型数据，使用 `position.LoadAsync()` 加载，使用 `position.Release()` 结束占用。句柄内部弱引用所属 Model，不持有 Slot 实体；旧的非泛型句柄和 Model `GetSlot/TryGetSlot/FillSlot` API 仍可使用。
- 可选的 `[DigOnInit] private SlotPosition<BackpackSlot> backpack;` 在每次 Model 生命周期的 `OnInitModel()` 前自动挖坑并赋值，所属 Model 就是当前实例，不传 `this`。非泛型字段写作 `[DigOnInit(typeof(BackpackSlot))] private SlotPosition backpack;`；没有泛型或显式类型时不猜测 Slot 类型。未标记字段继续手动 `DigSlot<TSlot>()`。标记支持继承链中的私有字段，同名字段各自占用；仅用于可写实例字段，不能用于 static/readonly。
- 自动挖坑只同步执行 OnDig，不自动加载；重复初始化已就绪 Model 不重复挖坑。初始化失败由原有 Model 回滚统一清理；重新开始生命周期会重新赋值新句柄，旧句柄保持失效。提前 Release 后不会自动补坑，仍由业务显式决定。
- Position 的 `Id/SlotType/IsValid` 描述占用，`IsLoading/IsLoaded` 描述加载。`GetSlot` 不触发加载，也不要求加载完成；业务自行决定哪些字段必须在 `await LoadAsync()` 后读取。失效句柄的 Get/Load 抛异常，TryGet 返回 false，重复 Release 返回 false。
- `Positions` 是只读的有效占用视图；`SlotCount` 和 `SlotRevision` 用于诊断。外部遍历过程中不要修改集合；批量操作先复制句柄。
- `FillSlot(position)` / `position.Release()` 先使句柄失效并解除持有，再清理。重复/空填坑返回 false，其他 Model 的句柄抛异常。传统 `BaseSlot<TData>` 成功清理后仍可在原 Model 内复用；属性式 `PMR_BaseSlot` 使用新实例，避免对任意属性执行隐式重置。加载未退出的实例不复用。普通新挖坑绝不复用旧句柄。
- `FillAllSlots()` 先使整个快照失效，再逐项清理；拒绝清理期间挖坑，继续其他项后汇总异常。释放失败的实例不复用、不自动重试。
- Model 释放先执行业务 `OnDisposeModel`，再统一填坑，即使业务钩子抛异常也完成 Slot 和 Data 清理。初始化失败沿同一路径回滚。Model 生命周期结束时释放内部复用池的引用。
- `ClearData()` 只清除传统 Data 字典，不填坑。API 沿用 Unity 主线程使用约定。不可持久化 Position，不可跨填坑缓存解析得到的 Slot 实体或借用的数据引用。

`GetSlot()` 和传统 `Read()` 返回的数据都是借用，不增加资源计数；需要独立快照时自行复制。普通字段或属性赋值不会自动取得资源使用权。`OnFill()` 负责解除业务引用或重置传统可复用 Slot；框架不根据 Sprite 等字段类型猜测卸载方式。

## Loading and resource ownership

`PMR Setting > 资源 > Slot 资源加载` 统一配置项目默认加载器。框架提供 Addressables 与 Customer；模块通过编辑器 `PMR_SlotLoaderConfiguration` 自动贡献选项与内嵌配置。选择并应用后等待编译生效；Customer 或模块适配器实现 `IPMR_SlotAssetLoader` 并在首次加载前注册到 `PMR_SlotAssets.SetCustomLoader`。Slot 的 `LoadAssetAsync<T>(key)` 自动持有返回的 lease，业务仍通过原有 Position 生命周期管理资源。完整扩展契约见 [Slot resource loaders](../../Editor/Build/README.md#slot-resource-loaders)。

- `OnDig()` 同步初始化本次占用；按需覆盖 `protected override Task OnLoadAsync(CancellationToken cancellationToken)` 定义加载。默认加载立即完成。Load 不自动挖坑，Dig 不自动加载。
- 同一次占用的并发/重复 Load 返回同一个 Task，不重复执行钩子。加载失败时清理本次 Slot 并使 Position 失效，原错误通过 Task 返回；再次加载需要重新挖坑。
- **Model 就绪与 Slot 加载完全独立。** `OnInitModel()` 保持同步，可以用 `_ = position.LoadAsync()` 发起加载；不增加 Model 异步初始化钩子，也不改变 `IsInitialized` 或 Framework Ready。Slot 加载、释放或失败均不改变 Model 就绪状态。需要结果的业务自行 await，并处理错误；主动忽略 Task 时也应自行安排错误处理。
- Slot 内可通过 `Own(lease)` 接管实现 `IDisposable` 的明确资源凭证。填坑后先调用 `OnFill`，再按登记逆序 Dispose 凭证；即使钩子或某个凭证释放失败也继续其他清理。业务无需持有或逐个释放凭证。这只是生命周期基础设施，不包含任何 AB 加载实现。
- 加载途中填坑，Position 立即失效、加载 Task 取消，并通知钩子的 CancellationToken。钩子实际退出后才执行清理，因此即使原生操作不能中断，迟到资源也仍可登记并在退出后归还。加载钩子不得启动未等待的后台工作；应保持 Unity 主线程上下文。
- `ReleaseCompletion` 可等待实际清理结束；未释放前它保持未完成，清理失败时 fault。同步清理错误也从 Release/Fill 抛出；延后清理的错误保留在 ReleaseCompletion 并记录日志。若钩子永不退出，框架无法强制终止它并完成清理。

## Model example

以下类型分别放入同名脚本，业务类型放在消费项目内。Model 和 System 仍按 PMR 原有规则注册，Slot 不注册。

```csharp
using System.Threading;
using System.Threading.Tasks;
using PMR;
using PMR_Model;

[SlotAlias("背包缓存")]
[SlotTag("玩家", "背包")]
public sealed class BackpackSlot : PMR_BaseSlot
{
    public int Capacity { get; set; }
    public int SelectedIndex { get; set; }

    protected override Task OnLoadAsync(CancellationToken cancellationToken)
    {
        Capacity = 20;
        return Task.CompletedTask;
    }

    // 两个值字段可直接复制为独立快照，供可撤销填坑使用。
    public override object CaptureUndoState() => (Capacity, SelectedIndex);
    public override void RestoreUndoState(object state)
    {
        var snapshot = ((int Capacity, int SelectedIndex))state;
        Capacity = snapshot.Capacity;
        SelectedIndex = snapshot.SelectedIndex;
    }
}

[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    [DigOnInit] private SlotPosition<BackpackSlot> backpack;
    public SlotPosition<BackpackSlot> Backpack => backpack;
    protected override void OnInitModel()
    {
        _ = backpack.LoadAsync(); // 按需发起；Model 就绪不等待它。
    }
}
```

业务 System 中按需等待与读取：

```csharp
var pos = GetLocalModel<PlayerModel>().Backpack;
await pos.LoadAsync();
int capacity = pos.GetSlot().Capacity;
pos.GetSlot().SelectedIndex = 1;

// 需要提前结束时；否则 Model 销毁自动清理。
pos.Release();
```

外部继续通过 `MainFrameWork.Call/Query` 或明确的 `ScenesFramework` 调度 System。面板允许提前填坑，需要允许缺失的业务路径应检查 Position 的有效性，或使用 `TryGetSlot(out BackpackSlot slot)`，并按自身流程重新挖坑。

## DigOnInit and AOT

保持 Unity 2022.3 / Unity 6 默认的 C# 9 兼容性，不提供需要 C# 11 的 `[DigOnInit<T>]` 泛型特性语法；将类型放在 `SlotPosition<T>`，或使用非泛型标签的 `typeof(T)` 参数。

内置 `Analyzers/PMR.RegistrationGenerator.dll` 为每个标记字段生成声明：使用 `typeof(声明字段的Model).GetField("字段名", 明确BindingFlags)` 保留私有字段元数据，并传入直接的 `model => model.DigSlot<BackpackSlot>()` 工厂。该工厂提供具体 Slot 构造及泛型 Position 的 AOT 引用；安装和注册重放只记录声明，不创建 Model/Slot/Position，不捕获活实例。私有字段无需把 Model 改成 partial。

IL2CPP Player 不执行反射发现、Activator 或 MakeGenericMethod 挖坑；Editor/Mono 保留反射兼容路径。Model（含外层类型）和 Slot 类型必须对当前程序集可访问，Model 不能是泛型声明，Slot 必须是具体类型并有 public 无参构造。泛型 Position 与显式类型必须一致。非法标记沿用 `PMRAOT001`，Editor/Mono 警告、IL2CPP Player 编译报错；IL2CPP 预检也检查仅含 DigOnInit 的程序集，包括抽象 Model 基类。预编译 DLL 需带生成声明，或由受保留的启动代码显式调用 `PMR_SlotInitialization.Register`，并承担对应字段与具体工厂的保留责任。保留 analyzer 及 RoslynAnalyzer `.meta`，消费方无需自行构建生成器。完整裁剪验证需使用原生 IL2CPP Player，不能以条件 C# 编译代替。

## Model Panel

`PMR_Framework > Debug > Model Panel` 展示 Model 元信息及其 Positions 对应的 Slot 列表，不再反射遍历或编辑 Model 字段。选中 Slot 后，才通过 `ReadData()` 每 0.5 秒读取数据；展开对象、列表、字典查看只读内容。未选中的 Slot 不读取数据。

名称和分组使用可选的 `[SlotAlias]` / `[SlotTag]`，身份使用 Position。列表和详情都有“填坑（释放）”按钮，经 BaseModel 正式 API 清理；失败显示错误并保留异常日志。面板填坑不创建 CLI Undo 记录。

## Editor Commands and Undo

在 Play Mode 使用已初始化的 Model：

```text
/DigSlot PlayerModel,BackpackSlot
/FillSlot PlayerModel,#123
/undo
```

将 `#123` 换成本次 DigSlot 输出的 Position ID。示例 Model 初始化时已有一个 BackpackSlot，再挖坑会创建第二个同类型占用，因此填坑使用 ID。只有一个同类型占用时，也可使用 `/FillSlot PlayerModel,BackpackSlot`。

参数也可空格分隔，支持 `<PlayerModel,BackpackSlot>` 和带引号的名称。Model 支持类型名、全名、Alias、完整运行时 ID；Global/Scene 重名时使用 `Namespace.PlayerModel@Global` 或 `Namespace.PlayerModel@Scene/key`。Slot 类型重名时使用全名，多个同类型占用填坑时使用 `#PositionId`。命令不创建或初始化 Model，不选择任意一个歧义目标。

- DigSlot Undo 只填掉本次创建的 Position。
- FillSlot 要求子类实现 `CaptureUndoState()`，在释放前取得独立、可恢复的数据；默认拒绝，避免把已释放引用当成快照。默认 `RestoreUndoState(state)` 调用 `ModifyData(state)`；属性式 Slot 通常同时覆盖 RestoreUndoState，显式恢复属性。包含列表/字典时快照和恢复都应复制集合。资源类型需记录重建描述，并在恢复时重新申请资源。快照只保存数据或重建描述，不拥有需要额外释放的资源。
- FillSlot Undo 恢复原逻辑占用和原 Position，保证 Model 字段无需重新绑定；底层实例可以不同。这是显式撤销的恢复行为，普通新挖坑不能复活旧句柄。恢复失败清理部分恢复的数据，原 Position 继续失效。
- 恢复占用有独立的加载状态及 ReleaseCompletion。旧加载的迟到结果不能使恢复后的占用变成 loaded，也不能完成恢复后占用的释放任务。
- 使用现有 Editor CLI 五条 Undo 历史，捕获精确 Model 实例、生命周期和 Position；Model 销毁、替换或重新初始化后拒绝旧 Undo，不跨 owner 回退。

不支持恢复的 Slot 仍可通过面板普通填坑；可撤销命令在改变数据前拒绝执行。
