# PMR Skill Catalog

All entry paths are relative to the `pmr_-framework` root. The Skill table contains installed entries only; verify the chosen file before loading it. Official-package availability is separate from local Skill availability. For new-game planning or missing capabilities, route read-only official-package discovery to `pmr-package-ai` even when the user has not named a package. Newly installed modules own their domain Skills and can be discovered from `Modules/*/Skills/*/SKILL.md` frontmatter without loading every Skill.

| Skill | Use when | Do not use when | Entry |
| --- | --- | --- | --- |
| `skill-bus` | Classifying a PMR task, locating Skills, or updating routing | The target Skill is already explicitly selected and no catalog change is needed | `Skills/skill-bus/SKILL.md` |
| `pmr-framework` | Planning a new game or substantial feature, user decision points, delivery cleanup, Unity module structure, or core PMR lifecycle/registration and cross-module flows | A local fix wholly owned by one installed optional module | `Skills/pmr-framework/SKILL.md` |
| `pmr-editor-toolkit` | PMR inspectors, data windows, GraphView bases, node/port authoring, optional custom blackboards or editor host APIs | Runtime UI, module behavior, or structured automation | `Skills/pmr-editor-toolkit/SKILL.md` |
| `pmr-addressables` | Resource file browsing/import, path-based loading, isolated internal resource routing, or module-owned Slot loading | Other modules' direct Addressables calls or general package installation | `Modules/PMR_Addressables/Skills/pmr-addressables/SKILL.md` |
| `pmr-prefab` | Creating, organizing, or reviewing non-UI PMR Prefab hierarchies, responsibility groups, node names, or nested Prefabs | UI Prefabs, panels, Canvas internals, or visual art direction alone | `Skills/pmr-prefab/SKILL.md` |
| `pmr-package-ai` | Official/local capability discovery during planning, choosing a missing module, package installation/import/update, catalog sync or guarded uninstall | Manual package-manager window design or runtime module lifecycle work | `Skills/pmr-package-ai/SKILL.md` |
| `pmr-debug-ai` | AI needs structured inspection of PMR Systems, events, or Models | Changing lifecycle/registration behavior or designing Debug editor windows | `Skills/pmr-debug-ai/SKILL.md` |
| `pmr-cli-ai` | AI needs to discover, execute, undo or poll CLI Commands or EditorCommands, or edit their path mappings through MCP | Read-only System/Model/event inspection or implementing CLI internals | `Skills/pmr-cli-ai/SKILL.md` |
| `skill-accumulator` | Creating, refining, validating, cataloging, or extracting durable knowledge into PMR Skills | Recording transient task state, unverified guesses, raw logs, or one-off implementation details | `Skills/skill-accumulator/SKILL.md` |

## Discover Optional Capabilities

For capabilities without an installed Skill, use `pmr-package-ai` and `list(scope="official", query=...)`. These are search terms, not fabricated package IDs or promises of availability. Resolve exact IDs and dependencies from the returned records; load the module's actual Skill only after installation. Keep this table separate from the installed-Skill table.

| Needed capability | Official registry search | Implementation guidance |
| --- | --- | --- |
| UI panels, PMR_UI, UIKit, panel registration | `UI` | Evaluate official PMR UI before a custom panel solution |
| Audio playback, pooling and playlists | `Audio` | Read the installed audio module Skill |
| Save data and persistence | `Save`, `Storage` | Check the registry's current module name and backend contract |
| Typed configuration tables and spreadsheet import | `Matrix`, `Excel` | Select the actual installed table/import workflow |
| HTTP, WebSocket, rooms or platform networking | `Net`, `Room`, `Steam` | Match the transport and ownership to the request |

## Routing Examples

| Request | Route |
| --- | --- |
| 帮我按 PMR 风格实现一个小游戏 | `pmr-framework` → `references/game-development-workflow.md`, with `pmr-package-ai` discovery before implementation |
| 新游戏的 UI 模块未安装 | `pmr-package-ai` → official UI lookup → user module choice → installed module Skill |
| 清理本次任务的场景生成和验证菜单 | `pmr-framework` → `references/game-development-workflow.md` |
| Add a new PMR System | `pmr-framework` |
| 梳理、拆分或验证核心/模块程序集归属与 asmdef 引用 | `pmr-framework` → `references/assemblies.md` |
| 制定或执行 Unity 多模块、多 System 结构规范，组织脚本、Prefab、SO 配置、场景挂载和跨模块流程 | `pmr-framework` → `references/code-structure.md` |
| Add HTTP/WebSocket, room networking or platform transport support | `pmr-package-ai` → capability discovery → matching installed module Skill |
| Change framework registration used by a network module | `pmr-framework` → matching installed module Skill, or `pmr-package-ai` if missing |
| Build an Inspector with tabs or a searchable asset tree editor | `pmr-editor-toolkit` |
| 通过逻辑通道管理资源、同步 Group 或使用映射加载资源 | `pmr-addressables` |
| Build or extend BaseGraph windows, node/port contracts or an optional custom blackboard | `pmr-editor-toolkit` |
| 一句话生成游戏后补齐数据驱动，或按关卡/战斗/背包等游戏系统模块制作编辑器 | `pmr-framework` → `references/game-development-workflow.md` → `pmr-editor-toolkit`; discover table packages through `pmr-package-ai` when relevant |
| 制作或整理 PMR 风格的非 UI Prefab，按脚本、视觉、物理、效果和嵌套 Prefab 分组 | `pmr-prefab` |
| Find or install an unavailable PMR module | `pmr-package-ai`; distinguish official availability from installation and resolve the module choice before a fallback |
| Develop PMR business code outside the framework folder | `skill-bus`, then `pmr-framework` or the matching installed module Skill |
| Inspect or install PMR module packages through AI | `pmr-package-ai` |
| Use the MCP tool for framework/module updates | `pmr-package-ai` |
| Consolidate Unity MCP tools into action groups | `pmr-package-ai` → discover Unity MCP → load its module-owned Skill when installed |
| Inspect live Systems, events, or Models | `pmr-debug-ai` |
| Discover or invoke registered console commands through MCP | `pmr-cli-ai` |
| Inspect/register a UI panel or organize UI Prefab hierarchy | `pmr-package-ai` → official UI discovery if missing → installed UI Skill |
| Create configuration tables, import spreadsheets, or maintain existing Matrix assets | `pmr-package-ai` → installed module discovery → matching table/import Skill |
| List available PMR Skills | `skill-bus` |
| Turn a repeated PMR workflow into a Skill | `skill-accumulator`, plus `pmr-framework` when domain verification is needed |
| Update Skill instructions after a lifecycle change | `pmr-framework` then `skill-accumulator` |
