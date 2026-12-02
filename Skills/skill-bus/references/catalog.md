# PMR Skill Catalog

All entry paths are relative to the `pmr_-framework` root. Entries describe installed Skills; verify the chosen file still exists before loading it. Optional modules own their domain Skills so package upgrades carry code and AI guidance together. Newly installed modules can be discovered from `Modules/*/Skills/*/SKILL.md` frontmatter without loading every Skill. For unavailable modules, route explicit package discovery/install requests to `pmr-package-ai`; do not assume their API exists.

| Skill | Use when | Do not use when | Entry |
| --- | --- | --- | --- |
| `skill-bus` | Classifying a PMR task, locating Skills, or updating routing | The target Skill is already explicitly selected and no catalog change is needed | `Skills/skill-bus/SKILL.md` |
| `pmr-framework` | Organizing Unity game modules, scripts/assets, multiple Systems, scene placement or cross-module flows, or reading/changing core PMR lifecycle, Model/System/Event, scenes, registration, configuration or cross-module integration | Work is wholly owned by one installed optional module | `Skills/pmr-framework/SKILL.md` |
| `pmr-editor-toolkit` | Building or refactoring PMR inspectors, hierarchical editor sections, or searchable tree-detail editor windows | Runtime UI, module behavior, or structured automation | `Skills/pmr-editor-toolkit/SKILL.md` |
| `pmr-prefab` | Creating, organizing, or reviewing non-UI PMR Prefab hierarchies, responsibility groups, node names, or nested Prefabs | UI Prefabs, panels, Canvas internals, or visual art direction alone | `Skills/pmr-prefab/SKILL.md` |
| `pmr-package-ai` | AI needs PMR framework/module updates through MCP, structured package discovery, installation, import, catalog sync, or guarded uninstall | Manual package-manager window design or runtime module lifecycle work | `Skills/pmr-package-ai/SKILL.md` |
| `pmr-unity-mcp` | Maintaining installed MCP client configuration (including DeepSeek Harness), tool registry, grouped schemas, dispatch, exposure profiles, or generated client guidance | Using the package update tool alone or generic Unity runtime changes | `Modules/pmr_-unity-mcp/Skills/pmr-unity-mcp/SKILL.md` |
| `pmr-debug-ai` | AI needs structured inspection of PMR Systems, events, or Models | Changing lifecycle/registration behavior or designing Debug editor windows | `Skills/pmr-debug-ai/SKILL.md` |
| `pmr-cli-ai` | AI needs to discover, execute, undo or poll CLI Commands or EditorCommands, or edit their path mappings through MCP | Read-only System/Model/event inspection or implementing CLI internals | `Skills/pmr-cli-ai/SKILL.md` |
| `pmr-project-matrix` | Creating/editing current ProjectMatrixDataSO spreadsheets, typed columns, table directories, binary export or the shared runtime accessor, including AI authoring | Excel workbooks, Grid2D maps, or explicitly requested legacy standalone ProjectMatrix JSON maintenance | `Modules/unity-project-matrix/Skills/pmr-project-matrix/SKILL.md` |
| `pmr-project-matrix-ai` | Explicitly maintaining legacy standalone ProjectMatrix assets through the retained JSON API | Creating current spreadsheets, ProjectMatrixDataSO assets, table directories or runtime access | `Modules/unity-project-matrix/Skills/pmr-project-matrix-ai/SKILL.md` |
| `pmr-audio` | Working on installed PMR Audio playback, configuration, pooling, playlists, or editor tools | Generic Unity audio or another PMR module | `Modules/pmr_-audio/Skills/pmr-audio/SKILL.md` |
| `pmr-excel` | Working on installed PMR Excel ScriptableObject export/import or workbook format | General spreadsheets or runtime serialization | `Modules/pmr_-excel/Skills/pmr-excel/SKILL.md` |
| `pmr-net` | Working on PMR Net HTTP short requests, persistent WebSocket long connections, main-thread dispatch, protocol SO/Net Setting, Protobuf or proto generation | RoomNet gameplay rooms, RPC, spawn or synchronization | `Modules/pmr_-net/Skills/pmr-net/SKILL.md` |
| `pmr-room-net` | Working on PMR RoomNet rooms, UDP LAN search, PunchSystem NAT traversal, external transport providers, mock Host/Client tests, host/client, RoomRegister, state sync, spawn, NetworkTransform, NetworkAnimator, SyncVar, or tagged RPCs | Remote HTTP/WebSocket clients, or core lifecycle without this module | `Modules/pmr_-room-net/Skills/pmr-room-net/SKILL.md` |
| `pmr-steam-net` | SteamNet lobby/P2P, Steamworks.NET login/service/editor, Steam adapters and loopback | LAN rooms, RPC, spawn or sync alone | `Modules/pmr_-steam_-net/Skills/pmr-steam-net/SKILL.md` |
| `pmr-storage` | Working on installed PMR Storage providers, paths, backends, or persistence behavior | Generic Unity serialization outside PMR Storage | `Modules/pmr_-storage/Skills/pmr-storage/SKILL.md` |
| `pmr-ui` | Creating or reviewing UI Prefab hierarchy/naming for Panels, Items, Widgets and decorators, or working on PMR UI runtime managers, layers, pooling, sorting or editor tools | Non-UI Prefab grouping, or structured panel-database automation only | `Modules/pmr_-ui/Skills/pmr-ui/SKILL.md` |
| `pmr-ui-ai` | AI needs structured PMR panel discovery, validation, worker-thread Prefab scan JSON, UIKit generate/attach, registration, updates, or safe unregistration | General PMR UI implementation or manual EditorWindow design | `Modules/pmr_-ui/Skills/pmr-ui-ai/SKILL.md` |
| `skill-accumulator` | Creating, refining, validating, cataloging, or extracting durable knowledge into PMR Skills | Recording transient task state, unverified guesses, raw logs, or one-off implementation details | `Skills/skill-accumulator/SKILL.md` |

## Routing Examples

| Request | Route |
| --- | --- |
| Add a new PMR System | `pmr-framework` |
| 梳理、拆分或验证核心/模块程序集归属与 asmdef 引用 | `pmr-framework` → `references/assemblies.md` |
| 制定或执行 Unity 多模块、多 System 结构规范，组织脚本、Prefab、SO 配置、场景挂载和跨模块流程 | `pmr-framework` → `references/code-structure.md` |
| Add HTTP/WebSocket long/short connection handling, a Net scheduler or Protobuf support | `pmr-net` |
| Diagnose RoomNet connection, register, or state sync | `pmr-room-net` |
| Add RoomNet NAT punch | `pmr-room-net` |
| Change Steam lobby/P2P or Steamworks.NET integration | `pmr-steam-net` |
| Change provider contracts across RoomNet and SteamNet | `pmr-room-net`, then `pmr-steam-net` |
| Change framework System registration used by RoomNet | `pmr-framework`, then `pmr-room-net` |
| Build an Inspector with tabs or a searchable asset tree editor | `pmr-editor-toolkit` |
| 制作或整理 PMR 风格的非 UI Prefab，按脚本、视觉、物理、效果和嵌套 Prefab 分组 | `pmr-prefab` |
| Find or install an unavailable PMR module | `pmr-package-ai`; load the module Skill only after verifying installation |
| Develop PMR business code outside the framework folder | `skill-bus`, then `pmr-framework` or the matching installed module Skill |
| Inspect or install PMR module packages through AI | `pmr-package-ai` |
| Use the MCP tool for framework/module updates | `pmr-package-ai` |
| Consolidate Unity MCP tools into action groups | `pmr-unity-mcp` |
| Inspect live Systems, events, or Models | `pmr-debug-ai` |
| Discover or invoke registered console commands through MCP | `pmr-cli-ai` |
| Inspect or update the PMR panel registry through AI | `pmr-ui-ai` |
| 制作或整理 UI Prefab，统一 Panel、列表 Item、Widget 和装饰器的层级规范 | `pmr-ui` → `references/ui-prefab.md` |
| Scan a UI Prefab and register a new PMR panel | `pmr-ui-ai` |
| Create or fill a current Project Matrix spreadsheet through AI | `pmr-project-matrix` |
| Maintain a legacy standalone ProjectMatrix asset through JSON | `pmr-project-matrix-ai` |
| Change Project Matrix runtime, accessors, or spreadsheet behavior | `pmr-project-matrix` |
| List available PMR Skills | `skill-bus` |
| Turn a repeated PMR workflow into a Skill | `skill-accumulator`, plus `pmr-framework` when domain verification is needed |
| Update Skill instructions after a lifecycle change | `pmr-framework` then `skill-accumulator` |
