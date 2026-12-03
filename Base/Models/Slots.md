# Optional Model Slots

Slot 是面向中大型项目的可选数据与缓存生命周期能力。普通 Model 继续使用字段、属性和现有 Data API；同一 Model 可以混合使用。Slot 不需要类型注册，也不属于可安装模块。

## Ownership and API

- `BaseSlot` 定义固定数据形状的读取、修改和清理契约。推荐继承 `BaseSlot<TData>`，实现 `Read()`、`Modify(TData)` 和 `OnFill()`；需要每次占用初始化时覆盖 `OnDig()`。没有通用新增/删除字段 API；列表或字典内部操作由具体 Slot 定义。
- `SlotPosition` 是一次占用的非序列化句柄，只提供 `Id`、`SlotType`、`IsValid`，不暴露 Slot 实体或数据操作，也不持有 Model/Slot 实体引用。
- `PMR_BaseModel.DigSlot<TSlot>()` 在初始化钩子或已初始化阶段取得内部实例并保存 Position。具体 Model 只保存句柄，通过 `GetSlot<TSlot>(position)` 临时访问实例；`TryGetSlot<TSlot>` 对空、失效、类型不匹配和其他 Model 的句柄返回 false。严格 Get 拒绝这些情况。
- `Positions` 是只读的有效占用视图；`SlotCount` 和 `SlotRevision` 用于诊断。外部遍历过程中不要修改集合；批量操作先复制句柄。
- `FillSlot(position)` 先使句柄失效并解除持有，再调用 Slot 的清理。重复/空填坑返回 false，其他 Model 的句柄抛异常。成功清理的实例在同一 Model 内按具体类型复用；同时有效的 Positions 使用不同实体。普通新挖坑绝不复用旧句柄。
- `FillAllSlots()` 先使整个快照失效，再逐项清理；拒绝清理期间挖坑，继续其他项后汇总异常。释放失败的实例不复用、不自动重试。
- Model 释放先执行业务 `OnDisposeModel`，再统一填坑，即使业务钩子抛异常也完成 Slot 和 Data 清理。初始化失败沿同一路径回滚。Model 生命周期结束时释放内部复用池的引用。
- `ClearData()` 只清除传统 Data 字典，不填坑。API 沿用 Unity 主线程使用约定。不可持久化 Position，不可跨填坑缓存解析得到的 Slot 实体或借用的数据引用。

`Read()` 可以返回值数据或借用数据；业务层需要独立快照时自行复制。`OnFill()` 应归还资源、解除引用并重置数据；资源释放方法由具体 Slot 明确实现，框架不根据类型猜测 Dispose/Destroy/Addressables.Release。

## Model example

以下类型分别放入同名脚本，业务类型放在消费项目内。Model 和 System 仍按 PMR 原有规则注册，Slot 不注册。

```csharp
using PMR;
using PMR_Model;

public struct BackpackData
{
    public int Capacity;
    public int SelectedIndex;
}

[SlotAlias("背包缓存")]
[SlotTag("玩家", "背包")]
public sealed class BackpackSlot : BaseSlot<BackpackData>
{
    private BackpackData data;
    public override BackpackData Read() => data;
    public override void Modify(BackpackData next) => data = next;
    protected override void OnFill() => data = default;
    // 此例全是值字段，值复制就是独立快照。
    public override object CaptureUndoState() => data;
}

[RegisterModel(FrameworkType.Main)]
public sealed class PlayerModel : PMR_BaseModel
{
    private SlotPosition backpack;
    protected override void OnInitModel() => backpack = DigSlot<BackpackSlot>();
    public BackpackData Backpack
    {
        get => GetSlot<BackpackSlot>(backpack).Read();
        set => GetSlot<BackpackSlot>(backpack).Modify(value);
    }
    public bool HasBackpack => TryGetSlot<BackpackSlot>(backpack, out _);
}
```

System 通过 `GetLocalModel<PlayerModel>()` 读取数据、校验业务规则后修改；外部继续通过 `MainFrameWork.Call/Query` 或明确的 `ScenesFramework` 调度 System。面板允许提前填坑，因此缓存允许缺失的业务路径应检查 `HasBackpack`，并按自身流程重新挖坑。

## Model Panel

`PMR_Framework > Debug > Model Panel` 展示 Model 元信息及其 Positions 对应的 Slot 列表，不再反射遍历或编辑 Model 字段。选中 Slot 后，才通过 `ReadData()` 每 0.5 秒读取数据；展开对象、列表、字典查看只读内容。未选中的 Slot 不读取数据。

名称和分组使用可选的 `[SlotAlias]` / `[SlotTag]`，身份使用 Position。列表和详情都有“填坑（释放）”按钮，经 BaseModel 正式 API 清理；失败显示错误并保留异常日志。面板填坑不创建 CLI Undo 记录。

## Editor Commands and Undo

在 Play Mode 使用已初始化的 Model：

```text
/DigSlot PlayerModel,BackpackSlot
/FillSlot PlayerModel,BackpackSlot
/FillSlot PlayerModel,#123
/undo
```

参数也可空格分隔，支持 `<PlayerModel,BackpackSlot>` 和带引号的名称。Model 支持类型名、全名、Alias、完整运行时 ID；Global/Scene 重名时使用 `Namespace.PlayerModel@Global` 或 `Namespace.PlayerModel@Scene/key`。Slot 类型重名时使用全名，多个同类型占用填坑时使用 `#PositionId`。命令不创建或初始化 Model，不选择任意一个歧义目标。

- DigSlot Undo 只填掉本次创建的 Position。
- FillSlot 要求子类实现 `CaptureUndoState()`，在释放前取得独立、可恢复的数据；默认拒绝，避免把已释放引用当成快照。默认 `RestoreUndoState(state)` 调用 `ModifyData(state)`；包含列表/字典时快照和恢复都应复制集合。资源类型需记录重建描述，并在恢复时重新申请资源。快照只保存数据或重建描述，不拥有需要额外释放的资源。
- FillSlot Undo 恢复原逻辑占用和原 Position，保证 Model 字段无需重新绑定；底层实例可以不同。这是显式撤销的恢复行为，普通新挖坑不能复活旧句柄。恢复失败清理部分恢复的数据，原 Position 继续失效。
- 使用现有 Editor CLI 五条 Undo 历史，捕获精确 Model 实例、生命周期和 Position；Model 销毁、替换或重新初始化后拒绝旧 Undo，不跨 owner 回退。

不支持恢复的 Slot 仍可通过面板普通填坑；可撤销命令在改变数据前拒绝执行。
