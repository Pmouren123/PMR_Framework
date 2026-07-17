# PMR_Framework Wiki

## 架构总览

```mermaid
graph TB
    A[PMR_Framework<br/>框架入口] --> B[Setting<br/>全局配置]
    A --> C[SystemMgr]
    A --> D[ModelMgr]

    B -->|inventory| I[Inventory<br/>资源清单]
    I -->|panelDatabase| PD[Panel Database]
    I -->|audioConfig| AC[Audio Config]

    C --> E[PMR_BaseSystem]
    D --> F[PMR_BaseModel]

    E --> G[UIMgr]
    E --> H[AudioMgr]
    E --> J[LocalNetMgr]
    E --> K[NetMgr]

    EV[PMR_Event<br/>事件通信] -.-> E
    EV -.-> F

    style A fill:#4a90d9,color:#fff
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

MonoSingleton，挂场景根节点。读取 Setting 配置，创建 SystemMgr / ModelMgr，驱动 Update 循环。

| API | 说明 |
|-----|------|
| `PMR_Framework.GetSystem<T>()` | 获取 System |
| `PMR_Framework.GetOrCreateModel<T>()` | 获取或创建 Model |
| `PMR_Framework.GetModel<T>()` | 获取已注册 Model |
| `PMR_Framework.TryGetModel<T>(out m)` | 安全获取 Model |
| `PMR_Framework.Instance.Setting` | 访问当前配置 |
| `PMR_Framework.Instance.Shutdown()` | 手动关闭框架 |

创建方式：右键 `GameObject/PMR_Framework/创建框架入口`。

---

### PMR_BaseSystem（System 基类）

所有游戏逻辑模块的基类。继承 MonoBehaviour，Awake 时自动注册到 SystemMgr。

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

| API | 说明 |
|-----|------|
| `model.Set("key", value)` | 存任意类型数据 |
| `model.Get<int>("key")` | 取指定类型数据 |
| `model.TryGet("key", out val)` | 安全取值 |
| `model.Has("key")` | 是否存在 |
| `model.Remove("key")` | 删除 |

---

### PMR_Event（事件系统）

零 GC 事件，支持次数限制自动注销。

```mermaid
graph LR
    A[声明: static readonly PMR_Event E = new] --> B[Register: 订阅]
    B --> C[Invoke: 触发]
    C --> D{命中次数限制?}
    D -->|是| E[自动UnRegister]
    D -->|否| B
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

### PMR_UIMgr（UI 管理器）

System 类型。从 Inventory 读 Panel Database，管理面板显示/隐藏/淡入淡出，自动创建 Canvas。

| API | 说明 |
|-----|------|
| `ShowPanel("id")` | 显示面板 |
| `HidePanel("id")` | 隐藏面板 |
| `ShowPanelWithFade("id", duration)` | 淡入显示 |
| `HidePanelWithFade("id", duration)` | 淡出隐藏 |
| `HideAllPanels()` | 隐藏全部面板 |
| `IsPanelVisible("id")` | 面板是否可见 |

---

### PMR_AudioMgr（音频管理器）

System 类型，实现 IUpdateSystem。从 Inventory 获取 AudioConfig SO。SFX 通过 ComponentPool 回收，BGM 独立 AudioSource。支持音量控制、静音、淡入淡出切换。

| API | 说明 |
|-----|------|
| `PlaySFX("clipId")` | 按 ID 播放 2D 音效 |
| `PlaySFX(AudioClip clip)` | 直接播放 2D 音效 |
| `PlaySFXAt("clipId", pos)` | 指定位置播放 3D 音效 |
| `PlayBGM("clipId")` | 播放背景音乐 |
| `PlayBGM(AudioClip clip)` | 直接播放 BGM |
| `CrossFadeBGM("clipId", duration)` | 淡出旧 BGM + 淡入新 BGM |
| `StopBGM(fadeDuration)` | 停止 BGM（支持淡出） |
| `PauseBGM()` / `ResumeBGM()` | 暂停 / 恢复 |
| `MasterVolume` / `SFXVolume` / `BGMVolume` | 音量属性 (0~1) |
| `MuteAll` / `MuteSFX` / `MuteBGM` | 静音开关 |

---

### PMR_LocalNetMgr（局域网联机）

System 类型，实现 IUpdateSystem。支持 Host/Client 模式，通过 Setting 的 `transportMode` 切换 TCP/UDP 传输。内置心跳检测、握手分配 ClientId、断线检测。

**类型化消息 API**:

| API | 说明 |
|-----|------|
| `RegisterMsg<T>()` | 自动注册消息类型并分配 ID |
| `On<T>(handler)` | 订阅类型化消息 |
| `Off<T>(handler)` | 取消订阅 |
| `Send<T>(msg)` | Client 向 Host 发送 |
| `SendTo<T>(clientId, msg)` | Host 向指定客户端发送 |
| `Broadcast<T>(msg)` | Host 广播所有客户端 |

**连接 API**:

| API | 说明 |
|-----|------|
| `StartHost(port)` | 启动 Host |
| `Connect(ip, port)` | 连接 Host |
| `Disconnect()` | 断开连接 |
| `OnClientConnected` / `OnClientDisconnected` | 客户端连接/断开事件 |
| `OnLocalClientIdAssigned` | ClientId 分配回调 |
| `LocalClientId` | 当前 ClientId |

---

### PMR_NetworkSync（网络同步）

System 类型。管理 NetMonoBehaviour 对象的网络同步。Host 端收集所有同步对象的 SyncVar 变化并广播，Client 端接收并应用。

**组件**:

| 类 | 说明 |
|----|------|
| `PMR_NetworkIdentity` | 网络对象身份，分配全局 NetId |
| `PMR_NetMonoBehaviour` | 网络行为基类，提供 Local_Update/Remote_Update |
| `PMR_NetAnimator` | 动画同步组件 |
| `PMR_SyncVar<T>` | 自动同步的字段 |
| `PMR_SyncList<T>` | 同步列表（增删改） |
| `PMR_SyncDict<TKey, TValue>` | 同步字典 |

**RPC**:

| 特性 | 说明 |
|------|------|
| `[ServerRpc]` | Client 调用，Host 执行 |
| `[ClientRpc]` | Host 调用，所有 Client 执行 |
| `[TargetRpc]` | Host 调用，指定 Client 执行 |

---

### PMR_LanDiscovery（局域网发现）

UDP 广播局域网发现，Host 响应 Discovery 请求，Client 可以扫描局域网内的 Host。

| API | 说明 |
|-----|------|
| `StartDiscovery(port)` | 启动广播 |
| `ScanForHosts(timeoutSeconds)` | 扫描局域网 Host |
| `OnHostDiscovered` | 发现 Host 的事件回调 |

---

### PMR_NetMgr（服务器联网）

System 类型。封装 HTTP 请求（仿 Axios API）和 WebSocket 客户端，通过 Setting 的 `enableServerNet` 开关控制。

| API | 说明 |
|-----|------|
| `Http.Get(url)` | GET 请求 |
| `Http.Post(url)` | POST 请求 |
| `Http.Put(url)` | PUT 请求 |
| `Http.Delete(url)` | DELETE 请求 |
| `SetBody(json, type)` | 设置请求体（支持 Json/二进制） |
| `OnResponse` / `OnError` | 响应回调 |
| `WebSocket.Connect(url)` | WebSocket 连接 |
| `WebSocket.Send(data)` | 发送消息 |
| `WebSocket.OnMessage` | 接收消息回调 |

---

## 基础设施

### PMR_ObjectPool / PMR_GameObjectPool / PMR_ComponentPool（对象池）

| 池类型 | 用途 |
|--------|------|
| `PMR_ObjectPool<T>` (where T : class, new()) | 纯 C# 对象池 |
| `PMR_GameObjectPool` | GameObject 池 |
| `PMR_ComponentPool<T>` (where T : Component) | Component 池，自动管理 GameObject |

---

### PMR_BinarySerializer（二进制序列化）

基于 Expression Tree 的零反射序列化器，支持 int、float、string、Vector3、Quaternion 等基础类型和自定义类型。

| API | 说明 |
|-----|------|
| `PMR_BinaryWriter.Get()` | 获取二进制写入器（池化） |
| `PMR_BinaryWriter.Return(writer)` | 归还写入器 |
| `PMR_NetSerializer.Write(obj, writer)` | 序列化对象 |
| `PMR_NetSerializer.Read(type, reader)` | 反序列化对象 |

---

### Transport 层（网络传输）

| 类型 | 说明 |
|------|------|
| `ITransport` | 传输接口 |
| `TcpTransport` | TCP 传输实现 |
| `UdpTransport` | UDP 传输实现（含可靠层：SRTT/RTO、分片、重传、ACK） |

---

### PMR_ColorDebug（彩色日志）

Utilities 层。使用 Unity Color 定义颜色，`[Conditional]` 确保非 Editor/Dev Build 零开销。

| API | 说明 |
|-----|------|
| `Log(msg)` | 普通日志 |
| `Log(msg, color)` | 自定义颜色日志 |
| `Info(msg)` | 青色信息 |
| `Success(msg)` | 绿色成功 |
| `Warning(msg)` | 黄色警告 |
| `Error(msg)` | 红色错误 |
| `Fatal(msg)` | 红底白字严重错误 |
| `Highlight(msg)` | 橙色加粗高亮 |
| `Net(msg)` | 紫色网络日志 |
| `UI(msg)` | 蓝色 UI 日志 |
| `Audio(msg)` | 粉色音频日志 |

---

### PMR_AopLogger（AOP 切面追踪）

Utilities 层。搭配 `[LogCall]` / `[ProfileCall]` 标记使用，`[Conditional]` 零开销剥离。

| API | 说明 |
|-----|------|
| `TraceEntry(args)` | 方法入口日志 |
| `TraceExit(returnValue)` | 方法出口日志 |
| `TraceException(ex)` | 异常日志 |
| `TraceProfileStart()` | 开始性能计时 |
| `TraceProfileEnd()` | 结束计时并输出毫秒 |

```csharp
[LogCall]
public class MySystem
{
    public string DoWork(int id)
    {
        PMR_AopLogger.TraceEntry(args: new object[] { id });
        var result = $"Result_{id}";
        PMR_AopLogger.TraceExit(returnValue: result);
        return result;
    }
}
```
输出：[PMR] MySystem.DoWork(id=5) [Entry] -> Result_5 [Exit]

---

## PMR_Setting / PMR_Inventory（配置）

```mermaid
graph LR
    S[PMR_Setting<br/>.asset] -->|enableModelMgr| MM[ModelMgr 开关]
    S -->|enableSystemMgr| SM[SystemMgr 开关]
    S -->|enableFrameworkEvents| FEC[框架事件开关]
    S -->|enableServerNet| SNET[服务器联网开关]
    S -->|enableLocalNet| LNET[局域网联机开关]
    S -->|transportMode| TM[TCP / UDP]
    S -->|enableAudio| AUD[音频模块开关]
    S -->|inventory| I[PMR_Inventory<br/>.asset]
    I -->|panelDatabase| PD[PMR_Panel<br/>面板数据库]
    I -->|audioConfig| AC[PMR_AudioConfig<br/>音频配置]
```

| 字段 | 类型 | 作用 |
|------|------|------|
| `enableModelMgr` | bool | 是否创建 ModelMgr |
| `enableSystemMgr` | bool | 是否创建 SystemMgr |
| `enableFrameworkEvents` | bool | System 注册/注销时广播事件 |
| `enableServerNet` | bool | 启用 HTTP/WebSocket 模块 |
| `enableLocalNet` | bool | 启用局域网 Host/Client 模块 |
| `transportMode` | TransportMode | 传输协议 (Tcp/Udp) |
| `enableAudio` | bool | 启用音频模块 |
| `inventory` | PMR_Inventory | 资源仓库引用 |

---

## 编辑器面板

| 菜单路径 | 功能 |
|----------|------|
| `PMR_Framework/系统面板` | 运行中查看已注册 System、Priority、初始化状态、定位 GameObject |
| `PMR_Framework/事件统计面板` | 运行中查看各事件订阅数/触发次数，可开关统计、清零数据 |
| `PMR_Framework/全局设置面板` | 折叠分组编辑 Setting SO 全部配置项 |
| `PMR_Framework/UI配置面板` | 浏览编辑 PMR_Panel SO 中的所有面板条目、搜索过滤 |
| `PMR_Framework/音频配置面板` | SFX / BGM 左右分栏浏览编辑音频配置条目、搜索过滤 |

**Asset 创建**:

| 菜单路径 | 类型 |
|----------|------|
| `Assets/Create/PMR_Framework/Setting` | PMR_Setting |
| `Assets/Create/PMR_Framework/Inventory` | PMR_Inventory |
| `Assets/Create/PMR_Framework/Audio Config` | PMR_AudioConfig |
| `Assets/Create/PMR_Framework/Panel Database` | PMR_Panel |

---

## 程序集结构

| 程序集 | 路径 | 依赖 |
|--------|------|------|
| PMRFramework | `/` | - |
| PMRFrameworkEditor | `/Editor` | PMRFramework |
| PMRAudio | `/Tools/PMR_Audio/Runtime` | PMRFramework |
| PMRLocalNet | `/Tools/PMR_LocalNet/Runtime` | PMRFramework |
| PMRNet | `/Tools/PMR_Net/Runtime` | PMRFramework |
| PMRUI | `/Tools/PMR_UI/Runtime` | PMRFramework |
| PMRUIEditor | `/Tools/PMR_UI/Editor` | PMRFramework, PMRUI |

---

## 快速入手

1. 右键 `GameObject/PMR_Framework/创建框架入口`
2. 在 Inspector 拖入 `Configs/PMR_Setting.asset`（已自动创建）
3. 创建自己的 System:

```csharp
public class MyGameSystem : PMR_BaseSystem
{
    protected override void OnInitSystem()
    {
        var model = PMR_Framework.GetOrCreateModel<MyGameModel>();
        model.Set("score", 0);
    }
}
```

4. 在任何地方获取 System:

```csharp
var sys = PMR_Framework.GetSystem<MyGameSystem>();
```

5. 事件通信:

```csharp
public static class MyEvents
{
    public static readonly PMR_Event<int> OnScoreChanged = new();
}

// 订阅
MyEvents.OnScoreChanged.Register(score => { /* refresh UI */ });

// 触发
MyEvents.OnScoreChanged.Invoke(newScore);
```
