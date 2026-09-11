# PMR Skill Catalog

All entry paths are relative to the `pmr_-framework` root. Optional modules own their domain Skills so package upgrades carry code and AI guidance together.

| Skill | Use when | Do not use when | Entry |
| --- | --- | --- | --- |
| `skill-bus` | Classifying a PMR task, locating Skills, or updating routing | The target Skill is already explicitly selected and no catalog change is needed | `Skills/skill-bus/SKILL.md` |
| `pmr-framework` | Reading or changing core PMR lifecycle, Model/System/Event, scenes, registration, configuration, or cross-module integration | Work is wholly owned by one installed optional module | `Skills/pmr-framework/SKILL.md` |
| `pmr-editor-toolkit` | Building or refactoring PMR inspectors, hierarchical editor sections, or searchable tree-detail editor windows | Runtime UI, module behavior, or structured automation | `Skills/pmr-editor-toolkit/SKILL.md` |
| `pmr-package-ai` | AI needs structured PMR package discovery, installation, import, catalog sync, or guarded uninstall | Manual package-manager window design or runtime module lifecycle work | `Skills/pmr-package-ai/SKILL.md` |
| `pmr-audio` | Working on installed PMR Audio playback, configuration, pooling, playlists, or editor tools | Generic Unity audio or another PMR module | `Modules/pmr_-audio/Skills/pmr-audio/SKILL.md` |
| `pmr-excel` | Working on installed PMR Excel ScriptableObject export/import or workbook format | General spreadsheets or runtime serialization | `Modules/pmr_-excel/Skills/pmr-excel/SKILL.md` |
| `pmr-local-net` | Working on installed PMR LocalNet host/client, transport, rooms, synchronized objects, RPC, or SyncVar | Remote HTTP/WebSocket clients, or PMR RoomNet TCP rooms | `Modules/pmr_-local-net/Skills/pmr-local-net/SKILL.md` |
| `pmr-net` | Working on installed PMR Net remote HTTP or WebSocket clients | LAN multiplayer, RoomNet rooms, RPC, or synchronized objects | `Modules/pmr_-net/Skills/pmr-net/SKILL.md` |
| `pmr-room-net` | Working on PMR RoomNet rooms, UDP LAN search, PunchSystem NAT traversal, Steam lobby/P2P docking, mock Host/Client tests, host/client, RoomRegister, state sync, spawn, NetworkTransform, NetworkAnimator, SyncVar, or tagged RPCs | Remote HTTP/WebSocket clients, or core lifecycle without this module | `Modules/pmr_-room-net/Skills/pmr-room-net/SKILL.md` |
| `pmr-storage` | Working on installed PMR Storage providers, paths, backends, or persistence behavior | Generic Unity serialization outside PMR Storage | `Modules/pmr_-storage/Skills/pmr-storage/SKILL.md` |
| `pmr-ui` | Working on installed PMR UI runtime managers, panels, layers, pooling, sorting, or editor tools | Structured panel-database automation only | `Modules/pmr_-ui/Skills/pmr-ui/SKILL.md` |
| `pmr-ui-ai` | AI needs structured PMR panel discovery, validation, registration, updates, or safe unregistration | General PMR UI implementation or manual EditorWindow design | `Modules/pmr_-ui/Skills/pmr-ui-ai/SKILL.md` |
| `skill-accumulator` | Creating, refining, validating, cataloging, or extracting durable knowledge into PMR Skills | Recording transient task state, unverified guesses, raw logs, or one-off implementation details | `Skills/skill-accumulator/SKILL.md` |

## Routing Examples

| Request | Route |
| --- | --- |
| Add a new PMR System | `pmr-framework` |
| Diagnose LocalNet synchronization | `pmr-local-net` |
| Diagnose RoomNet connection, register, or state sync | `pmr-room-net` |
| Add RoomNet NAT punch or Steam docking | `pmr-room-net` |
| Change framework scene ownership used by LocalNet | `pmr-framework`, then `pmr-local-net` |
| Change framework System registration used by RoomNet | `pmr-framework`, then `pmr-room-net` |
| Build an Inspector with tabs or a searchable asset tree editor | `pmr-editor-toolkit` |
| Inspect or install PMR module packages through AI | `pmr-package-ai` |
| Inspect or update the PMR panel registry through AI | `pmr-ui-ai` |
| List available PMR Skills | `skill-bus` |
| Turn a repeated PMR workflow into a Skill | `skill-accumulator`, plus `pmr-framework` when domain verification is needed |
| Update Skill instructions after a lifecycle change | `pmr-framework` then `skill-accumulator` |
