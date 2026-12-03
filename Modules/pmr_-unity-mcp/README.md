# Unity MCP

[中文](./README_CN.md)

Editor module for PMR Framework. It runs a local MCP server inside the Unity Editor so DeepSeek Harness, Claude Code, Cursor, Grok, LM Studio, Windsurf, Codex, VS Code Copilot, and other MCP clients can operate the current project.

Editor-only. Nothing is added to player builds.

Describe a game in one sentence and an AI assistant can create scenes, write scripts, enter Play Mode, simulate input, capture screenshots, and inspect compile errors through the built-in tools.

## Editor Menu

All windows live under `PMR_Framework > PMR_MCP`, as a first-class module item next to UI and other PMR modules. Supports Unity 2022.3 and Unity 6.

| Menu | Purpose |
|------|---------|
| `PMR_Framework > PMR_MCP > MCP 服务器` | Start / stop the server, inspect status and recent activity, one-click client setup |
| `PMR_Framework > PMR_MCP > MCP 设置` | `execute_code` safety defaults and plugin debug logging |
| `PMR_Framework > PMR_MCP > 项目技能` | Install `unity-mcp-workflow` for the current project |
| `PMR_Framework > PMR_MCP > 工具暴露` | Edit which tools `core` and `full` expose |
| `PMR_Framework > PMR_MCP > 检查更新` | Check for updates based on the install source |

## 1. Install

Keep the module at:

```
Assets/pmr_-framework/Modules/pmr_-unity-mcp/
```

You can also import or update it from the package manager:

`PMR_Framework > 模块 > 包管理器`

## 2. Start the Server

1. Open `PMR_Framework > PMR_MCP > MCP 服务器`.
2. Start the server. Default endpoint: `http://127.0.0.1:8765/`.
3. Local settings are stored in `UserSettings/PMRMcpSettings.json`.

Direct in-process HTTP is the default transport. If you need stronger continuity across script recompiles or Play Mode domain reloads, enable **Experimental Broker Mode** in the MCP Server window. It starts a tiny local broker with Unity's bundled Mono, keeps the same port, and does not require a client config change.

The default tool profile is `core`, which exposes focused tools: `execute_code`, `test_connection`, play mode, input simulation, screenshots, performance, logs, compilation, object location, component editing, selection / prefab stage, and `execute_menu_item` as a fallback. Switch to `full` in the MCP Server window for all registered tools, or open Tool Exposure to edit the lists.

## 3. Configure an AI Client

Use **One-Click MCP Configuration** in the MCP Server window first. Pick a client and click **Configure**. For DeepSeek Harness, Claude Code, Cursor, Codex, and Grok, **Configure + Skills** also installs the default project workflow skill.

Each person runs configuration on the computer running their Unity Editor. Default locations resolve from that computer's user home and environment, without a developer username, Unity installation path, or project drive. All file-based targets provide **Config file / Choose file** to select a custom location (LM Studio uses its official add link). Overrides stay in local EditorPrefs per project and client; **Reset automatic path** restores discovery. **Copy configuration** supports manual/custom installations. Generated endpoints use the running server's port, or the configured port when stopped; configure again after changing ports. Shared projects need neither personal config paths nor API keys.

Project skills can also be installed from **项目技能** for supported platforms.

If you prefer to edit config files by hand, use the examples below. The URL must match the port shown in the MCP Server window.

<details>
<summary>DeepSeek Harness (dsh)</summary>

Install [DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness), start Unity's MCP server, then select **DeepSeek Harness → Configure**. This writes `~/.dsh/cordis.patch.yml`, or `$DSH_HOME/cordis.patch.yml` when Unity inherits `DSH_HOME` (including `~/` expansion). If only your terminal has that variable, choose the actual file in Unity. Choose `$DSH_HOME/profiles/<name>/cordis.patch.yml` instead to configure one profile.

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

This native Cordis patch uses the official Streamable HTTP client without Python, bridge scripts, or absolute executable paths. It leaves the MCP manager's other servers intact. Reconfiguration replaces only the PMR marker block and backs up existing changed files to the adjacent `cordis.patch.yml.pmr.bak`. Ordinary block lists, empty lists (`[]`), and empty files are supported; flow-style compositions, multiple documents, or broken PMR markers are refused without writing. For those cases, copy the snippet into a separate file and start `dsh web --patch <file>`. Merge an existing manual `pmr` server first to avoid duplicate registration.

Start or restart `dsh web` (or `npx @deepseek-ai/dsh web`), select the Unity project workspace, and call `mcp__pmr__test_connection` or `mcp__pmr__unity_scene` with `action="get_scene_info"`. PMR's tool API is unchanged.

**Configure + Skills** installs `<UnityProject>/.dsh/skills/pmr-unity-mcp-workflow/SKILL.md`. Harness's default filesystem provider finds the project from the nearest `.git` ancestor, otherwise the working directory. If this differs from the Unity root, add this project's `.dsh/skills` to the provider's `customSkillDirs`. Project skills can be shared in Git; generate user connection settings on each machine. The loopback endpoint requires Harness and Unity to run in the same host network environment.

Format references: [MCP client](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/mcp/mcp-client/README.md), [profile patches](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/boot/app-boot/README.md).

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

LM Studio's `mcp.json` location varies by version and platform. Prefer **Program > Install > Edit mcp.json** in LM Studio. One-click Configure opens the official `lmstudio://add_mcp` link and only updates an existing config file; it does not create a guessed path.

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

Writes `[mcp_servers.pmr]` into `~/.grok/config.toml` (or `$GROK_HOME/config.toml` when `GROK_HOME` is set). Restart Grok or press `r` in `/mcps` to reload.

```toml
[mcp_servers.pmr]
url = "http://127.0.0.1:8765/"
```

</details>

<details>
<summary>Windsurf</summary>

Use the same JSON as Cursor unless your local Windsurf version requires a different format.

</details>

## 4. Verify the Connection

Try a few safe requests first:

- Call `test_connection`. Unity returns `PMR.txt` verbatim as plain text (no JSON wrapper). Ask the AI to display it unchanged in a code block to preserve the file's line breaks and spacing.
- Call `unity_scene` with `action="get_scene_info"` and tell me which scene is open.
- Read `unity://project/context` and summarize the current editor state.
- Use `execute_code` to return the active scene name.

If those work, the server, resources, and code execution tool are connected. Then let the assistant change the scene.

## 5. Notes

- Editor-only. No runtime components are added to player builds.
- Default listen address is `http://127.0.0.1:8765/`. If that port is already taken, the MCP Server window and Unity Console warn you so you can stop the other process or pick a different port.
- Local settings live in `UserSettings/PMRMcpSettings.json`.
- `execute_code` safety checks and the stricter filesystem guard are on by default in **MCP 设置**. They block obvious destructive snippets, broad `System.IO` writes, raw file streams, absolute paths, user/system directories, and `../` traversal. This is not a full sandbox. A single call can still override with `safety_checks`.
- Plugin debug logging is off by default and can be enabled in **MCP 设置**. Warnings and errors always go to the Unity Console.
- Exposed MCP tools run as soon as the client calls them. There is no per-call approval prompt.
- **检查更新** follows the install source: Git installs are re-pulled; `.unitypackage` installs download and import the latest package.

## 6. `execute_code`

For PMR tasks, including game code outside the framework folder, first read the framework's `AGENTS.md` and `Skills/skill-bus/SKILL.md`. The bus selects the matching installed domain Skill. Generated project instructions and workflow Skills use this same entry; re-run **项目技能** or **Configure + Skills** to refresh an existing installation.

Prefer the exposed PMR domain tool (`pmr_debugger`, `pmr_cli`, `pmr_package`, `pmr_ui_ai`), then a dedicated `unity_*` action or `editor_use`. Use `execute_code` for uncovered operations or complex orchestration. This order applies to both `core` and `full`; check `tools/list` for actual availability. A missing or disabled tool must be reported, not bypassed through code or direct asset writes. Keep safety checks enabled and follow the domain API's preflight, revision, polling and Undo contract. Inspect current state before retrying an interrupted write.

`execute_code` compiles a C# snippet through a Roslyn-first in-memory flow and runs it on the editor thread. It gets Unity Editor and runtime APIs without writing files under `Assets/` by default.

- **No project footprint** — Unity's bundled Roslyn csc compiles in memory. The snippet itself does not write under `Assets/` and does not force a domain reload. A reload still happens if the snippet, or a file edit that arrived just before the call, changes scripts.
- **Project assemblies resolve** — The compiler runs outside the project directory. References such as `Library/ScriptAssemblies/*.dll` are turned into absolute paths before the response file is written. Leaving them relative fails every snippet with `CS0006` (`Metadata file 'Library/ScriptAssemblies/*.dll' could not be found`).
- **Editor stays responsive during compile** — Roslyn csc runs off the Unity main thread. The compiled snippet still executes on the editor thread.
- **Editor-ready before run** — Each call yields a frame, then refreshes the AssetDatabase unless Unity is already compiling or importing, and waits for pending compilation so external file edits are picked up without a separate `request_recompile`.
- **Auto-Undo + structured logs** — Prefer `IPMRCommand` with the injected `ExecutionContext`. Created / modified / destroyed objects join editor Undo, and the changelog is returned to the agent.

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

The response includes `{ logs, created, modified, destroyed, returnValue }`. The legacy `public static string Run()` template still works for one-off inspection.

Prefer a dedicated tool for a single component field, a selection change, or anything already covered. Use `execute_code` for multi-step orchestration or queries that would otherwise become a long chain of small calls.

## 7. Built-in Tools

Related operations now share an MCP tool with an `action` parameter. All operation parameters remain sibling fields:

```json
{"name":"unity_scene","arguments":{"action":"open_scene","path":"Assets/Scenes/Main.unity"}}
{"name":"unity_game_object","arguments":{"action":"get_hierarchy"}}
```

Use each group's action enum and parameter descriptions from `tools/list`. Specialized entry points such as `execute_code`, `test_connection`, `editor_use`, `pmr_cli`, `pmr_debugger`, and `pmr_package` remain standalone. The table maps group tools to actions. Legacy direct names remain callable for existing clients but are omitted from discovery. Tool Exposure still selects individual operations; only allowed actions are grouped for export. Uninstalled optional modules contribute no actions.

`pmr_cli` also edits tagged EditorCommand path-mapping SOs shared with the CLI window: use `mapping_get` with `command="ToolBarUse"`, then `mapping_set` with `mapping_alias` / `mapping_path`, or `mapping_remove` with `mapping_alias`. Pass the returned `data.pathMappingConfigs[0].revision` as `expected_revision` to protect intervening human edits. `MAPPING_CONFLICT` returns current mappings without writing. Single-entry edits preserve other aliases, save the asset and use Unity Edit/Undo; they do not execute commands or require GM/Play Mode. See the framework's `Skills/pmr-cli-ai/SKILL.md` for the full workflow.


`full` exposes all registered tools; `core` exposes a focused selection, including `pmr_package` for PMR framework and module updates.

| Category | MCP tool | Actions |
|----------|----------|---------|
| **GameObject** | `unity_game_object` | `create_primitive`, `create_game_object`, `delete_game_object`, `find_game_objects`, `get_game_object_info`, `set_transform`, `duplicate_game_object`, `rename_game_object`, `set_parent`, `add_component`, `set_tag_and_layer`, `set_active` |
| **Hierarchy** | `unity_game_object` | `get_hierarchy` |
| **Components** | `unity_component` | `get_component_properties`, `list_components`, `set_component_property`, `set_component_properties` |
| **Scripts** | `unity_script` | `create_script`, `edit_script`, `patch_script` |
| **Assets** | `unity_asset` | `create_material`, `assign_material`, `find_assets`, `delete_asset`, `rename_asset`, `copy_asset` |
| **Files** | `unity_file` | `read_file`, `write_file`, `search_files`, `list_directory`, `exists` |
| **Scene** | `unity_scene` | `get_scene_info`, `list_scenes`, `save_scene`, `open_scene`, `create_new_scene`, `enter_play_mode`, `exit_play_mode`, `set_time_scale`, `get_time_scale` |
| **Prefabs** | `unity_prefab` | `create_prefab`, `instantiate_prefab`, `unpack_prefab` |
| **UI** | `unity_ui` | `create_canvas`, `create_button`, `create_text`, `create_image` |
| **Animation** | `unity_animation` | `create_animation_clip`, `create_animator_controller`, `assign_animator` |
| **Camera** | `unity_camera` | `get_camera_properties`, `set_camera_projection`, `set_camera_settings`, `set_camera_culling_mask` |
| **Screenshot** | `unity_screenshot` | `capture_game_view`, `capture_scene_view` |
| **Script Execution** | `execute_code` | — |
| **Input Simulation** | `unity_input` | `simulate_key_press`, `simulate_key_combo`, `simulate_mouse_click`, `simulate_mouse_drag` |
| **Performance** | `unity_performance` | `get_performance_snapshot`, `analyze_scene_complexity` |
| **Packages** | `unity_package` | `install_package`, `remove_package`, `list_packages` |
| **PMR Framework and Modules** | `pmr_package` (also exposed by default in `core`) | — |
| **Compilation** | `unity_compilation` | `wait_for_compilation`, `request_recompile`, `get_compilation_errors`, `get_reload_recovery_status` |
| **Editor State** | `unity_editor` | `get_editor_state`, `get_selection`, `set_selection`, `get_prefab_stage`, `get_active_tool`, `set_active_tool`, `get_windows`, `get_tags`, `add_tag`, `remove_tag`, `get_layers`, `add_layer`, `get_build_settings` |
| **Menu Items** | `unity_editor` | `execute_menu_item`, `validate_menu_item` |
| **Editor Methods** | `editor_use` (invoke parameterless methods marked with `[ContextMenu("...")]` or `[CreateMenu("...")]`) | — |
| **Visual Feedback** | `unity_editor` | `select_object`, `focus_on_object`, `ping_asset`, `log_message`, `show_dialog`, `get_console_logs` |

Also included:

- **Prompts** — workflows such as `fix_compile_errors`, `runtime_validation`, and `create_playable_prototype`
- **Resources** — project context, scene summaries, selection, compile errors, console errors, MCP interaction history, plus templates for objects, components, and asset paths

Tools return structured JSON (usually `{success, message, data}`). `pmr_package` uses the package API's `ok/code/message/packages` protocol. Scene objects include a stable `instanceId`; follow-up calls should use `by_id` instead of resolving by name again.

### Update PMR through AI

Call `pmr_package` with flat arguments:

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

Preflight first, then decide whether to pass `confirm:true` and `overwrite:true` after reviewing the target and local edits. Module updates replace the selected workspace; framework updates preserve `Modules`. The tool also supports `status/get/install/import/sync/uninstall`. Use `git_url` for Git imports and echo the exact preflight workspace as `workspace_path` for confirmed uninstall. Compilation, asset refresh, and Play Mode return `editor_busy`.

`download` resolves an exact official catalog ID and downloads/installs its registered Git source into `Modules`; no URL is required. `install` remains compatible. Dependencies are not automatic. Existing packages return `already_installed`; use `update` to replace them.

After `refreshQueued:true`, wait for refresh/compilation and reconnect if necessary. Updating the MCP module itself can reload the connection; inspect current state before retrying an interrupted write. Customized Tool Exposure lists must include `pmr_package` explicitly.

`request_recompile` refreshes assets and waits on the editor thread. A domain reload can still drop that call; it does not sit until the HTTP timeout. After a reload, read `get_reload_recovery_status` instead of sending the same request again. `wait_for_compilation` only waits for a compile that is already running.

## 8. Custom Tools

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

Methods are discovered automatically, converted to snake_case (`spawn_enemies`), and exposed over MCP with JSON Schema.

## Architecture

```
MCP Server (HTTP JSON-RPC 2.0)
    └─ MCPRequestHandler
        └─ MCPExecutionBridge
            └─ FunctionInvokerController
                └─ Tool Functions
```

```
External AI client → HTTP → MCPRequestHandler → MCPExecutionBridge → FunctionInvokerController → tool method
```

## Requirements

- Unity 2022.3 or later
- PMR Framework
- .NET / Mono with `Newtonsoft.Json`

## License

[MIT](LICENSE)
