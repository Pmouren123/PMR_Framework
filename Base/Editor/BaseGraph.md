# 模块图基础

这里只提供供业务模块继承的基础设施。`BaseGraphAsset` 和 `BaseGraphWindow<TGraph>` 都是抽象基类；基础层不注册窗口菜单、不提供默认窗口，也不创建 SO。业务模块定义自己的图 SO、编辑窗口和节点，再自行决定资源创建、菜单及打开方式。

编辑器基类位于 `Base/Editor`，命名空间为 `PMR.Editor`。本目录通过 `PMRFrameworkEditor.asmref` 编入已有的 `PMRFrameworkEditor`，只面向 Editor。运行时图数据、节点与驱动器位于 `Base/Graphs`，命名空间为 `PMR`，编入 `PMRFramework`。

`BaseDataWindow<T>` 提供数据窗口基类，`SearchRoot` 默认是 `Assets`。框架同目录保留 `ModuleWindow<T> : BaseDataWindow<T>` 和 `ModuleDataWindow<T> : ModuleWindow<T>` 两层兼容入口，命名空间均为 `PMR.Editor`。业务编辑器继续使用原类名，通过 `using PMR.Editor` 引用框架；需要限定搜索范围时在具体业务窗口重写 `SearchRoot`。

## 嵌入数据窗口右侧

`BaseGraphEditor<TGraph>` 是可复用的 `VisualElement`，同时提供画布、可拉伸节点 Inspector 和可选黑板。`BaseGraphWindow<TGraph>` 只作为独立窗口适配器，内部也使用同一组件。组件自身不弹窗口、不创建 SO，默认隐藏资源选择器，图资源由上层数据选择决定。

在业务数据窗口重写 `CreateItemEditorElement`，返回图组件即可嵌入右侧；返回 `null` 则继续使用原有 IMGUI Inspector。图资源可以是选中数据本身，也可以由该数据引用：

```csharp
protected override VisualElement CreateItemEditorElement(MyModuleConfig item)
{
    if (item.flowGraph == null) return null;
    var editor = new MyFlowGraphEditor(); // 派生自 BaseGraphEditor<MyFlowGraph>
    editor.OpenGraph(item.flowGraph);
    return editor;
}
```

`MyFlowGraphEditor` 按模块重写 `NodeTypes`、`CreateNodeView`、`DrawNodeInspector`、`CreateBlackboardView` 等扩展点。右侧视图按真实选中数据对象缓存；导航树刷新且对象未变时保留实例，切换到其他数据、清空选择或关闭窗口时自动移除并调用 `IDisposable.Dispose`。组件在挂载时订阅 Undo/播放模式事件，移除时取消订阅及运行时观察。`CaptureState` / `RestoreState` 可用于宿主保存画布、选择和黑板布局；独立图窗口在域重载前保存该状态。

搜索树窗口的 `DrawDetails(Rect)` 现在是受保护的虚方法。`BaseDataWindow` 用它把右侧组件放到准确的内容区域，左树与右侧工具栏继续使用原有逻辑，窗口尺寸和左侧分隔条变化会更新组件边界。

## 分层

```text
BaseGraphWindow<TGraph> 可视化编辑
    → BaseGraphAsset：Node / Port / Connect / 黑板默认值
    → 对应模块的 BaseGraphRuntime 驱动器
    → 对应 PMR System 管理驱动实例、调度与业务调用
    → 对应 PMR Model 更新和保存业务状态
```

图基础不规定遍历方式，不自动执行，不接入 Update。状态机、回合流程、故事树可各自实现驱动器。System 在自己的初始化与释放阶段管理驱动实例，在事件、回合、选择等业务入口调用它；只有确实需要逐帧执行的模块才接入 PMR 的更新接口。

## 上层提供 API

编辑器宿主通过 `IBaseGraphEditorHost` 向下提供图数据、节点类型、视图工厂、修改、选择和重建 API。`BaseGraphWindow<TGraph>` 实现该接口，派生窗口可重写 `NodeTypes`、`CreateNodeView`、`CreateBlackboardView`、`CreateGraphView`。GraphView 与黑板视图只消费宿主接口，不引用具体业务窗口；黑板派生类通过受保护的 `Host` 请求编辑。测试或其他编辑宿主也可以直接实现接口，无需创建窗口。

运行时可继承 `BaseGraphRuntime<THost>`，其中 `THost` 是业务模块定义的接口，由 System 或其适配器实现。驱动器通过受保护的 `Host` 请求上层能力，不自行定位 System、Model 或框架单例。基础层不定义具体业务方法，Model 的更新入口由模块提供的 API 决定。

`BaseGraphRuntime.Execute(object input)` 是主动调用入口。派生驱动器可以补充强类型、异步或协程 API。`NodeVisited` / `ReportNodeVisited` 用于可选调试高亮。通过窗口的 `BindRuntime` 观察指定实例，窗口不负责创建、推进或销毁它；关闭窗口或切换播放模式会解除观察。

黑板默认关闭：`BaseGraphAsset.EnableBlackboard` 默认为 `false`，编辑器不创建黑板面板，Runtime 的 `Blackboard` 为 `null`。不需要黑板的模块无需实现黑板类型。

需要黑板时，由模块显式提供三部分：

1. 派生图配置重写 `EnableBlackboard => true`；通过 `SerializeReference` 保存模块自己的 `BaseGraphProperty` 派生类型。变量通过 `ValueType` 和 `DefaultValue` 提供自己的类型与默认值，基础层不包含预设类型枚举或类型下拉框。
2. 派生 `BaseGraphBlackboard`，并将实例传给 `BaseGraphRuntime(graph, blackboard)`。两个实例的字典相互独立，`Get<T>` / `Set<T>` 检查声明的类型。可变对象的默认值由变量类型重写 `CreateRuntimeValue` 创建独立副本。`ResetBlackboard` 重置当前实现，不创建内置替代品。
3. 派生 `BaseGraphBlackboardView`，在专用窗口重写 `CreateBlackboardView` 返回它。变量添加、类型选择、行内容和编辑行为由模块自己实现；可以调用窗口受保护的 `EditGraph` 记录 Undo 并标脏。基础视图只提供移动、缩放和滚动能力。启用黑板却未提供实现会明确报错。

黑板是参数及执行上下文，业务权威状态仍归对应 Model。运行过程中不把黑板值写回配置资源。

## 节点与独立端口

| 类型 | 输入端口 | 输出端口 | 增删接口 |
| --- | --- | --- | --- |
| `BaseGraphNode` | 1 | 1 | 抽象数据基类 |
| `BaseGraphStartNode` | 0 | 1 | 抽象开始节点基类，固定端口 |
| `BaseGraphEndNode` | 1 | 0 | 抽象结束节点基类，固定端口 |
| `BaseGraphManyToManyNode` | 默认 1，可增删 | 默认 1，可增删 | 抽象通用节点基类，实现 `IBaseGraphMultiInputNode` 和 `IBaseGraphMultiOutputNode` |

以上类型仅供业务节点继承，不可直接实例化。右键创建菜单只列出可序列化、非抽象且具有公共无参构造函数的业务派生节点，不提供基础节点实例。

通用节点由独立输入、输出端口组合，两侧至少各保留一个。每个 `BaseGraphPort` 有稳定 `id` 和可编辑 `label`。每个方向的端口允许多少条连线由两个可重写的 bool 控制，无需专门的一对多、多对一节点或端口类：

| `AllowMultipleInputs` | `AllowMultipleOutputs` | 端口连接方式 |
| --- | --- | --- |
| `true` | `true` | 多对多（默认） |
| `false` | `true` | 一对多 |
| `true` | `false` | 多对一 |
| `false` | `false` | 一对一 |

```csharp
using PMR;

[System.Serializable]
public class StoryChoiceNode : BaseGraphManyToManyNode
{
    public override bool AllowMultipleInputs => false;
    public override bool AllowMultipleOutputs => true;
    public string prompt;

    public StoryChoiceNode()
    {
        // Rules are supplied by code; the authoring Inspector only exposes port names.
        Outputs[0].maxConnections = 2;
        Inputs[0].connectable = true;
    }
}
```

这两个 bool 定义端口的默认连接容量。端口 Inspector 只暴露名称；连接规则由派生类代码通过公开接口配置，`connectable` 和 `maxConnections` 不在 Inspector 显示。通过 `EditPorts` 禁用端口或减少上限时，按连接列表顺序保留最早的连线、移除其余连线；编辑器调用者记录 Undo 后，设置与连线可一起恢复。

代码中 `BaseGraphPort.connectable` 控制能否连线；`maxConnections` 为 `-1` 时继承节点 bool、`0` 时不限、正整数时覆盖为该端口的最多连线数。`GetConnectionLimit` 提供有效上限，`CanAddConnect` 在创建新连接前检查剩余容量；`Validate` 检查已有配置。GraphView 的候选端口和实际创建路径执行相同的数量限制。独立端口数量与同一个端口可连接多少条边分别处理。

节点上的 `+ 输入端口` / `+ 输出端口` 增加独立端口，端口旁的 `−` 删除该端口。代码对应 `AddInputPort` / `RemoveInputPort`、`AddOutputPort` / `RemoveOutputPort`。修改资源时使用 `graph.EditPorts(nodeId, change)`，它会清理被删端口上的连接；编辑器外部调用者负责记录 Undo、标脏和保存。`BaseGraphView.EditNodePorts` 已封装编辑器的这条路径。

连接用源节点 ID、源输出端口 ID、目标节点 ID、目标输入端口 ID 保存。重命名端口不会改 ID，不会断线。删除端口、节点或连接支持 Undo/Redo。循环、自连接和多父节点默认不被全局禁止，树或具体业务需要的限制由派生图的 `CanConnect` / `Validate` 实现。

## Inspector 与窗口布局

选择节点在独立 Inspector 中编辑该节点的序列化字段及端口名称；选择连接显示对应连接的配置。拖动画布与 Inspector 间的分隔条可左右调整宽度，Inspector 可独立滚动。启用且提供实现的黑板可移动、滚动，并通过边缘与角点缩放。窗口保存分隔条及黑板布局，图中只保存节点位置。

`BaseGraphWindow<TGraph>.DrawNodeInspector` / `DrawConnectInspector` 提供整体绘制扩展点；默认节点绘制支持 Unity 的 `CustomPropertyDrawer`。`CreateNodeView` 可定制图上节点外观，`NodeTypes` 可限制模块可创建的类型。

Node 和 Connect 都通过 `SerializeReference` 持久化。业务节点应标记 `[Serializable]`，继承合适的端口拓扑基类，添加自己的字段；连接可派生 `BaseGraphConnect`，由图重写 `CreateConnect` 创建带条件或选项的连接。类型应放在永久脚本中，保留命名空间与程序集身份。

新模块的图配置及 Runtime 放所属模块的运行时代码目录，专用窗口及 PropertyDrawer 放该模块的 Editor 目录。框架的共享编辑器基础及兼容入口都放在 `Base/Editor`，运行时图基础放在 `Base/Graphs`。游戏目录只保留具体业务实现。
