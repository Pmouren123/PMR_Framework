# PMR_Framework Wiki

## 架构总览

```mermaid
graph TB
    A[PMR_Framework] --> B[Setting 配置]
    A --> C[SystemMgr]
    A --> D[ModelMgr]

    B --> I[Inventory 资源清单]
    I --> PD[Panel Database]
    I --> AC[Audio Config]

    C --> E[BaseSystem<br/>Update/LateUpdate/FixedUpdate]
    C -->|async init| AI[IAsyncInitSystem]

    E --> UIMgr[UIKitMgr]
    E --> Audio[AudioMgr]
    E --> LocalNet[LocalNetMgr]
    E --> Net[NetMgr]
    E --> Storage[StorageMgr]

    D --> F[BaseModel<br/>内建 Save/Load]

    EV[PMR_Event<br/>零GC+异常保护] -.-> E
    EV -.-> F

    Storage --> JSON[Json Provider]
    Storage --> BIN[Binary Provider]
    Storage --> PREFS[PlayerPrefs Provider]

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

// 数据 (自动注册 + 内建 Save/Load)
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
        model = PMR_ModelMgr.Instance.GetOrCreateModel<GameModel>();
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

MonoSingleton，挂场景根节点。读取 Setting 配置，初始化 SystemMgr / ModelMgr，驱动 Update / LateUpdate / FixedUpdate 循环，启动异步初始化，监听场景生命周期。

| API | 说明 |
|-----|------|
| `PMR_Framework.GetSystem<T>()` | 获取 System |
| `PMR_ModelMgr.Instance` | 获取 ModelMgr |
| `GetOrCreateModel<T>()` | 获取或创建 Model |
| `GetModel<T>()` | 获取已注册 Model |
| `Setting` | 访问当前配置 |
| `LoadScene("name")` | 同步加载场景 (触发场景事件) |
| `LoadSceneAsync("name")` | 异步加载场景 |
| `UnloadScene("name")` | 卸载场景 |
| `Shutdown()` | 关闭框架 |

**场景生命周期**:

| 事件 | 说明 |
|------|------|
| `OnBeforeSceneLoad` | 场景加载前 |
| `OnAfterSceneLoad` | 场景加载完成 |
| `OnBeforeSceneUnload` | 场景卸载前 |
| `OnAfterSceneUnload` | 场景卸载后 |

创建: 右键 `GameObject/PMR_Framework/创建框架入口`

---

### PMR_BaseSystem（System 基类）

所有游戏逻辑模块基类。继承 MonoBehaviour，Awake 自动注册到 SystemMgr。支持同步和异步初始化。

| API | 说明 |
|-----|------|
| `Priority` | Inspector 可调，越小越先 Init |
| `OnInitSystem()` | 同步初始化 |
| `OnDisposeSystem()` | 清理 |
| `IUpdateSystem` | 获得 OnSystemUpdate() |
| `ILateUpdateSystem` | 获得 OnSystemLateUpdate() |
| `IFixedUpdateSystem` | 获得 OnSystemFixedUpdate() |
| `IAsyncInitSystem` | 获得异步初始化协程 + 进度回调 |

---

### PMR_BaseModel（Model 基类）

纯 C# 数据类，构造时自动注册到 ModelMgr。支持内建数据仓库和内建存档。

| API | 说明 |
|-----|------|
| `Set("key", value)` | 存任意类型 |
| `Get<T>("key")` | 取指定类型 |
| `TryGet("key", out val)` | 安全取值 |
| `Has("key")` | 是否存在 |
| `Remove("key")` | 删除 |
| `Save()` | 保存到存储 (默认 Binary) |
| `Save(backend)` | 指定后端保存 |
| `Load()` | 从存储加载 |
| `Load(backend)` | 指定后端加载 |
| `OnLoadComplete()` | 加载完成回调 |
| `StorageKey` | 重写自定义存储键 |

```csharp
[System.Serializable]
public class PlayerModel : PMR_BaseModel
{
    public string playerName;
    public int level;
    public int coins;
    public List<int> skillIds;

    protected override string StorageKey => $"Player_{playerName}";
}

// 使用
var model = PMR_ModelMgr.Instance.GetOrCreateModel<PlayerModel>();
model.level = 10;
model.Save();                     // Binary -> Player_Xxx.bin
model.Load();                     // 读档
model.Save(StorageBackend.Json);  // JSON 后端
```

---

### PMR_Event（事件系统）

零 GC 事件，异常保护（单个监听器崩溃不影响其他），次数限制自动注销。

| API | 说明 |
|-----|------|
| `Register(listener)` | 订阅 |
| `Register(listener, count)` | 订阅 N 次后自动注销 |
| `UnRegister(listener)` | 取消 |
| `Invoke()` / `Invoke(T)` | 触发 |
| `DebugAllActionName()` | 列出所有订阅者 |
| `Clear()` | 清空 |
| `SubscriberCount` | 订阅数 |
| `InvokeCount` | 历史触发次数 |

声明: `public static readonly PMR_Event<int> OnXxx = new();`

---

### PMR_UIKitMgr（UI 管理器）

System 类型。三层 Canvas (Normal=0 / Popup=100 / TopMost=200)，面板栈管理，模态遮罩，过渡动画，面板对象池。

| API | 说明 |
|-----|------|
| `OpenPanel("id", data, animate)` | 打开面板 |
| `ClosePanel("id", animate)` | 关闭面板 |
| `GetPanel<T>("id")` | 获取面板实例 |
| `IsOpen("id")` | 是否打开 |
| `ClearPanelPool()` | 清理面板池 |
| `GetPoolCount("id")` | 查看池中数量 |

**PMR_BasePanel 生命周期**: `OnInit` -> `OnOpen(userData)` -> `OnShow` -> `OnHide` -> `OnClose` -> `OnPoolReuse`

**UIKit 脚本生成器**: `PMR_Framework/UIKit面板` — 拖入 Prefab 扫描 UGUI 组件，生成小驼峰命名的 partial 脚本。

---

### PMR_AudioMgr（音频管理器）

System 类型。SFX 组件池，BGM 独立 AudioSource，ID/名称双查找，淡入淡出，音量/静音。

| API | 说明 |
|-----|------|
| `PlaySFX("clipId")` / `PlaySFX(clip)` | 播放音效 |
| `PlaySFXAt("clipId", pos)` | 3D 音效 |
| `PlayBGM("clipId")` / `PlayBGM(clip)` | 播放 BGM |
| `CrossFadeBGM("clipId", duration)` | 淡出旧 + 淡入新 |
| `StopBGM(fadeDuration)` | 停止 BGM |
| `MasterVolume` / `SFXVolume` / `BGMVolume` | 音量 |

---

### PMR_LocalNetMgr（局域网联机）

System 类型。Host/Client 模式，TCP/UDP 传输，心跳检测，类型化消息。

| API | 说明 |
|-----|------|
| `StartHost(port)` | 启动 Host |
| `Connect(ip, port)` | 连接 Host |
| `Disconnect()` | 断开 |
| `RegisterMsg<T>()` | 注册消息类型 |
| `On<T>(handler)` | 订阅消息 |
| `Send<T>(msg)` | Client 发送 |
| `SendTo<T>(clientId, msg)` | Host 指定发送 |
| `Broadcast<T>(msg)` | Host 广播 |

---

### PMR_NetworkSync（网络同步）

System 类型。NetMonoBehaviour 对象同步，SyncVar，RPC，Interest 距离剔除，插值平滑。

**组件**:

| 类 | 说明 |
|----|------|
| `PMR_NetworkIdentity` | 网络身份 |
| `PMR_NetMonoBehaviour` | 网络行为基类 |
| `PMR_NetAnimator` | 动画同步 |
| `PMR_SyncVar<T>` | 自动同步字段 |
| `PMR_SyncList<T>` | 同步列表 |
| `PMR_SyncDict<K,V>` | 同步字典 |

**RPC**: `[ServerRpc]` / `[ClientRpc]` / `[TargetRpc]`

**插值**: Inspector 配置 Linear (指数追向) / Spring (阻尼弹簧)，Remote 对象自动平滑。

---

### PMR_LanDiscovery（局域网发现）

UDP 广播。`StartDiscovery()` + `ScanForHosts()` + `OnHostDiscovered`。

---

### PMR_NetMgr（服务器联网）

System 类型。Axios 风格 HTTP + WebSocket，重试策略。

| API | 说明 |
|-----|------|
| `Http.Get(url)` / `.Post(url)` | HTTP 请求 |
| `.SetRetry(3, 2f)` | 失败重试 3 次，间隔 2 秒 |
| `.SetTimeout(10)` | 超时 10 秒 |
| `.SetBody(json)` | JSON 请求体 |
| `.SetBody(data, BodyType)` | 指定协议 |
| `WebSocket.Connect(url)` | WS 连接 |
| `WebSocket.Send(data)` | 发送 |

---

### PMR_StorageMgr（存储管理器）

System 类型。三后端，按调用选型，Provider 缓存。

| 后端 | 格式 | 用途 |
|------|------|------|
| `StorageBackend.Json` | 文本 .json | 调试/配置 |
| `StorageBackend.PlayerPrefs` | K/V | 轻量设置 |
| `StorageBackend.Binary` | 字节 .bin | 防篡改 |

| API | 说明 |
|-----|------|
| `Save("key", data, backend)` | 保存 |
| `Load("key", out data, backend)` | 读取 |
| `LoadOrDefault("key", backend, default)` | 带默认值 |
| `SwitchProvider(backend)` | 切换后端 |
| `SetProvider(custom)` | 自定义后端 |

```csharp
var storage = PMR_Framework.GetSystem<PMR_StorageMgr>();

// 存档用二进制，设置用 PlayerPrefs，调试用 JSON
storage.Save("Player_001", data, StorageBackend.Binary);
storage.Save("Volume", 0.8f, StorageBackend.PlayerPrefs);
storage.Save("Debug", info, StorageBackend.Json);
```

---

## 基础设施

### PMR_Interpolator（插值器）

Linear (指数追向) / Spring (临界阻尼弹簧)，可独立复用或挂 PMR_NetMonoBehaviour。

| API | 说明 |
|------|------|
| `SetTransform(pos, rot)` | 设置目标 |
| `Apply(transform, dt)` | 每帧应用 |
| `Snap()` | 强制跳转 |

### PMR_ObjectPool / PMR_GameObjectPool / PMR_ComponentPool

C# 对象池 / GameObject 池 / Component 池。

### PMR_BinarySerializer

Expression Tree 零反射序列化，支持基础类型和自定义类型。

| API | 说明 |
|------|------|
| `PMR_BinaryWriter.Get()` | 获取写入器 (池化) |
| `PMR_BinaryWriter.Return(writer)` | 归还 |
| `PMR_NetSerializer.Write(obj, writer)` | 序列化 |
| `PMR_NetSerializer.Read(type, reader)` | 反序列化 |

### Transport 层

`ITransport` -> `TcpTransport` / `UdpTransport` (可靠层: SRTT/RTO, 分片, 重传, ACK)

---

## 调试工具

### PMR_ColorDebug

Unity Color 定义，`[Conditional]` 零开销剥离。

| API | 说明 |
|------|------|
| `Info(msg)` | 青色 |
| `Success(msg)` | 绿色 |
| `Warning(msg)` | 黄色 |
| `Error(msg)` | 红色 |
| `Log(msg, color)` | 自定义颜色 |

### PMR_AopLogger

搭配 `[LogCall]` / `[ProfileCall]` 属性，追踪方法入口/出口/异常/耗时。

---

## PMR_Setting 配置

| 字段 | 说明 |
|------|------|
| `enableModelMgr` | ModelMgr 开关 |
| `enableSystemMgr` | SystemMgr 开关 |
| `enableFrameworkEvents` | 框架事件 |
| `enableServerNet` | HTTP/WS 开关 |
| `enableLocalNet` | 局域网联机开关 |
| `transportMode` | Tcp / Udp |
| `enableAudio` | 音频开关 |
| `enableStorage` | 存储开关 |
| `storagePath` | 存储路径 (默认 persistentDataPath/PMR_Saves) |
| `inventory` | PMR_Inventory 引用 |

---

## 编辑器面板

| 菜单 | 功能 |
|------|------|
| `系统面板` | 已注册 System / Priority / 状态 |
| `事件统计面板` | 订阅数/触发次数 / 开关统计 |
| `全局设置面板` | Setting 配置 |
| `UI配置面板` | Panel Database 编辑 |
| `音频配置面板` | Audio Config 编辑 |
| `UIKit面板` | 脚本生成器 |

**Asset 创建**: `Create/PMR_Framework/Setting | Inventory | Audio Config | Panel Database`

---

## 程序集

| 程序集 | 路径 |
|--------|------|
| PMRFramework | `/` |
| PMRFrameworkEditor | `/Editor` |
| PMRAudio | `/Tools/PMR_Audio/Runtime` |
| PMRLocalNet | `/Tools/PMR_LocalNet/Runtime` |
| PMRNet | `/Tools/PMR_Net/Runtime` |
| PMRUI | `/Tools/PMR_UI/Runtime` |
| PMRUIEditor | `/Tools/PMR_UI/Editor` |

---

## 快速入手

### 1. 创建框架入口

右键 `GameObject/PMR_Framework/创建框架入口`，Inspector 中拖入 Setting。

### 2. 创建数据 Model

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

### 3. 创建逻辑 System

```csharp
public class PlayerSystem : PMR_BaseSystem
{
    private PlayerModel model;

    protected override void OnInitSystem()
    {
        model = PMR_ModelMgr.Instance.GetOrCreateModel<PlayerModel>();
        model.Load();  // 读档
    }

    public void GainGold(int amount)
    {
        model.gold += amount;
        GameEvent.OnGoldChanged.Invoke(model.gold);
        model.Save();  // 存档
    }

    public void LevelUp()
    {
        model.level++;
        GameEvent.OnLevelUp.Invoke(model.level);
        model.Save();
    }
}
```

### 4. 创建事件

```csharp
public static class GameEvent
{
    public static readonly PMR_Event      OnEnemyDead  = new();
    public static readonly PMR_Event<int> OnGoldChanged = new();
    public static readonly PMR_Event<int> OnLevelUp     = new();
}
```

### 5. 创建 UI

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

### 6. 调用

```csharp
var player = PMR_Framework.GetSystem<PlayerSystem>();
player.GainGold(100);
player.LevelUp();
```

---

## 完整案例

### 案例一：2D 恶魔城存档

```csharp
// 数据
[System.Serializable]
public class SaveModel : PMR_BaseModel
{
    public string playerName;
    public int hp;
    public int maxHp;
    public int atk;
    public List<string> unlockedSkills = new();
    public List<string> collectedRelics = new();
    public Dictionary<string, bool> defeatedBosses = new();
    public int mapCompletion;   // 0-100
    public Vector3 lastCheckpoint;
    public float playTime;
}

// 存档系统
public class SaveSystem : PMR_BaseSystem
{
    private SaveModel model;

    protected override void OnInitSystem()
    {
        model = PMR_ModelMgr.Instance.GetOrCreateModel<SaveModel>();
    }

    public void NewGame(string playerName)
    {
        model.playerName = playerName;
        model.hp = 100;
        model.maxHp = 100;
        model.atk = 10;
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

    public void UnlockSkill(string skillId)
    {
        if (model.unlockedSkills.Contains(skillId)) return;
        model.unlockedSkills.Add(skillId);
        GameEvent.OnSkillUnlocked.Invoke(skillId);
        model.Save();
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
    private PMR_NetworkSync sync;

    protected override void OnInitSystem()
    {
        lan = PMR_Framework.GetSystem<PMR_LocalNetMgr>();
        sync = PMR_Framework.GetSystem<PMR_NetworkSync>();
        lan.StartHost(7777);
        Debug.Log("Host 已启动, 等待玩家加入...");
    }
}

// 玩家对象
public class TankPlayer : PMR_NetMonoBehaviour
{
    [PMR_SyncVar]
    public int hp = 100;

    [PMR_SyncVar]
    public string playerName;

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
        {
            InvokeClientRpc("OnDestroyed");
        }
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
// 物品数据
[System.Serializable]
public class ItemData
{
    public string id;
    public string name;
    public int count;
    public int price;
}

// 背包 Model
[System.Serializable]
public class InventoryModel : PMR_BaseModel
{
    public List<ItemData> items = new();
    public int maxSlots = 20;
}

// 金币 Model
[System.Serializable]
public class GoldModel : PMR_BaseModel
{
    public int amount;
}

// 背包系统
public class InventorySystem : PMR_BaseSystem
{
    private InventoryModel inventory;
    private GoldModel gold;

    protected override void OnInitSystem()
    {
        inventory = PMR_ModelMgr.Instance.GetOrCreateModel<InventoryModel>();
        gold = PMR_ModelMgr.Instance.GetOrCreateModel<GoldModel>();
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

    public void SellItem(string itemId)
    {
        var item = inventory.items.Find(i => i.id == itemId);
        if (item == null || item.count <= 0) return;

        item.count--;
        gold.amount += item.price;
        if (item.count <= 0) inventory.items.Remove(item);

        GameEvent.OnInventoryChanged.Invoke();
        GameEvent.OnGoldChanged.Invoke(gold.amount);
        inventory.Save();
        gold.Save();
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

    public override void OnOpen(object userData)
    {
        RefreshUI();
    }

    void OnBuyClick()
    {
        var selectedItem = GetSelectedItem();
        if (selectedItem != null)
            inventorySys.BuyItem(selectedItem);
        RefreshUI();
    }

    void OnSellClick()
    {
        var selectedItem = GetSelectedItem();
        if (selectedItem != null)
            inventorySys.SellItem(selectedItem.id);
        RefreshUI();
    }

    void RefreshUI()
    {
        var inventory = PMR_ModelMgr.Instance.GetModel<InventoryModel>();
        var gold = PMR_ModelMgr.Instance.GetModel<GoldModel>();
        txtGold.text = $"金币: {gold.amount}";
        // ... 刷新物品列表
    }

    ItemData GetSelectedItem() { /* 返回当前选中项 */ return null; }
}
```

### 案例四：异步初始化 (AssetBundle 加载)

```csharp
public class AssetSystem : PMR_BaseSystem, IAsyncInitSystem
{
    private AssetBundle charBundle;
    private AssetBundle envBundle;

    protected override void OnInitSystem()
    {
        Debug.Log("[AssetSystem] 同步部分就绪");
    }

    public IEnumerator OnAsyncInit(Action<float> onProgress)
    {
        onProgress?.Invoke(0f);

        var req1 = AssetBundle.LoadFromFileAsync(
            Path.Combine(Application.streamingAssetsPath, "characters"));
        yield return req1;
        charBundle = req1.assetBundle;

        onProgress?.Invoke(0.5f);

        var req2 = AssetBundle.LoadFromFileAsync(
            Path.Combine(Application.streamingAssetsPath, "environments"));
        yield return req2;
        envBundle = req2.assetBundle;

        onProgress?.Invoke(1f);
        Debug.Log("[AssetSystem] AssetBundle 加载完成");

        // 加载完成后通知其他系统
        GameEvent.OnAssetsReady.Invoke();
    }

    public T LoadAsset<T>(string name) where T : Object
    {
        var asset = charBundle?.LoadAsset<T>(name);
        if (asset != null) return asset;
        return envBundle?.LoadAsset<T>(name);
    }
}
```

### 案例五：全局音量控制

```csharp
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
        model = PMR_ModelMgr.Instance.GetOrCreateModel<SettingsModel>();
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

    public void SetSFXVolume(float value)
    {
        model.sfxVolume = value;
        audio.SFXVolume = value;
        model.Save(StorageBackend.PlayerPrefs);
    }

    void ApplySettings()
    {
        audio.MasterVolume = model.masterVolume;
        audio.SFXVolume = model.sfxVolume;
        audio.BGMVolume = model.bgmVolume;
        Screen.fullScreen = model.fullscreen;
    }
}
```
