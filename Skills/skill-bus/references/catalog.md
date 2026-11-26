# PMR Skill Catalog

All entry paths are relative to the `pmr_-framework` root. Optional modules own their domain Skills so package upgrades carry code and AI guidance together.

| Skill | Use when | Do not use when | Entry |
| --- | --- | --- | --- |
| `skill-bus` | Classifying a PMR task, locating Skills, or updating routing | The target Skill is already explicitly selected and no catalog change is needed | `Skills/skill-bus/SKILL.md` |
| `pmr-framework` | Reading or changing core PMR lifecycle, Model/System/Event, scenes, registration, configuration, or cross-module integration | Work is wholly owned by one installed optional module | `Skills/pmr-framework/SKILL.md` |
| `pmr-editor-toolkit` | Building or refactoring PMR inspectors, hierarchical editor sections, or searchable tree-detail editor windows | Runtime UI, module behavior, or structured automation | `Skills/pmr-editor-toolkit/SKILL.md` |
| `pmr-behavior-tree` | Behavior-tree nodes, per-agent execution, blackboards, actions or UI Toolkit/GraphView tree editing | UI panels, unrelated graph tools or game-specific AI design alone | `Modules/pmr_-behavior-tree/Skills/pmr-behavior-tree/SKILL.md` |
| `pmr-package-ai` | AI needs structured PMR package discovery, installation, import, catalog sync, or guarded uninstall | Manual package-manager window design or runtime module lifecycle work | `Skills/pmr-package-ai/SKILL.md` |
| `pmr-debug-ai` | AI needs structured inspection of PMR Systems, events, or Models | Changing lifecycle/registration behavior or designing Debug editor windows | `Skills/pmr-debug-ai/SKILL.md` |
| `pmr-cli-ai` | AI needs to discover, execute, undo or poll explicitly registered CLI Commands through MCP | Read-only System/Model/event inspection or implementing CLI internals | `Skills/pmr-cli-ai/SKILL.md` |
| `pmr-project-matrix` | Working on installed PMR Project Matrix assets, typed columns, generated accessors, or the spreadsheet editor | Excel workbooks, Grid2D maps, or AI JSON automation only | `Modules/unity-project-matrix/Skills/pmr-project-matrix/SKILL.md` |
| `pmr-project-matrix-ai` | AI needs structured Project Matrix discovery, table creation, cell writes, or safe asset deletion | General Project Matrix implementation or manual spreadsheet-window design | `Modules/unity-project-matrix/Skills/pmr-project-matrix-ai/SKILL.md` |
| `pmr-audio` | Working on installed PMR Audio playback, configuration, pooling, playlists, or editor tools | Generic Unity audio or another PMR module | `Modules/pmr_-audio/Skills/pmr-audio/SKILL.md` |
| `pmr-excel` | Working on installed PMR Excel ScriptableObject export/import or workbook format | General spreadsheets or runtime serialization | `Modules/pmr_-excel/Skills/pmr-excel/SKILL.md` |
| `pmr-local-net` | Working on installed PMR LocalNet host/client, transport, rooms, synchronized objects, RPC, or SyncVar | Remote HTTP/WebSocket clients, or PMR RoomNet TCP rooms | `Modules/pmr_-local-net/Skills/pmr-local-net/SKILL.md` |
| `pmr-net` | Working on installed PMR Net remote HTTP or WebSocket clients | LAN multiplayer, RoomNet rooms, RPC, or synchronized objects | `Modules/pmr_-net/Skills/pmr-net/SKILL.md` |
| `pmr-room-net` | Working on PMR RoomNet rooms, UDP LAN search, PunchSystem NAT traversal, external transport providers, mock Host/Client tests, host/client, RoomRegister, state sync, spawn, NetworkTransform, NetworkAnimator, SyncVar, or tagged RPCs | Remote HTTP/WebSocket clients, or core lifecycle without this module | `Modules/pmr_-room-net/Skills/pmr-room-net/SKILL.md` |
| `pmr-steam-net` | SteamNet lobby/P2P, Steamworks.NET login/service/editor, Steam adapters and loopback | LAN rooms, RPC, spawn or sync alone | `Modules/pmr_-steam-net/Skills/pmr-steam-net/SKILL.md` |
| `pmr-storage` | Working on installed PMR Storage providers, paths, backends, or persistence behavior | Generic Unity serialization outside PMR Storage | `Modules/pmr_-storage/Skills/pmr-storage/SKILL.md` |
| `pmr-ui` | Working on installed PMR UI runtime managers, panels, layers, pooling, sorting, or editor tools | Structured panel-database automation only | `Modules/pmr_-ui/Skills/pmr-ui/SKILL.md` |
| `pmr-ui-ai` | AI needs structured PMR panel discovery, validation, worker-thread Prefab scan JSON, UIKit generate/attach, registration, updates, or safe unregistration | General PMR UI implementation or manual EditorWindow design | `Modules/pmr_-ui/Skills/pmr-ui-ai/SKILL.md` |
| `skill-accumulator` | Creating, refining, validating, cataloging, or extracting durable knowledge into PMR Skills | Recording transient task state, unverified guesses, raw logs, or one-off implementation details | `Skills/skill-accumulator/SKILL.md` |

## Routing Examples

| Request | Route |
| --- | --- |
| Add a new PMR System | `pmr-framework` |
| Diagnose LocalNet synchronization | `pmr-local-net` |
| Diagnose RoomNet connection, register, or state sync | `pmr-room-net` |
| Add RoomNet NAT punch | `pmr-room-net` |
| Change Steam lobby/P2P or Steamworks.NET integration | `pmr-steam-net` |
| Change provider contracts across RoomNet and SteamNet | `pmr-room-net`, then `pmr-steam-net` |
| Change framework scene ownership used by LocalNet | `pmr-framework`, then `pmr-local-net` |
| Change framework System registration used by RoomNet | `pmr-framework`, then `pmr-room-net` |
| Build an Inspector with tabs or a searchable asset tree editor | `pmr-editor-toolkit` |
| Extend behavior-tree actions or the GraphView tree editor | `pmr-behavior-tree` |
| Inspect or install PMR module packages through AI | `pmr-package-ai` |
| Inspect live Systems, events, or Models | `pmr-debug-ai` |
| Discover or invoke registered console commands through MCP | `pmr-cli-ai` |
| Inspect or update the PMR panel registry through AI | `pmr-ui-ai` |
| Scan a UI Prefab and register a new PMR panel | `pmr-ui-ai` |
| Create or fill a Project Matrix table through AI | `pmr-project-matrix-ai` |
| Change Project Matrix runtime, accessors, or spreadsheet behavior | `pmr-project-matrix` |
| List available PMR Skills | `skill-bus` |
| Turn a repeated PMR workflow into a Skill | `skill-accumulator`, plus `pmr-framework` when domain verification is needed |
| Update Skill instructions after a lifecycle change | `pmr-framework` then `skill-accumulator` |
