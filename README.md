# PMR Framework

PMR Framework 是面向 Unity 的核心运行时框架。核心只负责 `Model`、`System`、`Event`、服务容器、场景生命周期和基础序列化工具。

运行时代码位于 `PMRFramework` 程序集，编辑器代码位于独立的 `PMRFrameworkEditor` 程序集。本文只描述核心框架，不描述任何外部功能包或扩展目录。

## 入口

框架只有两个入口组件：

| 组件 | 用途 |
| --- | --- |
| `MainFrameWork` | 应用级持久化入口。创建服务、Model/System 管理器，应用显式注册，并转发 Unity 生命周期。 |
| `ScenesFramework` | 场景级入口。收集当前 Scene 的 System，按 Scene 作用域注册，并在退出时释放其 System 和 Model。 |

在启动场景中通过 `GameObject/PMR_Framework/MainFrameWork` 创建一个 `MainFrameWork`。需要场景所有权时，在对应场景通过 `GameObject/PMR_Framework/ScenesFramework` 创建一个 `ScenesFramework`。

`MainFrameWork` 是唯一的全局入口。它必须显式放置，不会因为访问静态 API 而隐式创建 GameObject。每个 `ScenesFramework` 只管理所在 Scene；多个 Additive Scene 可以同时进入，`ScenesFramework.Current` 仅表示最近进入的便利引用，不是所有权限制。

## 生命周期

`MainFrameWork.Awake` 建立单例、调用 `DontDestroyOnLoad`、订阅 Scene 事件并初始化核心管理器。

初始化顺序如下：

1. 创建服务容器、Model 管理器和 System 管理器。
2. 应用 `PMR_RuntimeRegistry` 中的服务、注入器和 System 绑定。
3. 创建缺失的 Global System，按 Priority 注入并同步初始化。
4. 按顺序执行 `IAsyncInitSystem`。
5. 将 `Update`、`LateUpdate` 和 `FixedUpdate` 转发给对应接口。
6. `Shutdown` 反向释放 System，随后清理 Model 和服务。

`MainFrameWork.IsInitialized` 表示同步管理器已经建立，不表示异步初始化完成。需要完整就绪状态时，观察 `PMR_SystemMgr.IsAsyncInitializing` 和 `AsyncInitProgress`，或建立项目自己的完成屏障。

## 注册

业务代码在 `MainFrameWork` 初始化前，通过一个较早执行的 Bootstrap 组件完成显式注册。`MainFrameWork` 使用较晚的执行顺序，确保这些注册和场景 System 的 `Awake` 已完成：

```csharp
using PMR;
using UnityEngine;

public sealed class GameRegistration : MonoBehaviour
{
    private void Awake()
    {
        PMR_RuntimeRegistry.RegisterSystem<EconomySystem>();
        PMR_RuntimeRegistry.RegisterModelFactory<PlayerModel>(() => new PlayerModel());
        // RegisterService / RegisterInjector / RegisterSystemBinding are available for dependencies.
    }
}
```

可用方法按职责命名：

| 方法 | 用途 |
| --- | --- |
| `System<T>` | 注册 Global 或 Scene System，以及可选 Priority。 |
| `Service<T>` | 注册服务工厂、生命周期和作用域。 |
| `Inject<T>` | 注册类型安全的依赖注入器。 |
| `Bind<T>` | 注册 System 与服务容器之间的绑定。 |
| `Model<T>` | 注册 Model 工厂和可选状态复制器。 |
| `Flow<T>` | 注册流程元数据。 |

`PMR_RuntimeRegistry` 提供运行时注册存储和 API，业务代码直接使用它。

## System

`PMR_BaseSystem` 是带 Unity 生命周期的行为组件，实现 `ISystem`。

- `Awake` 自动注册；重复注册会被管理器忽略。
- `Priority` 越小越先更新；相同 Priority 保持注册顺序。
- `IUpdateSystem`、`ILateUpdateSystem` 和 `IFixedUpdateSystem` 接入统一 Tick。
- `IAsyncInitSystem` 按 Priority 顺序串行初始化。
- System 应在 `OnDisposeSystem` 中释放事件、回调和非 Unity 资源。

通过全局入口获取 Global System：

```csharp
MainFrameWork.TryGetSystem(out EconomySystem economy);
EconomySystem system = MainFrameWork.GetSystem<EconomySystem>();
```

通过 `ScenesFramework` 获取 Scene System：

```csharp
ScenesFramework scenes = ScenesFramework.Current;
RoundSystem round = scenes.GetSystem<RoundSystem>();
```

## Model

`PMR_BaseModel` 是纯 C# 状态对象。Model 不持有 Scene 对象，也不自行注册或销毁。

- `MainFrameWork.CreateModel<T>()` 创建 Global Model；`GetModel/TryGetModel/HasModel` 只查询。
- `ScenesFramework.CreateModel<T>()` 创建当前 Scene Model；`GetModel/TryGetModel/HasModel` 只查询，已存在时不会返回旧实例。
- `DestroyModel<T>()` 主动销毁指定所有者的 Model；Scene 退出和框架关闭也会自动清理。
- 同一类型的 Global Model 与 Scene Model 彼此隔离。
- `Save` 和 `Load` 依赖已注册的持久化服务。

## Event

使用小型静态事件中心通知状态变化，持久状态仍放在 Model 中：

```csharp
public static class GameEvents
{
    public static readonly PMR_Event<int> GoldChanged = new PMR_Event<int>();
}

GameEvents.GoldChanged.Register(OnGoldChanged);
GameEvents.GoldChanged.Register(ShowTutorialOnce, 1);
GameEvents.GoldChanged.UnRegister(OnGoldChanged);
```

事件监听器使用调用快照；单个监听器抛出异常不会阻断其他监听器。非 Unity 对象订阅者必须在自己的生命周期结束时显式取消订阅。

## 基础工具

核心程序集还提供可复用的对象池、LRU 缓存、插值器、二进制读写器、可序列化字典和元组等基础工具。它们不参与框架入口初始化，按需在项目代码中使用。

## 编辑器工具

核心编辑器程序集提供：

- `PMR_Framework/Debug/系统面板`：查看 System 类型、状态、Priority 和作用域。
- `PMR_Framework/Debug/事件统计`：查看事件订阅者、剩余触发次数和统计数据。
- `PMR_InspectorGUI`：复用 Inspector Tab、分级栏和面包屑控件。
- `PMR_SearchTreeEditorWindow<T>`：构建左树右详情的可搜索编辑器窗口。

## 约束

- Player runtime 不通过反射发现 System、服务、注入器或 Model 工厂；全部使用显式注册。
- Model 保存状态，System 持有行为和 Unity 对象，Event 只负责通知。
- 需要框架排序时实现 PMR 更新接口，不要另写普通 Unity `Update`。
- Scene System 使用 `InitSystem(false)`，不要把场景根对象搬入 `DontDestroyOnLoad`。
- 修改生命周期、持久化或序列化契约后，至少验证初始化、查询、场景切换、重复注册和反向释放路径。

## AI Skill

处理本框架任务时先读取 [Skill Bus](Skills/skill-bus/SKILL.md)，由它选择最小的领域 Skill。核心生命周期和注册规则见 [pmr-framework Skill](Skills/pmr-framework/SKILL.md)。

## License

见 [LICENSE](LICENSE)。
