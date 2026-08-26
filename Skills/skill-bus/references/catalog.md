# PMR Skill Catalog

All entry paths are relative to `pmr_-framework/Skills`.

| Skill | Use when | Do not use when | Entry |
| --- | --- | --- | --- |
| `skill-bus` | Classifying a PMR task, locating Skills, or updating routing | The target Skill is already explicitly selected and no catalog change is needed | `skill-bus/SKILL.md` |
| `pmr-framework` | Reading, extending, debugging, or reviewing PMR runtime, editor tools, configuration, lifecycle, or consuming game code | The task only manages Skill files and requires no PMR domain facts | `pmr-framework/SKILL.md` |
| `pmr-editor-toolkit` | Building or refactoring PMR inspectors, hierarchical editor sections, or searchable tree-detail editor windows | Runtime UI, general PMR runtime behavior, or structured PMR panel-registry automation | `pmr-editor-toolkit/SKILL.md` |
| `pmr-ui-ai` | AI needs structured PMR panel discovery, validation, registration, updates, or safe unregistration | General PMR runtime UI implementation or manual EditorWindow design | `pmr-ui-ai/SKILL.md` |
| `skill-accumulator` | Creating, refining, validating, cataloging, or extracting durable knowledge into PMR Skills | Recording transient task state, unverified guesses, raw logs, or one-off implementation details | `skill-accumulator/SKILL.md` |

## Routing Examples

| Request | Route |
| --- | --- |
| Add a new PMR System | `pmr-framework` |
| Diagnose LocalNet synchronization | `pmr-framework` |
| Build an Inspector with tabs or a searchable asset tree editor | `pmr-editor-toolkit` |
| Inspect or update the PMR panel registry through AI | `pmr-ui-ai` |
| List available PMR Skills | `skill-bus` |
| Turn a repeated PMR workflow into a Skill | `skill-accumulator`, plus `pmr-framework` when domain verification is needed |
| Update Skill instructions after a lifecycle change | `pmr-framework` then `skill-accumulator` |
