# Unity MCP

[English](./README.md)

PMR Framework 的编辑器模块。在 Unity Editor 里跑一个本地 MCP 服务器，让 DeepSeek Harness、Claude Code、Cursor、Grok、LM Studio、Windsurf、Codex、VS Code Copilot 等 AI 助手直接操作当前项目。

仅 Editor。不会进最终包。

一句话描述你的游戏，AI 可以通过本模块的内置工具创建场景、写脚本、进 Play Mode、模拟输入、截图和检查编译错误。

## 编辑器菜单

面板作为独立模块挂在 `PMR_Framework > PMR_MCP` 下，和 UI 等模块并列。兼容 Unity 2022.3 和 Unity 6。

| 菜单 | 作用 |
|------|------|
| `PMR_Framework > PMR_MCP > MCP 服务器` | 启动 / 停止服务器、看状态和近期活动、一键配置客户端 |
| `PMR_Framework > PMR_MCP > MCP 设置` | `execute_code` 安全默认值、插件 debug 日志 |
| `PMR_Framework > PMR_MCP > 项目技能` | 给当前项目安装 `unity-mcp-workflow` |
| `PMR_Framework > PMR_MCP > 工具暴露` | 编辑 `core` / `full` 各自暴露哪些工具 |
| `PMR_Framework > PMR_MCP > 检查更新` | 按 PMR 模块声明检查版本，安装交给统一包管理器 |

## 一、安装

作为 PMR 模块放在：

```
Assets/pmr_-framework/Modules/pmr_-unity-mcp/
```

也可以用包管理器导入或更新：

`PMR_Framework > 模块 > 包管理器`

## 二、启动服务器

1. 打开 `PMR_Framework > PMR_MCP > MCP 服务器`。
2. 启动服务。默认地址 `http://127.0.0.1:8765/`。
3. 本地设置保存在 `UserSettings/PMRMcpSettings.json`。

默认传输是进程内 Direct HTTP。脚本重编译或进 Play Mode 触发域重载时，如果想尽量保住客户端连接，在 MCP 服务器窗口打开 **Experimental Broker Mode**。它会用 Unity 自带 Mono 起一个很小的本地 broker，端口不变，客户端配置不用改。

默认用 `core` 工具集，减少 AI 客户端的工具噪音。`core` 默认暴露高频工具，覆盖 `execute_code`、`test_connection`、运行模式、输入模拟、截图、性能、日志、编译、对象定位、组件编辑、选中 / Prefab Stage，以及 `execute_menu_item` 兜底。需要全部已注册工具时，在 MCP 服务器窗口切到 `full`，或打开「工具暴露」细调。

## 三、配置 AI 客户端

### 多 agent 并发调用

多个客户端可同时提交请求，无需在客户端轮询抢占端口。Direct HTTP 与 Broker backend 最多同时处理 32 个请求，并按各自 JSON-RPC ID 返回结果；握手和目录查询可在后台响应，已审计的同步状态查询会切到 Unity 主线程的短查询队列，异步操作等待期间仍可读取状态。

场景、Prefab、AssetDatabase 及其他资源操作请求进入线程安全 `ConcurrentQueue<WorkItem>`：队列保存资源路径、对象 ID、参数快照和操作委托，出队后才在主线程解析 Unity 对象。一次异步资源操作实际结束后才释放写入槽，不在线程池直接操作 Unity 资源。同一请求内的一组操作不会与其他资源请求交错；多个独立请求组成的编辑流程没有事务隔离，依赖上一结果时仍应等待返回后再提交下一步。

请求超时或 transport 停止会取消尚未开始的队列项；已经开始的同步 Unity 调用无法强制中断。`execute_code` 的编译完成后还会检查取消状态，避免客户端超时后执行迟到代码。单纯关闭 TCP 连接不保证立即取消，取消仍受服务端 deadline 约束。32 个槽全部占用时后续请求等待容量。

重载后，Broker 仅重试安全查询；已派发的写请求返回 `EDITOR_RELOADED`、`outcome_unknown=true`、`retry_safe=false`，不凭工具名匹配其他请求的恢复结果，不自动重放副作用。Direct HTTP 重载时连接仍可能取消。独立 Broker 可执行文件已经运行时不会自动替换其版本，修改 broker 源码后需在队列排空时重启服务器/Broker；普通 backend 改动随脚本重载生效。

源码回归与真实 Unity 只读并发验证见项目根目录 `Tests/McpConcurrency/README.md`。

优先用 MCP 服务器窗口里的 **一键 MCP 配置**。选客户端后点 **配置**。DeepSeek Harness、Claude Code、Cursor、Codex、Grok 还可以点 **配置 + 技能**，同时装上默认的项目级工作流 skill。

每个人在自己运行 Unity 的电脑上执行这一步。默认路径从当前用户和系统环境生成，不依赖开发者用户名、Unity 安装目录或项目盘符。除 LM Studio 使用官方添加链接外，客户端都可通过 **配置文件 / 选择文件** 指定当前电脑的实际配置位置；该选择仅保存在当前电脑的 EditorPrefs，并按项目和客户端区分。**恢复自动路径** 重新使用默认位置；**复制配置** 可用于手动配置或自定义安装。连接地址采用当前服务器端口（尚未启动时采用设置端口），变更端口后需重新配置。共享项目时不需要共享个人配置路径或 API Key。

项目级技能也可以单独打开「项目技能」，给支持的平台安装 `unity-mcp-workflow`。

更想手改配置文件时，参考下面示例。地址要和 MCP 服务器窗口里实际监听的端口一致。

<details>
<summary>DeepSeek Harness (dsh)</summary>

安装 [DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness)，在 Unity 启动 MCP 后，选择 **DeepSeek Harness → 配置**。默认写入 `~/.dsh/cordis.patch.yml`；Unity 进程继承了 `DSH_HOME` 时改用 `$DSH_HOME/cordis.patch.yml`，支持 `~/`。如果只在终端设置了 `DSH_HOME` 而 Unity 没有继承，请在面板选择实际文件。也可选择 `$DSH_HOME/profiles/<name>/cordis.patch.yml`，仅为指定 profile 配置。

```yaml
# BEGIN PMR Unity MCP
- insert:
    - id: pmr-unity-mcp
      name: '@deepseek-ai/dsh-mcp-client'
      config:
        serverName: pmr
        transport: streamable-http
        url: 'http://127.0.0.1:8765/'
# END PMR Unity MCP
```

这是 Harness 原生 Cordis patch，采用官方 `dsh-mcp-client` 的 Streamable HTTP 连接，不需要本机 Python、桥接脚本或绝对可执行文件路径，也不会替换 MCP manager 的其他服务器列表。重复配置只更新 PMR 标记块；已有文件修改前备份为同目录的 `cordis.patch.yml.pmr.bak`。可合并普通 YAML 列表、空列表 `[]` 或空文件，保留其他内容；复杂 flow 格式、多文档或破损 PMR 标记会拒绝写入。此时可复制配置到独立文件，用 `dsh web --patch <文件路径>` 加载。已有手动 `pmr` 服务器需先合并，避免同名注册。

启动或重启 `dsh web`（也可 `npx @deepseek-ai/dsh web`），选择 Unity 项目的 workspace。在 Harness 调用 `mcp__pmr__test_connection`，或调用 `mcp__pmr__unity_scene` 并传入 `action="get_scene_info"` 验证。服务端仍是原来的 PMR 工具接口。

**配置 + 技能** 会安装 `<Unity项目>/.dsh/skills/pmr-unity-mcp-workflow/SKILL.md`。Harness 默认技能提供器从最近的 `.git` 祖先确定项目根，没有 `.git` 时使用工作目录；如果与 Unity 根不同，在 Harness 的 `dsh-skill-filesystem` 配置中将该项目的 `.dsh/skills` 加入 `customSkillDirs`。项目技能可以随仓库共享；用户全局连接配置应在每台电脑重新生成。默认 loopback 地址要求 Harness 与 Unity 运行在同一主机网络环境。

格式依据：[MCP client](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/mcp/mcp-client/README.md)、[profile patches](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/boot/app-boot/README.md)。

</details>

<details>
<summary>Claude Code / Claude Desktop</summary>

```json
{
  "mcpServers": {
    "pmr": {
      "type": "http",
      "url": "http://127.0.0.1:8765/"
    }
  }
}
```

</details>

<details>
<summary>Cursor</summary>

```json
{
  "mcpServers": {
    "pmr": {
      "url": "http://127.0.0.1:8765/"
    }
  }
}
```

</details>

<details>
<summary>LM Studio</summary>

LM Studio 的 `mcp.json` 路径会随版本和平台变化。建议在 LM Studio 里用 **Program > Install > Edit mcp.json** 打开当前生效的配置。一键 Configure 会打开官方 `lmstudio://add_mcp` 链接，并且只在已经有配置文件时更新它，不会猜一个路径再创建。

```json
{
  "mcpServers": {
    "pmr": {
      "url": "http://127.0.0.1:8765/"
    }
  }
}
```

</details>

<details>
<summary>VS Code</summary>

```json
{
  "servers": {
    "pmr": {
      "type": "http",
      "url": "http://127.0.0.1:8765/"
    }
  }
}
```

</details>

<details>
<summary>Trae</summary>

```json
{
  "mcpServers": {
    "pmr": {
      "url": "http://127.0.0.1:8765/"
    }
  }
}
```

</details>

<details>
<summary>Kiro</summary>

```json
{
  "mcpServers": {
    "pmr": {
      "type": "http",
      "url": "http://127.0.0.1:8765/"
    }
  }
}
```

</details>

<details>
<summary>Codex</summary>

```toml
[mcp_servers.pmr]
url = "http://127.0.0.1:8765/"
```

</details>

<details>
<summary>Grok</summary>

把 `[mcp_servers.pmr]` 写入 `~/.grok/config.toml`（如果设置了 `GROK_HOME`，则写入 `$GROK_HOME/config.toml`）。重启 Grok，或在 `/mcps` 里按 `r` 重新加载。

```toml
[mcp_servers.pmr]
url = "http://127.0.0.1:8765/"
```

</details>

<details>
<summary>Windsurf</summary>

除非本地 Windsurf 版本要求不同格式，否则直接用和 Cursor 相同的 JSON。

</details>

## 四、验证连接

先在 AI 客户端里试几个安全请求：

- 调用 `test_connection`。Unity 直接返回 `PMR.txt` 原文（纯文本，不套 JSON）；让 AI 用代码块原样展示，保留换行与空格，与 txt 排版一致。
- 调用 `unity_scene`，传入 `action="get_scene_info"`，告诉我当前打开的是哪个场景。
- 读取 `unity://project/context`，总结当前编辑器状态。
- 调用 `execute_code`，返回当前激活场景名。

这些能返回，说明服务器、Resources 和代码执行工具已经连通。然后再让 AI 真正改场景。

## 五、开始前说明

- 这是 **仅限 Editor** 的模块，不会给运行时加组件。
- 服务器默认监听 `http://127.0.0.1:8765/`。端口被占用时，MCP 服务器窗口和 Unity Console 会给出警告，关掉占用进程或换一个端口即可。
- 本地设置在 `UserSettings/PMRMcpSettings.json`。
- `execute_code` 的 safety checks 和更严格的文件系统 guard 默认开启，在「MCP 设置」里改。它会拦明显破坏性片段、宽泛的 `System.IO` 写入、原始文件流、绝对路径、用户 / 系统目录和 `../` 穿越，但不是完整沙箱。单次调用仍可用 `safety_checks` 覆盖。
- 插件 debug 日志默认关，同样在「MCP 设置」里开。Warning 和 Error 始终打到 Unity Console。
- 已暴露的 MCP 工具在客户端调用后直接执行，没有逐次确认弹窗。
- 「检查更新」复用 PMR 模块包管理器：读取 `PMR.UnityMCPModule.json` 的模块版本和 Git 来源，从远端 PMR 模块声明检查版本。MCP 不再请求独立 Releases API，也不直接导入或覆盖模块；更新按钮只打开 PMR 包管理器。

## 六、`execute_code`

PMR 任务先读取框架目录的 `AGENTS.md` 和 `Skills/skill-bus/SKILL.md`，由 Bus 选择已安装的领域 Skill；框架目录外的业务代码也适用。自动生成的项目指引和工作流 Skill 使用同一入口。已有项目重新运行「项目技能」或「配置 + 技能」即可刷新指引。

工具顺序统一为：适用且已暴露的 PMR 专用工具（`pmr_debugger`、`pmr_cli`、`pmr_package`、`pmr_ui_ai`）→ 专用 `unity_*` action 或 `editor_use` → 未覆盖操作或复杂编排使用 `execute_code`。`core` 和 `full` 都遵循这个顺序，以 `tools/list` 为准。工具缺失或被禁用时应报告，不能通过代码或直接改资产绕过。保持安全检查开启，并遵守领域 API 的预检、版本冲突、轮询和撤销契约；写请求中断后先检查状态，再决定是否重试。

`execute_code` 编译一段 C#，走 Roslyn 优先的内存编译，在编辑器线程执行。拿得到 Unity Editor 和 Runtime API，但默认不往 `Assets/` 写文件。

- **零项目落盘** — 优先用 Unity 自带 Roslyn csc，内存编译、内存执行。snippet 自己不往 `Assets/` 写，也不会单独触发 domain reload。如果 snippet 或调用前刚落到磁盘的脚本改了工程，重载还是会发生。
- **项目程序集能解析** — 编译器不在项目目录里跑。`Library/ScriptAssemblies/*.dll` 这类引用会先补成绝对路径再写进响应文件。留成相对路径会让每个 snippet 都报 `CS0006`（`Metadata file 'Library/ScriptAssemblies/*.dll' could not be found`）。
- **编译时编辑器不卡死** — Roslyn csc 在后台线程跑。编译好的 snippet 仍在编辑器线程执行。
- **运行前自动就绪** — 每次调用先让出一帧；若 Unity 没有在编译 / 导入，再刷新 AssetDatabase，并等 pending compilation 结束。外部文件改动会被拾取，不必再调一次 `request_recompile`。
- **自动 Undo + 结构化日志** — 推荐实现 `IPMRCommand`，用注入的 `ExecutionContext`。新建 / 修改 / 销毁的对象进 editor Undo，改动列表回传给 agent。

```csharp
using UnityEngine;
using UnityEditor;
using PMR.UnityMCP.Editor.Tools.Helpers;
using PMR.UnityMCP.Editor.Tools.Scripting;

public class CommandScript : IPMRCommand
{
    public void Execute(ExecutionContext ctx)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ctx.RegisterObjectCreation(go);
        ctx.Log("Created {0}", go.name);
        ctx.ReturnValue = GameObjectSerializer.Describe(go, includeComponents: false);
    }
}
```

返回里带 `{ logs, created, modified, destroyed, returnValue }`。旧模板 `public static string Run()` 仍然可用，适合一次性查询。

单字段改组件、改选中、或者已有专门工具能做的事，优先用专门工具。多步编排、新颖查询、会被拆成一串小调用的场景，再用 `execute_code`。

## 七、内置工具

同类操作现在合并成带 `action` 的 MCP 工具，参数仍放在同一层。例如：

```json
{"name":"unity_scene","arguments":{"action":"open_scene","path":"Assets/Scenes/Main.unity"}}
{"name":"unity_game_object","arguments":{"action":"get_hierarchy"}}
```

以 `tools/list` 中每个分类的 action 枚举和参数说明为准。`execute_code`、`test_connection`、`editor_use`、`pmr_cli`、`pmr_debugger`、`pmr_package` 等专门入口保持独立。下面列的是分类工具及其 action；旧操作名仍可直接调用，便于兼容已有客户端，但不再单独出现在工具列表。工具暴露窗口继续按具体操作勾选，导出时只合并已允许的 action。可选模块未安装时，对应 action 不会出现。

`pmr_cli` 也能编辑带标签的 EditorCommand 路径映射，与 CLI 面板共用同一份 SO：先以 `command="ToolBarUse"` 调用 `mapping_get`，再用 `mapping_set` 和 `mapping_alias` / `mapping_path` 新增或更新单条映射，或用 `mapping_remove` 和 `mapping_alias` 删除。写入时将读取返回的 `data.pathMappingConfigs[0].revision` 传为 `expected_revision`，以检测期间的人工修改；`MAPPING_CONFLICT` 返回当前配置而不写入。修改保留其他名称、保存资产并支持 Unity Edit/Undo，不执行命令，也不需要 GM 或 Play Mode。完整流程见框架的 `Skills/pmr-cli-ai/SKILL.md`。


`full` 暴露全部已注册工具；`core` 默认暴露高频工具，包括用于 PMR 框架和模块更新的 `pmr_package`。

| 分类 | MCP 工具 | action |
|------|----------|--------|
| **游戏对象** | `unity_game_object` | `create_primitive`, `create_game_object`, `delete_game_object`, `find_game_objects`, `get_game_object_info`, `set_transform`, `duplicate_game_object`, `rename_game_object`, `set_parent`, `add_component`, `set_tag_and_layer`, `set_active` |
| **层级** | `unity_game_object` | `get_hierarchy` |
| **组件** | `unity_component` | `get_component_properties`, `list_components`, `set_component_property`, `set_component_properties` |
| **脚本** | `unity_script` | `create_script`, `edit_script`, `patch_script` |
| **资产** | `unity_asset` | `create_material`, `assign_material`, `find_assets`, `delete_asset`, `rename_asset`, `copy_asset` |
| **文件** | `unity_file` | `read_file`, `write_file`, `search_files`, `list_directory`, `exists` |
| **场景** | `unity_scene` | `get_scene_info`, `list_scenes`, `save_scene`, `open_scene`, `create_new_scene`, `enter_play_mode`, `exit_play_mode`, `set_time_scale`, `get_time_scale` |
| **预制体** | `unity_prefab` | `create_prefab`, `instantiate_prefab`, `unpack_prefab` |
| **UI** | `unity_ui` | `create_canvas`, `create_button`, `create_text`, `create_image` |
| **动画** | `unity_animation` | `create_animation_clip`, `create_animator_controller`, `assign_animator` |
| **相机** | `unity_camera` | `get_camera_properties`, `set_camera_projection`, `set_camera_settings`, `set_camera_culling_mask` |
| **截图** | `unity_screenshot` | `capture_game_view`, `capture_scene_view` |
| **脚本执行** | `execute_code` | — |
| **输入模拟** | `unity_input` | `simulate_key_press`, `simulate_key_combo`, `simulate_mouse_click`, `simulate_mouse_drag` |
| **性能分析** | `unity_performance` | `get_performance_snapshot`, `analyze_scene_complexity` |
| **包管理** | `unity_package` | `install_package`, `remove_package`, `list_packages` |
| **PMR 框架与模块** | `pmr_package`（默认 `core` 也暴露） | — |
| **编译** | `unity_compilation` | `wait_for_compilation`, `request_recompile`, `get_compilation_errors`, `get_reload_recovery_status` |
| **编辑器状态** | `unity_editor` | `get_editor_state`, `get_selection`, `set_selection`, `get_prefab_stage`, `get_active_tool`, `set_active_tool`, `get_windows`, `get_tags`, `add_tag`, `remove_tag`, `get_layers`, `add_layer`, `get_build_settings` |
| **菜单项** | `unity_editor` | `execute_menu_item`, `validate_menu_item` |
| **编辑器方法** | `editor_use`（调用 `[ContextMenu("...")]` 或 `[CreateMenu("...")]` 标记的无参方法） | — |
| **可视化反馈** | `unity_editor` | `select_object`, `focus_on_object`, `ping_asset`, `log_message`, `show_dialog`, `get_console_logs` |

另外还提供：

- **Prompts** — `fix_compile_errors`、`runtime_validation`、`create_playable_prototype` 等工作流
- **Resources** — 项目上下文、场景摘要、选择状态、编译错误、控制台错误、MCP 交互记录，以及按对象 / 组件 / 资源路径展开的模板

工具返回结构化 JSON（通常为 `{success, message, data}`）。`pmr_package` 使用包管理 API 的 `ok/code/message/packages` 协议。场景对象带稳定 `instanceId`，后续调用用 `by_id`，不要反复按名字找。

### AI 更新框架与模块

使用 `pmr_package`，参数直接传对象：

```json
{"action":"list","scope":"local"}
{"action":"check_updates","id":"PMR.UI"}
{"action":"update","id":"PMR.UI"}
{"action":"update","id":"PMR.UI","confirm":true,"overwrite":true}
{"action":"list","scope":"official","query":"UI"}
{"action":"download","id":"PMR.UI"}
{"action":"download","id":"PMR.UI","confirm":true}
{"action":"update_framework"}
{"action":"update_framework","confirm":true,"overwrite":true}
```

先预检，再根据目标及本地修改决定是否传入 `confirm:true` 和 `overwrite:true`。模块更新替换对应工作区；框架更新保留 `Modules`。此工具也支持 `status/get/install/import/sync/uninstall`；导入 Git 地址使用 `git_url`，确认卸载时使用预检返回的精确路径作为 `workspace_path`。编译、资源刷新和 Play Mode 期间返回 `editor_busy`。

`download` 按官方目录中的精确包 ID，从注册的 Git 地址下载并安装到 `Modules`，无需 AI 提供地址；`install` 兼容原调用。依赖不会自动安装，已安装包返回 `already_installed`，更新请用 `update`。

收到 `refreshQueued:true` 后等待刷新和编译，必要时重新连接 MCP。更新 MCP 模块自身也会触发重载；写请求中断时先检查当前状态，再决定是否重试。自定义过工具暴露列表的项目需将 `pmr_package` 加入列表。

`request_recompile` 刷新资源，并在编辑器线程上等编译结束。domain reload 仍可能丢掉这次调用，但不会空等到 HTTP 超时。重载之后读 `get_reload_recovery_status`，不要原样重发同一请求。`wait_for_compilation` 只等已经在跑的编译。

## 八、自定义工具

```csharp
using System.ComponentModel;

[ToolProvider("MyTools")]
public static class MyCustomTools
{
    [Description("Spawns enemies at random positions in the scene")]
    public static string SpawnEnemies(
        [ToolParam("Number of enemies to spawn", Required = true)] int count,
        [ToolParam("Prefab path in Assets")] string prefabPath)
    {
        return $"Spawned {count} enemies";
    }
}
```

方法会被自动发现，名字转成 snake_case（`spawn_enemies`），并生成 JSON Schema 暴露给 MCP。

## 架构

```
MCP Server (HTTP JSON-RPC 2.0)
    └─ MCPRequestHandler
        └─ MCPExecutionBridge
            └─ FunctionInvokerController
                └─ Tool Functions
```

```
外部 AI 客户端 → HTTP → MCPRequestHandler → MCPExecutionBridge → FunctionInvokerController → 工具方法
```

## 环境要求

- Unity 2022.3 或更高
- PMR Framework
- .NET / Mono + `Newtonsoft.Json`

## 许可证

[MIT](LICENSE)
