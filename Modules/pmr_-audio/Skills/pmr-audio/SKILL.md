---
name: pmr-audio
description: Implement, configure, debug, or review the installed PMR Audio module, including SFX/BGM playback, grouped audio configuration, pooling, playlists, and audio editor tooling.
---

# PMR Audio

Treat `Runtime/PMR_AudioSystem.cs`, `Runtime/PMR_AudioConfig.cs`, and `Runtime/PMR_AudioAgent.cs` in this module as authoritative. Audio-only editor code belongs in `Editor` and compiles in `PMRAudioEditor`; do not add Audio type dependencies to core editor code.

## Decisions

- Acquire `PMR_AudioSystem` through `PMR_Framework.GetSystem<PMR_AudioSystem>()` in consumers.
- ID-based playback requires the serialized `PMR_AudioConfig`. An auto-created manager has no config, so pre-place and configure the component before framework initialization when IDs or groups are used. Direct `AudioClip` overloads still work without a config.
- Prefer `groupId + clipId` when clip IDs can repeat across groups. Rebuild or inspect the config index after changing serialized entries.
- The manager pools SFX agents and owns a separate BGM source. Preserve pool return, active-agent cleanup, volume/mute propagation, and playlist state when changing playback.
- Initialization currently adds an `AudioListener`; verify scenes that already contain one to avoid duplicate listeners.

## Verification

Check direct clips and configured IDs separately. Exercise SFX pool reuse, 3D playback, mute/volume changes, BGM fade/crossfade, playlist navigation, missing-config behavior, and framework disposal.
