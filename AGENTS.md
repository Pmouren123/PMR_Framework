# PMR Framework AI Entry

For every task in this framework, load `Skills/skill-bus/SKILL.md` first. Let the bus select the smallest applicable Skill set; do not load every Skill by default.

For a new game, a one-sentence game brief, or a substantial new feature, follow `Skills/pmr-framework/references/game-development-workflow.md` before implementation. Establish a project plan, inspect both installed capabilities and relevant official PMR packages, and involve the user in unresolved product/module choices. An uninstalled official module is a discovery/selection step, not a reason to silently replace it. Deliver data and dedicated functional editors per game-system module, with runtime consumption and change-value verification; game modules are not installable PMR packages. Before delivery, remove task-only generators, verification menus and their unused dependencies, retain the permanent module data editors, then verify the saved game works without generators.

CLI ownership is a hard boundary: the complete built-in runtime CLI integration, including `CLIRuntimeHelper`, must live under framework `CLIRunTimeCore/` and compile into `PMRFramework`. Optional `Modules/` packages must never own, duplicate, or relocate these implementations. UI modules may consume the core public API only. Preserve the Helper script GUID when moving it; migration from older modules must remove their obsolete Helper and `PMR.UI.CLI` assembly rather than keep parallel copies.

Treat runtime source as authoritative when it differs from `README.md` or Skill references. When a task produces durable, verified framework knowledge or changes a documented contract, also follow the accumulation route selected by the bus.
