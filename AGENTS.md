# PMR Framework AI Entry

For every task in this framework, load `Skills/skill-bus/SKILL.md` first. Let the bus select the smallest applicable Skill set; do not load every Skill by default.

CLI ownership is a hard boundary: the complete built-in runtime CLI integration, including `CLIRuntimeHelper`, must live under framework `CLIRunTimeCore/` and compile into `PMRFramework`. Optional `Modules/` packages must never own, duplicate, or relocate these implementations. UI modules may consume the core public API only. Preserve the Helper script GUID when moving it; migration from older modules must remove their obsolete Helper and `PMR.UI.CLI` assembly rather than keep parallel copies.

Treat runtime source as authoritative when it differs from `README.md` or Skill references. When a task produces durable, verified framework knowledge or changes a documented contract, also follow the accumulation route selected by the bus.
