---
name: skill-bus
description: Route PMR framework tasks to the smallest relevant local Skill set and maintain the Skill catalog. Use as the first AI entry point for work under pmr_-framework or when locating an available PMR Skill.
---

# PMR Skill Bus

This Skill is a router, not a framework manual. Keep routing cheap and load domain detail only after the task is classified.

## Route a Task

1. Locate the framework root by finding `pmr_-framework/PMRFramework.asmdef`.
2. Read [references/catalog.md](references/catalog.md).
3. Match the request against catalog triggers and exclusions.
4. Load the smallest set of matching `SKILL.md` files. One domain Skill is the normal case.
   Module-owned Skills may live below `Modules/<module>/Skills`; use the catalog entry path exactly.
5. If no Skill matches, inspect source directly. Do not force an unrelated Skill.
6. Add `skill-accumulator` only when the user asks to create/manage Skills, or the completed work establishes durable knowledge that makes an existing Skill materially inaccurate or incomplete.

Explicit user requests take precedence over automatic routing. If the user names a Skill, load it even if another route appears more specific.

## Multiple Matches

Load multiple Skills only when the task crosses real ownership boundaries. Apply them in this order:

1. Domain or architecture Skill for implementation facts.
2. Workflow/tool Skill for the requested operation.
3. `skill-accumulator` after verification, when knowledge maintenance is warranted.

Do not recursively reload `skill-bus` when a selected Skill links back to the catalog.

## Maintain the Bus

When a Skill is added, renamed, split, merged, or removed:

- Update `references/catalog.md` in the same change.
- Keep each catalog row discriminating: state when to use it and when not to use it.
- Verify every listed entry file exists and its frontmatter name matches the folder.
- Keep detailed instructions in the owned Skill. The catalog contains routing metadata only.
- Preserve stable names when possible because prompts and AI memory may refer to them.

Use `skill-accumulator` for the creation and quality workflow.

