---
name: skill-bus
description: Route PMR framework and game-development tasks to the smallest relevant installed Skill set and maintain the Skill catalog. Use for PMR work even when business code lives outside pmr_-framework.
---

# PMR Skill Bus

This Skill is a router, not a framework manual. Keep routing cheap and load domain detail only after the task is classified.

## Route a Task

1. Locate the framework root by finding `PMRFramework.asmdef` (normally `Assets/pmr_-framework/`). Read its `AGENTS.md`; this entry also applies to PMR business code outside that directory.
2. Read [references/catalog.md](references/catalog.md).
3. Match the request against catalog triggers and exclusions.
   A new game, a one-sentence game brief, or a substantial new feature routes first to `pmr-framework` and its `references/game-development-workflow.md`. Plan and resolve the user's material choices before bulk implementation. This route includes read-only official-package discovery through `pmr-package-ai`; do not restrict planning to modules already on disk.
4. Verify the selected entry exists, then load the smallest set of matching `SKILL.md` files. One domain Skill is the normal case.
   Module-owned Skills live below `Modules/<module>/Skills`; use the catalog entry path exactly. A missing entry does not prove the capability is unavailable: route relevant capability discovery to `pmr-package-ai` and inspect the official registry. Do not invent its API, install it without scope authorization, or silently implement a replacement.
5. If no catalog Skill matches, inspect installed `Modules/*/Skills/*/SKILL.md` names and frontmatter descriptions for a matching module-owned Skill; load only the match. For new capability planning or a potentially missing official module, use `pmr-package-ai` even when the user has not named a package. Otherwise inspect source directly.
6. Add `skill-accumulator` only when the user asks to create/manage Skills, or the completed work establishes durable knowledge that makes an existing Skill materially inaccurate or incomplete.

Explicit user requests take precedence over automatic routing. If the user names a Skill, load it even if another route appears more specific.

## Multiple Matches

Load multiple Skills only when the task crosses real ownership boundaries. Apply them in this order:

1. Domain or architecture Skill for implementation facts.
2. Workflow/tool Skill for the requested operation.
3. `skill-accumulator` after verification, when knowledge maintenance is warranted.

Do not recursively reload `skill-bus` when a selected Skill links back to the catalog.

## Select an Execution Path

After loading the domain Skill, prefer its exposed PMR API/tool for supported operations, then a dedicated Unity tool. Use normal repository tools for source changes. Reserve `execute_code` for uncovered operations or complex orchestration; it must not bypass disabled tools or domain validation. Read `tools/list` for actual availability in either exposure profile.

Use the selected API's result, preflight, revision, polling and Undo contract. After writes, confirm compilation when relevant and read back the affected state. Inspect state before retrying an interrupted write; a successful transport response alone does not establish domain success.

## Maintain the Bus

When a Skill is added, renamed, split, merged, or removed:

- Update `references/catalog.md` in the same change.
- Keep each catalog row discriminating: state when to use it and when not to use it.
- Catalog only installed Skills. Remove stale entries and dependent route examples after uninstall; newly installed modules can be discovered by frontmatter until cataloged.
- Run `python Skills/skill-bus/scripts/validate_catalog.py` from the framework root to verify entry paths, names and example routes.
- Keep detailed instructions in the owned Skill. The catalog contains routing metadata only.
- Preserve stable names when possible because prompts and AI memory may refer to them.

Use `skill-accumulator` for the creation and quality workflow.

