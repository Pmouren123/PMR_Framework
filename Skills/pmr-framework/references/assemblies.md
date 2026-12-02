# PMR 程序集归属

以 `.asmdef` 和 Unity `CompilationPipeline` 的结果为准。命名空间、模块 JSON、目录名称和 `autoReferenced` 都不能代替显式程序集引用。

## 运行时

下表中的“全平台”表示 asmdef 未额外限制平台，不代表已完成每个平台的运行验证。

| 程序集 | 源码范围 | 平台 | 直接引用 | 边界用途 |
| --- | --- | --- | --- | --- |
| `PMRFramework` | `Base`（排除 `Base/Editor`，包含 `Base/Graphs`）、`Core`、`Interfaces`、`AttributeRegistration`、`Utilities`、`CLIRunTimeCore`、根目录 AssemblyInfo | 全平台 | Addressables、ResourceManager、uGUI、TMP | 框架生命周期、注册、基础设施及完整内置 CLI；不包含可选模块源码 |
| `PMR.Audio` | `Modules/pmr_-audio/Runtime` | 全平台 | PMRFramework、Addressables、ResourceManager | 音频加载、播放、配置和组件 |
| `PMR.UI` | `Modules/pmr_-ui/Runtime`，排除 InputSystem 子程序集 | 全平台 | PMRFramework、uGUI | 面板、装饰器、排序和 UI 路由 |
| `PMR.UI.InputSystem` | UI 的 `Runtime/InputSystem` | Input System 已安装且启用 | PMRFramework、PMR.UI、Unity.InputSystem、uGUI | 可选输入系统适配，不反向引用到 PMR.UI |
| `PMR.Storage` | `Modules/pmr_-storage/Runtime` | 全平台 | PMRFramework | 存储契约、System、后端和 Model 装饰器 |
| `PMR.RoomNet` | `Modules/pmr_-room-net/Runtime` | 全平台 | PMRFramework | LAN、Punch、房间、生成、同步和网络序列化 |
| `PMR.ProjectMatrix` | `Modules/unity-project-matrix/Runtime` | 全平台 | PMRFramework、Addressables、ResourceManager | 矩阵二进制、查询和加载；现有 SO 作者类型继续由 UNITY_EDITOR 排除出 Player |
| `PMR.SteamNet` | SteamNet 的 `Runtime`，排除 SDK 子程序集 | 全平台 | PMRFramework、PMR.RoomNet | 无 SDK 的 Provider、传输契约和回环适配 |
| `PMR.SteamNet.SteamworksNET` | SteamNet 的 `Runtime/SteamworksNET`，排除 Editor | Editor / 桌面，受 SDK 符号约束 | PMRFramework、PMR.RoomNet、PMR.SteamNet、Steamworks.NET | 原生 Steam SDK 接入 |
| `PMR.SteamNet.Facepunch` | SteamNet 的 `Runtime/Facepunch` | Editor / 桌面，显式启用 | PMRFramework、PMR.SteamNet；SDK 引用由安装版本配置 | 独立的可选 Facepunch 适配 |

Audio 和 Project Matrix 的 `PMR_ADDRESSABLES` 分别由自己的 `versionDefines` 定义；编译符号不会从引用的 PMRFramework 继承。

## 编辑器、示例与测试

以下 Editor 程序集均只面向 Editor。保留已有名字，避免给下游项目制造额外重命名迁移。

| 程序集 | 源码范围 | 直接引用与用途 |
| --- | --- | --- |
| `PMRFrameworkEditor` | 框架 `Editor`，及通过 `.asmref` 接入的 `Base/Editor` | PMRFramework；公共编辑器基类、工具、调试、CLI 和包管理，不引用可选模块 |
| `PMR.Audio.Editor` | Audio `Editor` | PMR.Audio、PMRFramework、PMRFrameworkEditor、Addressables 运行时及编辑器 API |
| `PMRUIEditor` | UI `Editor`，排除 MCP | PMR.UI、PMRFramework、PMRFrameworkEditor、uGUI、TMP |
| `PMRUIEditor.MCP` | UI `Editor/MCP` | PMRUIEditor、PMR.UnityMCP.Editor、PMRFramework、PMRFrameworkEditor；显式桥接两个可选工具 |
| `PMRStorageEditor` | Storage `Editor` | PMR.Storage、PMRFramework、PMRFrameworkEditor |
| `PMRRoomNetEditor` | RoomNet `Editor` | PMR.RoomNet、PMRFramework、PMRFrameworkEditor |
| `PMRProjectMatrixEditor` | Project Matrix `Editor` | PMR.ProjectMatrix、PMRFramework、PMRFrameworkEditor、Addressables 运行时及编辑器 API |
| `PMR.SteamNet.Editor` | SteamNet `Editor` | PMR.SteamNet、PMR.RoomNet、PMRFramework；无 SDK 自检 |
| `PMR.SteamNet.SteamworksNET.Editor` | SDK 适配的 `Editor` | PMRFramework、PMRFrameworkEditor、PMR.SteamNet、SDK 适配程序集和 Steamworks.NET；受 SDK 符号约束 |
| `PMRExcelEditor` | Excel `Editor` | PMRFramework；显式预编译引用 EPPlus.dll |
| `PMR.UnityMCP.Editor` | Unity MCP `Editor`，排除 Optional 子程序集 | PMRFramework、PMRFrameworkEditor |
| `PMR.UnityMCP.Editor.UGUI` | MCP 的 `Editor/Optional/UGUI` | MCP 主程序集、PMRFramework、PMRFrameworkEditor、uGUI；受包符号约束 |
| `PMR.UnityMCP.Editor.InputSystem` | MCP 的 `Editor/Optional/InputSystem` | MCP 主程序集、PMRFramework、PMRFrameworkEditor、Unity.InputSystem；受输入系统及包符号约束 |
| `PMR.Audio.Tests` | Audio `Tests/Editor` | PMR.Audio、PMR.Audio.Editor、PMRFramework、Addressables、ResourceManager 和 Unity Test Framework；不自动引用 |
| `PMRRoomNetExample` | RoomNet `Example/Scripts` | PMR.RoomNet、PMRFramework、Unity.InputSystem；全平台示例，实际支持取决于引用包 |

Excel 的 EPPlus 插件设置为 Editor-only、Explicitly Referenced；仅 `PMRExcelEditor` 通过 `overrideReferences` / `precompiledReferences` 引用，不进入核心、其他模块或 Player。

`Tests~` 中的 .NET harness 和手动 Unity 检查源码均被 Unity 忽略，不属于上述程序集。

## 引用方向

箭头表示“引用”。所有核心和模块都遵守同一方向，不新增友元程序集或将内部生命周期 API 改为公开来规避边界。

```mermaid
flowchart LR
    Game[项目业务程序集] --> Modules[实际使用的模块 Runtime]
    Game --> Core[PMRFramework]
    Modules --> Core
    Steam[PMR.SteamNet] --> Room[PMR.RoomNet]
    Room --> Core
    ModuleEditor[模块 Editor / Tests] --> Modules
    ModuleEditor --> CoreEditor[PMRFrameworkEditor]
    CoreEditor --> Core
    Excel[PMRExcelEditor] --> EPPlus[EPPlus.dll / Editor-only]
```

`CLIRunTimeCore`、会话、命令调用器以及 `CLIRuntimeHelper` 全部属于 `PMRFramework/CLIRunTimeCore`。UI 只消费公共 API，不创建 `PMR.UI.CLI`，也不复制 Helper。

## 接入与迁移

1. 更新模块和其 asmdef、`.meta`；不移动或重新生成既有脚本 `.meta`。核心及原有 Editor / SDK 程序集名称保持不变。
2. 自定义业务 asmdef 在 `PMRFramework` 之外显式引用实际使用的模块，例如面板代码加 `PMR.UI`，存档代码加 `PMR.Storage`。代码直接使用 TMP、Button、Addressables 或 Input System 类型时，再加其直接引用。`autoReferenced: true` 只帮助预定义程序集，不让自定义 asmdef 自动获得传递引用。
3. Steam 调用若直接使用 RoomNet 类型，同时引用 `PMR.RoomNet` 和 `PMR.SteamNet`。SDK 类型继续留在受平台/符号约束的适配程序集。
4. Module JSON 的 `codeAssembly` 必须填写 `codeType` 实际所属程序集；它是编辑器元数据，不是运行时开关。Project Matrix 的编辑器入口仍填写 `PMRProjectMatrixEditor`。
5. 预编译业务 DLL 需要重新编译。自行保存的程序集限定类型名、反射字符串或 BinaryFormatter 数据需按其实际类型迁移；保留 MonoScript GUID 不会自动重写这些字符串。
6. Project Matrix 的 version-2 旧表二进制继续可读，解码器仅兼容已知的 `PMRFramework` 表类型标识；新导出使用新程序集名。已有源资产中 Matrix 标量及数组单元格的旧类型名由模块内解析器兼容。升级后的新导出应搭配升级后的运行时。

## 验证

- 在 Unity 里运行 `Tests~/Assemblies/AssemblyOwnershipChecks.cs` 的 `Run()`：读取真实 Editor / Player 编译图，验证源码归属、无环依赖、核心隔离、CLI 和 EPPlus 归属。可将文件内容直接传给 MCP `execute_code`。
- 运行 `Modules/unity-project-matrix/Tests~/ProjectMatrixAssemblyMigrationChecks.cs` 的 `Run()`：验证拆分前真实二进制、类型检查和旧单元格类型名。
- 外部修改后请求重编译并等待域重载，检查 Unity 编译错误。需要验证 Player 编译时使用 `PlayerBuildInterface.CompilePlayerScripts`，输出到项目 `Temp`；这不等于已完成可执行程序、IL2CPP 或真机验证。
- Steam SDK 适配没有安装对应 SDK 时仍保持禁用。不要为通过主项目编译而启用未安装的 SDK。
