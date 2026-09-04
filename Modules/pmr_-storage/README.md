# PMR Storage

PMR Storage 是 PMR Framework 的存档模块，支持 JSON、Binary 和 PlayerPrefs。它负责把 Model 的数据保存到本地，并在读取时更新现有 Model 实例。

## 一、安装和配置

确认 `pmr_-storage` 模块已放在项目的 `Assets` 目录下。

在启动场景中选中 `MainFrameWork`，点击 **Add Component**，添加 `PMR_StorageSystem`。整个项目通常只需要一个 Storage System。

默认文件目录是：

`Application.persistentDataPath/PMR_Saves`

需要自定义目录或 PlayerPrefs 前缀时，直接在 `PMR_StorageSystem` Inspector 中修改。

## 二、Model 存档

Model 仍然只继承核心框架的 `PMR_BaseModel`。需要便捷存读时，用 `ModelStorageSkill` 包装它：

```csharp
using PMR;
using PMR_Model;

[System.Serializable]
public sealed class PlayerModel : PMR_BaseModel
{
    public int Coins;
}

PlayerModel player = MainFrameWork.GetModel<PlayerModel>();
ModelStorageSkill storage = new ModelStorageSkill(player);

storage.Save("player", StorageBackend.Json);
bool success = storage.Load("player", StorageBackend.Json);
```

`ModelStorageSkill` 是独立的存档能力对象，不是 Model 基类，也不会改变 Model 的继承关系。

如果不需要包装对象，也可以直接使用 Storage System：

```csharp
PMR_StorageSystem storage = MainFrameWork.GetSystem<PMR_StorageSystem>();
storage.SaveModel(player, "player", StorageBackend.Json);
storage.LoadModel(player, "player", StorageBackend.Json);
```

读取会把数据写回传入的 Model，不会替换框架正在管理的实例。

## 三、存储后端

```csharp
storage.Save("player", StorageBackend.Json);
storage.Save("player", StorageBackend.Binary);
storage.Save("player", StorageBackend.PlayerPrefs);
```

| 后端 | 适合场景 | 注意事项 |
| --- | --- | --- |
| `Json` | 可读配置、普通存档 | 遵循 Unity `JsonUtility` 的字段规则 |
| `Binary` | 需要更紧凑的本地文件 | 不要读取不可信来源的二进制文件 |
| `PlayerPrefs` | 少量简单设置 | `ClearAll` 会清除应用的全部 PlayerPrefs |

显式传入 `StorageBackend` 时，模块会按需创建对应后端。使用不带后端参数的 `Save`、`Load`、`Delete` 或 `Exists` 前，先调用：

```csharp
storage.SwitchProvider(StorageBackend.Json);
```

## 四、普通数据 API

Storage System 也可以保存任意可序列化数据：

```csharp
storage.Save("settings", settings, StorageBackend.Json);

if (storage.Load("settings", out GameSettings loaded, StorageBackend.Json))
{
    // 使用 loaded
}
```

常用方法还有 `Delete`、`Exists` 和 `ClearAll`。需要接入自定义存储时，实现 `IPMR_StorageProvider` 并调用 `SetProvider`。

## 五、常见问题

**`ModelStorageSkill.Save` 返回 false？**

确认 `MainFrameWork` 已初始化，并且场景中的 `MainFrameWork` 对象挂有 `PMR_StorageSystem`。

**读取后数据没有变化？**

确认读取时传入的是框架当前管理的 Model 实例，并检查 JSON 后端是否使用了公开字段或其他 `JsonUtility` 支持的字段。

**改了 Model 类型名称后读不到旧存档？**

使用固定的 key，不要依赖默认的类型名称 key：

```csharp
storage.Save("player_progress_v1", StorageBackend.Json);
```

## 许可证

详见框架根目录的 [LICENSE](../../LICENSE)。
