---
name: skill-accumulator
description: Accumulate verified PMR knowledge into focused local Skills and keep their routing, references, and validation current. Use when creating or updating Skills, extracting reusable lessons, or repairing stale PMR AI guidance.
---

# PMR Skill Accumulator

Convert durable evidence into concise guidance that changes future AI decisions. Do not use Skills as task logs, changelogs, or a substitute for source code.

## Decide What to Accumulate

Accumulate knowledge only when it is:

- Verified by current source, configuration, tests, or an explicit project decision.
- Reusable across future tasks rather than specific to one edit.
- Non-obvious enough to improve routing, correctness, or efficiency.
- Stable enough that maintenance cost is justified.

Reject raw investigation notes, timestamps, temporary file locations, speculative conclusions, copied API catalogs, and generic engineering advice.

## Choose the Destination

Read `../skill-bus/references/catalog.md`, then choose one action:

- Update an existing Skill when the knowledge belongs to its current trigger and ownership boundary.
- Add a focused reference when detail is conditional and would bloat `SKILL.md`.
- Create a new Skill only when requests need a distinct trigger, workflow, or ownership boundary.
- Change the bus catalog only for routing metadata; never store domain knowledge there.

Prefer correcting or replacing stale guidance over appending exceptions. Keep one authoritative home for each fact and link to it from other Skills when needed.

## Accumulation Workflow

1. Capture the evidence and identify the source files or verified behavior behind it.
2. Compare it with existing Skills and references; search before adding.
3. State the invariant, decision rule, or workflow without narrating the originating task.
4. Place shared essentials in `SKILL.md` and conditional detail in `references/`.
5. Update the bus catalog when Skill availability or routing changes.
6. Add Unity `.meta` files for new folders and files under `Assets`, with unique GUIDs.
7. Run the Skill validator on every new or changed Skill and verify all relative links and catalog entries.
8. Re-read the result as a future AI: it should know when to load the Skill, what decision changes, and where to verify the fact.

## Create a PMR Skill

Use lowercase letters, digits, and hyphens; keep the folder name equal to the frontmatter `name`. A new Skill normally contains only:

```text
skill-name/
|-- SKILL.md
`-- references/        Only when conditional detail is substantial
```

The frontmatter description must distinguish the Skill from adjacent catalog entries. Keep automatic routing possible unless the user explicitly requests manual-only invocation.

After creation, register the Skill in `../skill-bus/references/catalog.md` and add at least one realistic route example when the boundary is not obvious.

## Update After Framework Changes

When implementation changes invalidate existing guidance:

- Update the owning Skill in the same task when the correction is direct and verified.
- Search all Skills for the renamed API, module, path, or behavior.
- Adjust routing only if the Skill's scope changed.
- Do not preserve old behavior as historical commentary unless migration work needs it.

## Quality Gates

- Source remains authoritative and is linked by useful relative paths.
- The Skill is concise, scoped, and free of scaffold placeholders.
- References are reachable from an entry Skill and are loaded only when relevant.
- Catalog entries resolve to real files and names.
- New Unity asset GUIDs are unique.
- `quick_validate.py <skill-folder>` passes for every affected Skill.
- Any helper script is executed against a representative case.

