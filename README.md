# PMR_Framework Wiki

## 架构总览

```mermaid
graph LR
    A[PMR_Framework<br/>框架入口] --> B[SystemMgr]
    A --> C[ModelMgr]
    A --> D[UIMgr]

    B --> E[ISystem]
    C --> F[IModel]

    U[用户 System] -.继承.-> P[PMR_BaseSystem]
    P -.实现.-> E
    V[用户 Model] -.继承.-> Q[PMR_BaseModel]
    Q -.实现.-> F
    P --> B
    Q --> C

    EV[PMR_Event<br/>事件通信] -.连接.-> U
    EV -.连接.-> V

    style A fill:#4a90d9,color:#fff
    style B fill:#d94a4a,color:#fff
    style C fill:#d94a4a,color:#fff
    style D fill:#d94a4a,color:#fff
    style EV fill:#e6a23c,color:#fff
```

## 游戏示例：点击收集金币

```mermaid
sequenceDiagram
    actor Player as 玩家
    participant GS as GameSystem
    participant GM as GameModel
    participant EV as GameEvent
    participant UI as UISystem

    Player->>GS: 点击金币按钮
    GS->>GM: model.Gold++
    GS->>EV: OnCoinGet.Invoke()
    EV->>UI: RefreshGold()
    UI->>GM: 读 model.Gold
    UI->>UI: goldText = "金币: 5"

    Note over GM: 满10金币触发升级
    GS->>EV: OnLevelUp.Invoke(level)
    EV->>UI: OnLevelUp(level)
    UI->>UI: levelText = "等级: 1"
```

```csharp
// 事件中心
public static class GameEvent
{
    public static readonly PMR_Event      OnCoinGet = new PMR_Event();
    public static readonly PMR_Event<int> OnLevelUp = new PMR_Event<int>();
}

// 数据
public class GameModel : PMR_BaseModel { public int Gold; }

// 逻辑
public class GameSystem : PMR_BaseSystem
{
    private GameModel model;
    protected override void OnInitSystem()
    {
        model = PMR_Framework.GetOrCreateModel<GameModel>();
    }
    public void OnClickCoin()
    {
        model.Gold++;
        GameEvent.OnCoinGet.Invoke();
        if (model.Gold % 10 == 0)
            GameEvent.OnLevelUp.Invoke(model.Gold / 10);
    }
}

// UI
public class UISystem : PMR_BaseSystem
{
    protected override void OnInitSystem()
    {
        GameEvent.OnCoinGet.Register(RefreshGold);
        GameEvent.OnLevelUp.Register(OnLevelUp);
    }
    void RefreshGold() { /* 刷新金币文字 */ }
    void OnLevelUp(int lv) { /* 刷新等级文字 */ }
}
```

---

## 模块说明

### PMR_Framework（框架入口）

MonoSingleton，挂场景根节点。负责读取 Setting 配置，创建 SystemMgr / ModelMgr，驱动 Update 循环。

| API | 说明 |
|-----|------|
| `PMR_Framework.GetSystem<T>()` | 获取 System |
| `PMR_Framework.GetOrCreateModel<T>()` | 获取或创建 Model |
| `PMR_Framework.Instance.Setting` | 访问当前配置 |
| `PMR_Framework.Instance.Shutdown()` | 手动关闭框架 |

创建方式：右键 `GameObject/PMR_Framework/创建框架入口`。

---

### PMR_BaseSystem（System 基类）

所有游戏逻辑模块的基类。继承 MonoBehaviour，挂场景 GameObject，Awake 时自动注册到 SystemMgr。

**生命周期**:

```mermaid
stateDiagram-v2
    [*] --> Awake: 场景加载
    Awake --> Register: 自动注册到SystemMgr
    Register --> Uninitialized: 等待首次GetSystem
    Uninitialized --> Initialized: InitSystem()
    Initialized --> Running: Update()/手动调用
    Running --> Disposed: DisposeSystem()
    Disposed --> [*]: OnDestroy
```

**关键 API**:

| API | 说明 |
|-----|------|
| `Priority` | Inspector 可调，越小越先 Init |
| `OnInitSystem()` | 重写做初始化逻辑 |
| `OnDisposeSystem()` | 重写做清理 |
| `Implement IUpdateSystem` | 获得每帧 OnSystemUpdate() 调用 |

---

### PMR_BaseModel（Model 基类）

纯 C# 数据类。构造函数中自动注册到 ModelMgr，内置 string-key 万用数据仓库。

```mermaid
stateDiagram-v2
    [*] --> New: new GameModel()
    New --> Register: 构造函数自动注册
    Register --> Initialized: InitModel()
    Initialized --> Active: 全局可访问
    Active --> Disposed: DisposeModel()
    Disposed --> [*]
```

**Data API**:

| API | 说明 |
|-----|------|
| `model.Set("key", value)` | 存任意类型数据 |
| `model.Get<int>("key")` | 取指定类型数据 |
| `model.TryGet("key", out val)` | 安全取值 |
| `model.Has("key")` | 是否存在 |
| `model.Remove("key")` | 删除 |

---

### PMR_Event（事件系统）

零 GC 事件，支持次数限制自动注销。声明为 static readonly 字段。

```mermaid
graph LR
    A[声明: static readonly PMR_Event E = new] --> B[Register: 订阅]
    B --> C[Invoke: 触发]
    C --> D{命中次数限制?}
    D -->|是| E[自动UnRegister]
    D -->|否| B
    E --> F[DebugAllActionName: 查看订阅情况]
```

| API | 说明 |
|-----|------|
| `Register(listener)` | 订阅 |
| `Register(listener, count)` | 订阅，触发 count 次后自动注销 |
| `UnRegister(listener)` | 取消订阅 |
| `Invoke()` / `Invoke(T)` | 触发 |
| `DebugAllActionName()` | 返回所有订阅者信息字符串 |
| `Clear()` | 清空全部订阅，计数器归零 |
| `SubscriberCount` | 当前订阅数 |
| `InvokeCount` | 历史触发次数 |

---

### PMR_SystemMgr（System 管理器）

管理所有 ISystem 实例，按 Priority 二分排序，子类型查询缓存。

| API | 说明 |
|-----|------|
| `RegisterSystem(system)` | 手动注册 |
| `UnRegisterSystem(system)` | 注销 |
| `GetSystem<T>()` | 按类型获取（首次触发懒 Init） |
| `TryGetSystem<T>(out sys)` | 安全获取 |
| `GetAllSystems()` | 返回全部 System 列表 |

---

### PMR_ModelMgr（Model 管理器）

管理所有 IModel 实例，按类型索引，子类型查询缓存精确失效。

| API | 说明 |
|-----|------|
| `GetModel<T>()` | 按类型获取已注册 Model |
| `GetOrCreateModel<T>()` | 获取或自动 new 并注册 |
| `UnRegisterModel<T>()` | 注销并 Dispose |

---

### PMR_UIMgr（UI 管理器）

System 类型，从 Inventory 读 PanelDatabase，管理面板的显示/隐藏/淡入淡出。

| API | 说明 |
|-----|------|
| `ShowPanel("id")` | 显示面板 |
| `HidePanel("id")` | 隐藏面板 |
| `ShowPanelWithFade("id", duration)` | 淡入显示 |
| `HidePanelWithFade("id", duration)` | 淡出隐藏 |
| `HideAllPanels()` | 隐藏全部面板 |
| `IsPanelVisible("id")` | 面板是否可见 |

---

### PMR_Setting / PMR_Inventory（配置）

```mermaid
graph LR
    S[PMR_Setting<br/>.asset] -->|enableModelMgr| MM[ModelMgr 开关]
    S -->|enableSystemMgr| SM[SystemMgr 开关]
    S -->|enableFrameworkEvents| FEC[框架事件开关]
    S -->|inventory| I[PMR_Inventory<br/>.asset]
    I -->|panelDatabase| PD[PMR_Panel<br/>面板数据库]
```

| 字段 | 类型 | 作用 |
|------|------|------|
| `enableModelMgr` | bool | 是否创建 ModelMgr |
| `enableSystemMgr` | bool | 是否创建 SystemMgr |
| `enableFrameworkEvents` | bool | System 注册/注销时是否广播事件 |
| `inventory` | PMR_Inventory | 资源仓库引用 |

---

## 编辑器工具

| 菜单路径 | 功能 |
|----------|------|
| `PMR_Framework/系统面板` | 运行中查看已注册 System、Priority、初始化状态、定位 GameObject |
| `PMR_Framework/事件统计面板` | 运行中查看各事件订阅数/触发次数，可开关统计、清零数据 |
| `PMR_Framework/UIPanel工具` | 浏览 PanelDatabase 中的所有面板条目、搜索过滤、折叠展开 |
