# PMR_Framework Wiki

## 架构总览

```mermaid
graph TB
    subgraph Runtime["运行时"]
        A[PMR_Framework<br/>MonoSingleton 入口]
    end

    subgraph Config["配置 (ScriptableObject)"]
        B[PMR_Setting]
        I[PMR_Inventory 资源清单]
    end

    subgraph Core["内核"]
        C[PMR_SystemMgr<br/>优先级排序 / 异步初始化]
        D[PMR_ModelMgr<br/>自动注册 / 类型索引]
    end

    subgraph Systems["内置 System (按需自动创建)"]
        UIMgr[PMR_UIKitMgr<br/>三层 Canvas + 面板栈 + 对象池]
        Audio[PMR_AudioMgr<br/>SFX 池 + BGM 管理]
        LocalNet[PMR_LocalNetMgr<br/>Host/Client + TCP/UDP]
        NetSync[PMR_NetworkSync<br/>对象同步 + SyncVar + RPC + Interest]
        Net[PMR_NetMgr<br/>HTTP + WebSocket]
        Storage[PMR_StorageMgr<br/>JSON / Binary / PlayerPrefs]
    end

    subgraph Infrastructure["基础设施"]
        EV[PMR_Event<br/>零GC + 异常保护]
        Pool[PMR_ObjectPool<br/>PMR_GameObjectPool]
        Interp[PMR_Interpolator<br/>Linear / Spring 插值]
        BinSer[PMR_BinarySerializer<br/>Expression Tree 零反射]
    end

    A -->|读取| B
    A --> C
    A --> D
    B --> I
    I --> PanelDB[PMR_Panel Panel Database]
    I --> AudioCFG[PMR_AudioConfig]

    C -.->|AutoCreate| UIMgr
    C -.->|AutoCreate| Audio
    C -.->|AutoCreate| LocalNet
    C -.->|AutoCreate| NetSync
    C -.->|AutoCreate| Net
    C -.->|AutoCreate| Storage

    EV -.-> C
    EV -.-> D

    style A fill:#4a90d9,color:#fff
    style C fill:#d94a4a,color:#fff
    style D fill:#d94a4a,color:#fff
    style Storage fill:#67c23a,color:#fff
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

    Note over GM: 存档
    GS->>GM: model.Save()
    GM->>Storage: Save("GameModel", this)

    Note over GM: 满10金币触发升级
    GS->>EV: OnLevelUp.Invoke(level)
    EV->>UI: OnLevelUp(level)
    UI->>UI: levelText = "等级: 1"
```

### 代码

```csharp
// 事件中心
public static class GameEvent
{
    public static readonly PMR_Event      OnCoinGet = new();
    public static readonly PMR_Event<int> OnLevelUp = new();
}

// 数据 (构造自动注册, 内建 Save/Load)
[System.Serializable]
public class GameModel : PMR_BaseModel
{
    public int Gold;
    public int Level;
}

// 逻辑
public class GameSystem : PMR_BaseSystem
{
    private GameModel model;

    protected override void OnInitSystem()
    {
        model = PMR_Framework.GetOrCreateModel<GameModel>();
        model.Load();  // 读档
    }

    public void OnClickCoin()
    {
        model.Gold++;
        GameEvent.OnCoinGet.Invoke();

        if (model.Gold % 10 == 0)
        {
            model.Level++;
            GameEvent.OnLevelUp.Invoke(model.Level);
        }
        model.Save();  // 存档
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

MonoSingleton, 挂场景根节点。读取 `PMR_Setting` 配置, 初始化 `SystemMgr` / `ModelMgr`, 驱动 Update / LateUpdate / FixedUpdate, 按配置自动创建内置 System, 启动异步初始化, 管理场景生命周期。

> 在 Setting 中启用对应模块后, 框架自动 `AddComponent<T>()` + `InitSystem()`, 无需手动拖入场景。

| API                                    | 说明                          |
| -------------------------------------- | ----------------------------- |
| `PMR_Framework.GetSystem<T>()`         | 获取 System (找不到返回 null) |
| `PMR_Framework.TryGetSystem<T>(out s)` | 安全获取 System               |
| `PMR_Framework.GetModel<T>()`          | 获取已注册 Model              |
| `PMR_Framework.TryGetModel<T>(out m)`  | 安全获取 Model                |
| `PMR_Framework.GetOrCreateModel<T>()`  | 获取或创建 Model              |
| `PMR_ModelMgr.Instance`                | 直接访问 ModelMgr             |
| `Instance.Setting`                     | 访问当前 PMR_Setting          |
| `LoadScene("name")`                    | 同步加载场景 (触发场景事件)   |
| `LoadSceneAsync("name")`               | 异步加载场景                  |
| `UnloadScene("name")`                  | 卸载场景                      |
| `Shutdown()`                           | 关闭框架, 释放所有资源        |

**场景生命周期事件**:

| 事件                  | 说明         |
| --------------------- | ------------ |
| `OnBeforeSceneLoad`   | 场景加载前   |
| `OnAfterSceneLoad`    | 场景加载完成 |
| `OnBeforeSceneUnload` | 场景卸载前   |
| `OnAfterSceneUnload`  | 场景卸载后   |

**创建入口**: 右键 `GameObject/PMR_Framework/创建框架入口`

---

### PMR_BaseSystem（System 基类）

所有游戏逻辑模块的基类。继承 `MonoBehaviour`, `Awake` 时自动注册到 `PMR_SystemMgr`, 按 `Priority` 排序。

| API / 接口           | 说明                          |
| -------------------- | ----------------------------- |
| `Priority`           | Inspector 可调, 越小越先 Init |
| `OnInitSystem()`     | 同步初始化 (重写)             |
| `OnDisposeSystem()`  | 清理资源 (重写)               |
| `IUpdateSystem`      | 获得 `OnSystemUpdate()`       |
| `ILateUpdateSystem`  | 获得 `OnSystemLateUpdate()`   |
| `IFixedUpdateSystem` | 获得 `OnSystemFixedUpdate()`  |
| `IAsyncInitSystem`   | 获得异步初始化协程 + 进度回调 |

**SystemMgr 额外 API**:

| API                   | 说明                 |
| --------------------- | -------------------- |
| `HasSystem<T>()`      | 检查是否已注册       |
| `GetAllSystems()`     | 获取所有 System 列表 |
| `IsAsyncInitializing` | 是否正在异步初始化   |
| `AsyncInitProgress`   | 异步初始化进度 (0~1) |

---

### PMR_BaseModel（Model 基类）

纯 C# 数据类, 构造时自动注册到 `PMR_ModelMgr`。内建数据仓库 (K/V 存取) 和内建存档 (Save/Load)。

| API                      | 说明                    |
| ------------------------ | ----------------------- |
| `Set("key", value)`      | 存任意类型              |
| `Get<T>("key")`          | 取指定类型              |
| `TryGet("key", out val)` | 安全取值                |
| `Has("key")`             | 是否存在                |
| `Remove("key")`          | 删除键                  |
| `ClearData()`            | 清空数据仓库            |
| `Save()`                 | 保存 (默认 Binary)      |
| `Save(backend)`          | 指定后端保存            |
| `Load()`                 | 从存储加载并覆盖自身    |
| `Load(backend)`          | 指定后端加载            |
| `OnLoadComplete()`       | 加载完成后回调 (可重写) |
| `StorageKey`             | 重写以自定义存储键      |

```csharp
[System.Serializable]
public class PlayerModel : PMR_BaseModel
{
    public string playerName;
    public int level;
    public int coins;

    protected override string StorageKey => $"Player_{playerName}";
}

// 使用 (推荐用 PMR_Framework 静态快捷 API)
var model = PMR_Framework.GetOrCreateModel<PlayerModel>();
model.level = 10;
model.Save();                     // Binary -> Player_Xxx.bin
model.Load();                     // 读档
model.Save(StorageBackend.Json);  // JSON 后端
```

---

### PMR_Event（事件系统）

零 GC 事件 (List + CopyTo 模式), 异常保护 (单个监听器崩溃不影响其他), 次数限制自动注销。

| API                         | 说明                |
| --------------------------- | ------------------- |
| `Register(listener)`        | 订阅                |
| `Register(listener, count)` | 订阅 N 次后自动注销 |
| `UnRegister(listener)`      | 取消订阅            |
| `Invoke()` / `Invoke(T)`    | 触发                |
| `DebugAllActionName()`      | 列出所有订阅者      |
| `Clear()`                   | 清空                |
| `SubscriberCount`           | 当前订阅数          |
| `InvokeCount`               | 历史触发次数        |

声明: `public static readonly PMR_Event OnXxx = new();`
带参数: `public static readonly PMR_Event<int> OnScoreChanged = new();`

统计开关: `PMR_EventStats.Enabled = false;` 可关闭计数以节省性能。

---

### PMR_UIKitMgr（UI 管理器）

System 类型, 替代旧版 `PMR_UIMgr`。三层 Canvas (Normal=0 / Popup=100 / TopMost=200), 面板栈管理, 模态遮罩, 过渡动画, 面板对象池。

| API                              | 说明                       |
| -------------------------------- | -------------------------- |
| `OpenPanel("id", data, animate)` | 打开面板 (支持名称/ID查找) |
| `ClosePanel("id", animate)`      | 关闭面板                   |
| `GetPanel<T>("id")`              | 获取已打开的面板实例       |
| `IsOpen("id")`                   | 面板是否打开               |
| `CloseAllPanels()`               | 关闭所有面板               |
| `ClearPanelPool()`               | 清理面板对象池             |
| `GetPoolCount("id")`             | 查看池中数量               |

**PMR_BasePanel 生命周期**: `OnInit` -> `OnOpen(userData)` -> `OnShow` -> `OnHide` -> `OnClose` -> `OnPoolReuse`

**配置方式**:
1. 创建 `PMR_Inventory` (Asset 资源, 通过 `Create/PMR_Framework/Inventory`)
2. 在 Inventory 中指向 `PMR_Panel` Panel Database
3. 在 Panel Database 中注册面板 (ID + Prefab + Layer)
4. Setting 中引用该 Inventory, 启用 `enableSystemMgr`

**面板层级**:

| 层级      | 值  | 场景                   |
| --------- | --- | ---------------------- |
| `Normal`  | 0   | 普通界面 (背包/设置等) |
| `Popup`   | 100 | 弹窗 (确认框/提示等)   |
| `TopMost` | 200 | 顶层 (Loading/通知等)  |

**UIKit 脚本生成器**: `PMR_Framework/UIKit面板` — 拖入 Prefab, 自动扫描 UGUI 组件, 生成小驼峰命名的 partial 脚本。

**PMR_UIPanel 淡入淡出**: 每个面板预制体上的 `PMR_UIPanel` 组件可独立配置淡入淡出参数。

| 参数              | 类型             | 默认值               |
| ----------------- | ---------------- | -------------------- |
| `EnableFade`      | `bool`           | `true`               |
| `FadeInDuration`  | `float`          | `0.25`               |
| `FadeOutDuration` | `float`          | `0.25`               |
| `FadeInCurve`     | `AnimationCurve` | `EaseInOut(0,0,1,1)` |
| `FadeOutCurve`    | `AnimationCurve` | `EaseInOut(0,1,1,0)` |

---

### PMR_AudioMgr（音频管理器）

System 类型。SFX `PMR_GameObjectPool` 组件池, BGM 独立 AudioSource, ID/名称双查找, 淡入淡出, 音量/静音控制。

| API                                        | 说明                    |
| ------------------------------------------ | ----------------------- |
| `PlaySFX("clipId")` / `PlaySFX(clip)`      | 播放音效                |
| `PlaySFXAt("clipId", pos)`                 | 3D 音效                 |
| `PlayBGM("clipId")` / `PlayBGM(clip)`      | 播放 BGM                |
| `CrossFadeBGM("clipId", duration)`         | 淡出旧 BGM + 淡入新 BGM |
| `StopBGM(fadeDuration)`                    | 停止 BGM                |
| `MasterVolume` / `SFXVolume` / `BGMVolume` | 音量设置                |

---

### PMR_LocalNetMgr（局域网联机）

System 类型。Host/Client 模式, TCP/UDP 双传输, 心跳检测, 粘包处理, 类型化消息自动序列化。

| API                        | 说明                   |
| -------------------------- | ---------------------- |
| `StartHost(port)`          | 启动 Host 监听         |
| `Connect(ip, port)`        | 连接到 Host            |
| `Disconnect()`             | 断开连接               |
| `RegisterMsg<T>(msgId)`    | 注册消息类型           |
| `On<T>(handler)`           | 订阅消息回调           |
| `Send<T>(msg)`             | Client 发送到 Host     |
| `SendTo<T>(clientId, msg)` | Host 发给指定 Client   |
| `Broadcast<T>(msg)`        | Host 广播给所有 Client |
| `SendRaw(bytes, reliable)` | 二进制发送             |
| `OnClientConnected`        | Client 连入事件        |
| `OnClientDisconnected`     | Client 断开事件        |

---

### PMR_NetworkSync（网络同步）

System 类型, 依赖 `PMR_LocalNetMgr`。负责对象的生成/销毁同步、Transform 同步、SyncVar 脏标记同步、Interest 距离剔除。

| API                                  | 说明                   |
| ------------------------------------ | ---------------------- |
| `Spawn<T>(prefabName, pos, rot)`     | Host 生成网络对象      |
| `Despawn(netId)`                     | Host 销毁网络对象      |
| `FindObject(netId)`                  | 通过 netId 查找对象    |
| `SetObserverPosition(clientId, pos)` | 手动设置客户端观察位置 |
| `SpawnedCount`                       | 当前已生成对象数       |
| `IsServer` / `IsClient` (static)     | 静态角色查询           |

**Interest 距离剔除模式**:

| 值           | 说明             |
| ------------ | ---------------- |
| `None`       | 全量广播 (默认)  |
| `Distance2D` | XY 平面距离剔除  |
| `Distance3D` | XYZ 空间距离剔除 |

---

### PMR_NetMonoBehaviour（网络行为基类）

所有需要网络同步的对象继承此类。自动管理 Transform / SyncVar / RPC, 内置 `PMR_Interpolator` 平滑 Remote 对象。

```csharp
public class TankPlayer : PMR_NetMonoBehaviour
{
    [PMR_SyncVar] public int hp = 100;
    [PMR_SyncVar] public string playerName;

    protected override void LocalUpdate()
    {
        float h = Input.GetAxis("Horizontal");
        float v = Input.GetAxis("Vertical");
        transform.Translate(new Vector3(h, 0, v) * moveSpeed * Time.deltaTime);
    }

    [ServerRpc]
    public void TakeDamage(int damage)
    {
        hp -= damage;
        if (hp <= 0) InvokeClientRpc("OnDestroyed");
    }

    [ClientRpc]
    public void OnDestroyed() { /* 播放爆炸 */ }
}
```

| 属性                                      | 说明                          |
| ----------------------------------------- | ----------------------------- |
| `NetId`                                   | 全局唯一网络 ID               |
| `OwnerClientId`                           | 拥有者 (-1=Host)              |
| `IsServer`                                | 是否 Host                     |
| `IsClient`                                | 是否 Client                   |
| `IsLocalPlayer`                           | 是否本地玩家控制              |
| `syncTransform`                           | Inspector 开关 Transform 同步 |
| `syncInterval`                            | Transform 同步间隔            |
| `positionThreshold` / `rotationThreshold` | 变化阈值                      |

**RPC 属性**:

| 属性          | 说明                          |
| ------------- | ----------------------------- |
| `[ServerRpc]` | Client 调用, Server 执行      |
| `[ClientRpc]` | Server 调用, 所有 Client 执行 |
| `[TargetRpc]` | Server 调用, 指定 Client 执行 |

**SyncVar 集合**:

| 类                  | 说明            |
| ------------------- | --------------- |
| `PMR_SyncList<T>`   | 同步 List       |
| `PMR_SyncDict<K,V>` | 同步 Dictionary |

---

### PMR_NetAnimator（动画同步）

挂载即用, 自动同步 Animator 的 Float/Int/Bool 参数。支持选择性同步 (`SyncedParams`), 支持多对象独立工作。

| 字段           | 说明                                   |
| -------------- | -------------------------------------- |
| `target`       | 目标 Animator (留空自动获取同对象上的) |
| `syncInterval` | 同步间隔 (默认 0.1s)                   |
| `syncedParams` | 需要同步的参数名列表 (留空=全部)       |

```csharp
// 挂载组件即可, 无需额外代码
// 同一对象上挂 PMR_NetMonoBehaviour 子类 + PMR_NetAnimator
// Server 端自动检测 Animator 参数变化并广播
// Client 端自动 SetFloat/SetInt/SetBool
```

---

### PMR_LanDiscovery（局域网发现）

UDP 广播发现局域网内的 Host。

| API                | 说明            |
| ------------------ | --------------- |
| `StartDiscovery()` | 启动发现服务    |
| `ScanForHosts()`   | 扫描局域网 Host |
| `OnHostDiscovered` | 发现 Host 事件  |
| `StopDiscovery()`  | 停止            |

---

### PMR_NetMgr（服务器联网）

System 类型。Axios 风格 HTTP 链式调用 + WebSocket 全双工。

| API                        | 说明                     |
| -------------------------- | ------------------------ |
| `Http.Get(url)`            | GET 请求                 |
| `Http.Post(url)`           | POST 请求                |
| `.SetRetry(3, 2f)`         | 失败重试 3 次, 间隔 2 秒 |
| `.SetTimeout(10)`          | 超时 10 秒               |
| `.SetBody(json)`           | JSON 请求体              |
| `.SetBody(data, BodyType)` | 指定协议 (Binary/Form等) |
| `WebSocket.Connect(url)`   | WS 连接                  |
| `WebSocket.Send(data)`     | WS 发送                  |
| `WebSocket.OnMessage`      | WS 消息回调              |

---

### PMR_StorageMgr（存储管理器）

System 类型。三种后端, 按调用选型, Provider 懒加载缓存。

| 后端                         | 格式       | 适用场景   |
| ---------------------------- | ---------- | ---------- |
| `StorageBackend.Json`        | 文本 .json | 调试/配置  |
| `StorageBackend.PlayerPrefs` | K/V        | 轻量设置   |
| `StorageBackend.Binary`      | 字节 .bin  | 防篡改存档 |

| API                                      | 说明            |
| ---------------------------------------- | --------------- |
| `Save("key", data, backend)`             | 保存            |
| `Load("key", out data, backend)`         | 读取            |
| `LoadOrDefault("key", backend, default)` | 读取 (带默认值) |
| `SwitchProvider(backend)`                | 切换默认后端    |
| `SetProvider(backend, custom)`           | 注入自定义后端  |

```csharp
var storage = PMR_Framework.GetSystem<PMR_StorageMgr>();

// 存档用二进制, 设置用 PlayerPrefs, 调试用 JSON
storage.Save("Player_001", data, StorageBackend.Binary);
storage.Save("Volume", 0.8f, StorageBackend.PlayerPrefs);
storage.Save("Debug", info, StorageBackend.Json);
```

---

## 基础设施

### PMR_ObjectPool / PMR_GameObjectPool

| 类                   | 说明                        |
| -------------------- | --------------------------- |
| `PMR_ObjectPool<T>`  | 泛型 C# 对象池, 减少 GC     |
| `PMR_GameObjectPool` | GameObject 对象池, 预热支持 |

```csharp
// C# 对象池
var pool = new PMR_ObjectPool<MyClass>(() => new MyClass(), maxSize: 10);
var obj = pool.Get();
pool.Return(obj);

// GameObject 池
var goPool = new PMR_GameObjectPool(prefab, parent, prewarmCount: 5);
var go = goPool.Get();
goPool.Return(go);
```

### PMR_Interpolator（插值器）

Linear (指数追向) 和 Spring (临界阻尼弹簧) 两种插值模式, 可独立复用或由 `PMR_NetMonoBehaviour` 自动驱动。

| API                      | 说明         |
| ------------------------ | ------------ |
| `SetTransform(pos, rot)` | 设置目标状态 |
| `Apply(transform, dt)`   | 每帧应用插值 |
| `Snap()`                 | 立即跳转到位 |

### PMR_BinarySerializer

Expression Tree 零反射二进制序列化, 支持基础类型/Vector3/Quaternion/自定义类型。

| API                                    | 说明              |
| -------------------------------------- | ----------------- |
| `PMR_BinaryWriter.Get()`               | 获取写入器 (池化) |
| `PMR_BinaryWriter.Return(writer)`      | 归还写入器        |
| `PMR_NetSerializer.Write(obj, writer)` | 序列化对象        |
| `PMR_NetSerializer.Read(type, reader)` | 反序列化对象      |

### Transport 层

`ITransport` 抽象传输接口, 实现 `TcpTransport` / `UdpTransport`。UDP 传输附加可靠层 (SRTT/RTO 估计, 分片, 重传, ACK确认)。

---

## 调试工具

### PMR_ColorDebug

Unity Color 定义, `[Conditional]` 编译期零开销剥离。

| API               | 说明               |
| ----------------- | ------------------ |
| `Info(msg)`       | 青色 (一般信息)    |
| `Success(msg)`    | 绿色 (成功)        |
| `Warning(msg)`    | 黄色 (警告)        |
| `Error(msg)`      | 红色 (错误)        |
| `Log(msg, color)` | 自定义 Unity Color |

### PMR_AopLogger

搭配 `[LogCall]` / `[ProfileCall]` 属性, 自动追踪方法入口/出口/异常/耗时。

---

## PMR_Setting 配置

| 字段                    | 说明                                           |
| ----------------------- | ---------------------------------------------- |
| `enableModelMgr`        | ModelMgr 开关                                  |
| `enableSystemMgr`       | SystemMgr 开关                                 |
| `enableFrameworkEvents` | 框架事件开关 (RegisterSystem/UnregisterSystem) |
| `enableServerNet`       | HTTP/WebSocket 模块开关                        |
| `enableLocalNet`        | 局域网联机模块开关                             |
| `transportMode`         | Tcp / Udp                                      |
| `enableAudio`           | 音频模块开关                                   |
| `enableStorage`         | 存储模块开关                                   |
| `storagePath`           | 存储路径 (默认 persistentDataPath/PMR_Saves)   |
| `inventory`             | PMR_Inventory 引用                             |

---

## 编辑器面板

| 菜单                | 功能                             |
| ------------------- | -------------------------------- |
| `CLI 命令行`        | AI 交互入口 (场景搭建/查询/配置) |
| `系统面板`          | 已注册 System / Priority / 状态  |
| `事件统计面板`      | 订阅数/触发次数 / 开关统计       |
| `全局设置面板`      | PMR_Setting 配置修改             |
| `UI配置面板`        | Panel Database 编辑              |
| `音频配置面板`      | Audio Config 编辑                |
| `UIKit面板`         | UI 脚本代码生成器                |
| `Excel导表工具`     | Excel → ScriptableObject / Json  |
| `UI/已注册面板`     | 可视化 Panel 管理 (搜索/预览)    |
| `GameObject/PMR_UI` | 注册面板 / 查看已注册面板        |

### PMR CLI

`PMR_Framework > CLI 命令行` 是 AI 与框架交互的首选入口。支持编译检查、框架查询、配置修改、场景层级树查看、场景搭建、Console 日志等。

详见 [Editor/PMR_CLI/README.md](Editor/PMR_CLI/README.md)

**核心命令**: `cl`(编译日志) `fw`(框架状态) `sys`/`mdl`/`pnl`(查询) `cfg`(配置) `scn`(场景树) `new`/`cube`/`del`/`mv`/`setpos`/`setrot`/`setscale`/`addcomp`/`setprop`/`save`(搭建)

**外部面板扩展**: `PMR_CLIWindow.RegisterCommand("cmd", "说明", args => { ... })`

### Excel导表工具

`PMR_Framework > Excel导表工具` 将 Excel (.xlsx) 转换为 ScriptableObject 或 JSON。

| 功能       | 说明                                                    |
| ---------- | ------------------------------------------------------- |
| 扫描 Sheet | 自动识别字段名/类型, 数据预览                           |
| 代码生成   | 生成 C# 数据类 + SO 类, 文件名为 `{name}SO.cs`          |
| SO 导出    | 导出为 `ScriptableObject` 资源, 默认名 `{name}SO.asset` |
| JSON 导出  | 导出为 `.json` 文本文件, 默认名扫描后自动填充为类名     |
| 持久化路径 | EditorPrefs 持久化 Excel/Script/SO/Json 目录, 按钮确认  |
| 覆盖检测   | 生成 C# 前若文件已存在则弹出确认对话框                  |
| 编译检测   | 生成 SO 按钮通过反射检测 SO 类型是否已编译可用          |

**命名规则**:

| 生成项      | 命名                | 示例                |
| ----------- | ------------------- | ------------------- |
| 数据类      | `{name}`            | `LevelData`         |
| SO 类       | `{name}SO`          | `LevelDataSO`       |
| SO 列表字段 | `{lowerCamelName}s` | `levelDatas`        |
| C# 文件名   | `{name}SO.cs`       | `LevelDataSO.cs`    |
| SO 资产文件 | `{name}SO.asset`    | `LevelDataSO.asset` |

**Excel 格式示例**:

```
$Class      | MonsterData  |              |       |       |
$type-name  | id           | name         | hp    | attack| desc          |
$type       | int          | string       | int   | float | string        |
1           | 史莱姆       | 100          | 12.5  | 新手村的怪物  |
2           | 哥布林       | 200          | 25.0  | 会掉落金币    |
```

第一列为标记列: `$Class` 指定类名, `$type-name` 指定字段名, `$type` 指定类型, `##` 开头的行跳过。数据行第一列为行标识(不导入)。

### PMR_UI 编辑器工具

| 路径                               | 功能                                   |
| ---------------------------------- | -------------------------------------- |
| `PMR_Framework/UI/已注册面板`      | 可视化 Panel 预览 (Prefab/Layer/Modal) |
| `GameObject/PMR_UI/注册面板`       | 选中 Prefab 快速注册到 Panel Database  |
| `GameObject/PMR_UI/查看已注册面板` | 快捷打开面板查看器                     |

**Asset 创建**: `Create/PMR_Framework/Setting | Inventory | Audio Config | Panel Database`

---

## 程序集

| 程序集             | 路径                   | 用途                         |
| ------------------ | ---------------------- | ---------------------------- |
| PMRFramework       | `/` (Root)             | 全量 Runtime 代码 (单程序集) |
| PMRFrameworkEditor | `/Editor`              | 框架级编辑器面板             |
| PMRUIEditor        | `/Tools/PMR_UI/Editor` | UI 编辑器工具 (UIKit 等)     |

> 所有 Tools 子模块 (`PMR_Audio`, `PMR_LocalNet`, `PMR_Net`, `PMR_Storage`, `PMR_UI`) 已合并到 PMRFramework 主程序集中, 无循环依赖。

---

## 快速入手

### 1. 创建配置资源

右键 `Create/PMR_Framework/Setting`, 按需勾选模块开关。

### 2. 创建框架入口

右键场景 Hierarchy `GameObject/PMR_Framework/创建框架入口`, 拖入 Setting。

### 3. 创建数据 Model

```csharp
[System.Serializable]
public class PlayerModel : PMR_BaseModel
{
    public string playerName;
    public int level;
    public int gold;
    public List<string> inventory = new();
}
```

### 4. 创建逻辑 System

```csharp
public class PlayerSystem : PMR_BaseSystem
{
    private PlayerModel model;

    protected override void OnInitSystem()
    {
        model = PMR_Framework.GetOrCreateModel<PlayerModel>();
        model.Load();
    }

    public void GainGold(int amount)
    {
        model.gold += amount;
        GameEvent.OnGoldChanged.Invoke(model.gold);
        model.Save();
    }
}
```

### 5. 创建事件中心

```csharp
public static class GameEvent
{
    public static readonly PMR_Event      OnEnemyDead   = new();
    public static readonly PMR_Event<int> OnGoldChanged = new();
    public static readonly PMR_Event<int> OnLevelUp     = new();
}
```

### 6. 创建 UI System

```csharp
public class UIHudSystem : PMR_BaseSystem
{
    protected override void OnInitSystem()
    {
        GameEvent.OnGoldChanged.Register(RefreshGold);
        GameEvent.OnLevelUp.Register(RefreshLevel);
    }

    void RefreshGold(int gold) { /* goldText.text = gold.ToString(); */ }
    void RefreshLevel(int lv)  { /* levelText.text = lv.ToString(); */ }
}
```

### 7. 外部调用

```csharp
var player = PMR_Framework.GetSystem<PlayerSystem>();
player.GainGold(100);
```

---

## 完整案例

### 案例一：2D 恶魔城存档

```csharp
[System.Serializable]
public class SaveModel : PMR_BaseModel
{
    public string playerName;
    public int hp;
    public int maxHp;
    public int atk;
    public List<string> unlockedSkills = new();
    public Dictionary<string, bool> defeatedBosses = new();
    public Vector3 lastCheckpoint;
    public float playTime;
}

public class SaveSystem : PMR_BaseSystem
{
    private SaveModel model;

    protected override void OnInitSystem()
    {
        model = PMR_Framework.GetOrCreateModel<SaveModel>();
    }

    public void NewGame(string playerName)
    {
        model.playerName = playerName;
        model.hp = 100;
        model.maxHp = 100;
        model.lastCheckpoint = Vector3.zero;
        model.Save();
    }

    public void SaveAtCheckpoint(Vector3 pos)
    {
        model.lastCheckpoint = pos;
        model.Save(StorageBackend.Binary);
    }

    public void LoadGame()
    {
        model.Load(StorageBackend.Binary);
        GameEvent.OnGameLoaded.Invoke();
    }

    public void DefeatBoss(string bossId)
    {
        model.defeatedBosses[bossId] = true;
        GameEvent.OnBossDefeated.Invoke(bossId);
        model.Save();
    }
}
```

### 案例二：局域网联机坦克大战

```csharp
// Host 端
public class TankHostSystem : PMR_BaseSystem
{
    private PMR_LocalNetMgr lan;

    protected override void OnInitSystem()
    {
        lan = PMR_Framework.GetSystem<PMR_LocalNetMgr>();
        lan.StartHost(7777);
    }
}

// 玩家对象
public class TankPlayer : PMR_NetMonoBehaviour
{
    [PMR_SyncVar] public int hp = 100;
    [PMR_SyncVar] public string playerName;
    public float moveSpeed = 5f;

    protected override void LocalUpdate()
    {
        float h = Input.GetAxis("Horizontal");
        float v = Input.GetAxis("Vertical");
        transform.Translate(new Vector3(h, 0, v) * moveSpeed * Time.deltaTime);
    }

    [ServerRpc]
    public void TakeDamage(int damage)
    {
        hp -= damage;
        if (hp <= 0)
            InvokeClientRpc("OnDestroyed");
    }

    [ClientRpc]
    public void OnDestroyed()
    {
        // 播放爆炸动画
    }
}

// Client 加入
public class TankClientSystem : PMR_BaseSystem
{
    protected override void OnInitSystem()
    {
        var lan = PMR_Framework.GetSystem<PMR_LocalNetMgr>();
        lan.Connect("192.168.1.100", 7777);
    }
}
```

### 案例三：RPG 背包 + 商店

```csharp
[System.Serializable]
public class ItemData
{
    public string id;
    public string name;
    public int count;
    public int price;
}

[System.Serializable]
public class InventoryModel : PMR_BaseModel
{
    public List<ItemData> items = new();
    public int maxSlots = 20;
}

[System.Serializable]
public class GoldModel : PMR_BaseModel
{
    public int amount;
}

public class InventorySystem : PMR_BaseSystem
{
    private InventoryModel inventory;
    private GoldModel gold;

    protected override void OnInitSystem()
    {
        inventory = PMR_Framework.GetOrCreateModel<InventoryModel>();
        gold = PMR_Framework.GetOrCreateModel<GoldModel>();
        gold.Load();
        inventory.Load();
    }

    public bool AddItem(ItemData item)
    {
        if (inventory.items.Count >= inventory.maxSlots) return false;
        var exist = inventory.items.Find(i => i.id == item.id);
        if (exist != null) { exist.count += item.count; }
        else { inventory.items.Add(item); }

        GameEvent.OnInventoryChanged.Invoke();
        inventory.Save();
        return true;
    }

    public bool BuyItem(ItemData item)
    {
        if (gold.amount < item.price) return false;
        if (!AddItem(item)) return false;
        gold.amount -= item.price;
        GameEvent.OnGoldChanged.Invoke(gold.amount);
        gold.Save();
        return true;
    }
}

// UI 面板脚本 (UIKit 生成器自动生成字段)
public partial class ShopPanel : PMR_BasePanel
{
    private InventorySystem inventorySys;

    public override void OnInit()
    {
        inventorySys = PMR_Framework.GetSystem<InventorySystem>();
        btnBuy.onClick.AddListener(OnBuyClick);
        btnSell.onClick.AddListener(OnSellClick);
    }

    public override void OnOpen(object userData) => RefreshUI();

    void OnBuyClick()
    {
        var item = GetSelectedItem();
        if (item != null) inventorySys.BuyItem(item);
        RefreshUI();
    }

    void RefreshUI()
    {
        var gold = PMR_Framework.GetModel<GoldModel>();
        txtGold.text = $"金币: {gold.amount}";
    }

    ItemData GetSelectedItem() => null;  // 实现略
}
```

### 案例四：异步初始化 (AssetBundle)

```csharp
public class AssetSystem : PMR_BaseSystem, IAsyncInitSystem
{
    private AssetBundle charBundle;

    public IEnumerator OnAsyncInit(Action<float> onProgress)
    {
        onProgress?.Invoke(0f);
        var req = AssetBundle.LoadFromFileAsync(
            Path.Combine(Application.streamingAssetsPath, "characters"));
        yield return req;
        charBundle = req.assetBundle;
        onProgress?.Invoke(1f);
        GameEvent.OnAssetsReady.Invoke();
    }

    public T LoadAsset<T>(string name) where T : Object
        => charBundle?.LoadAsset<T>(name);
}
```

### 案例五：全局音量控制 (PlayerPrefs 持久化)

```csharp
[System.Serializable]
public class SettingsModel : PMR_BaseModel
{
    public float masterVolume = 1f;
    public float sfxVolume = 1f;
    public float bgmVolume = 1f;
    public int resolutionIndex;
    public bool fullscreen = true;
}

public class SettingsSystem : PMR_BaseSystem
{
    private SettingsModel model;
    private PMR_AudioMgr audio;

    protected override void OnInitSystem()
    {
        model = PMR_Framework.GetOrCreateModel<SettingsModel>();
        audio = PMR_Framework.GetSystem<PMR_AudioMgr>();
        model.Load(StorageBackend.PlayerPrefs);
        ApplySettings();
    }

    public void SetMasterVolume(float value)
    {
        model.masterVolume = value;
        audio.MasterVolume = value;
        model.Save(StorageBackend.PlayerPrefs);
    }

    void ApplySettings()
    {
        audio.MasterVolume = model.masterVolume;
        audio.SFXVolume = model.sfxVolume;
        audio.BGMVolume = model.bgmVolume;
    }
}
```
