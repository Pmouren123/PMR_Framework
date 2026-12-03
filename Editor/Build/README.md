# PMR build settings

Supports Unity 2022.3 LTS and Unity 6, including the settings page and all five platform strategies. Native backend/stripping calls are centralized in `PMR_PlayerBuildSettings`: the 2022.3 branch uses `BuildTargetGroup`, while 2023.1+ uses `NamedBuildTarget`. AOT preflight also guards version-specific APIs; runtime environment flags use shared Unity symbols and `Debug.isDebugBuild`.

Open **PMR_Framework > Settings > PMR Setting**, or **Project Settings > PMR > Setting**. The default selected platform is **Windows x64**. Builds continue through Unity's build interface or `BuildPipeline`; PMR does not add a second build launcher.

`PMR_Setting` persists project policy in `ProjectSettings/PMR_Setting.asset`. Its Project Settings page edits one profile per platform with immediate save and Unity Undo. **Configuration consistency is mandatory for every build.** PMR compares the actual build target/backend/stripping/package choices with the selected profile. A difference stops the build and lists the mismatches; apply the matching profile to resolve them. There is no opt-out switch. This checks configuration consistency, not native Player stability.

1. Select Android, iOS, Windows, macOS or WebGL and edit its profile.
2. Switch Unity to the selected target with the page's switch action. Wait for compilation to finish. When already on that target, the switch button is disabled and displays **已是当前平台**; applying profile edits remains available.
3. Choose **应用到 Unity Project Settings**. This writes native PlayerSettings, including backend and managed stripping. Android also writes ARM architecture selection, updates Unity's APK/AAB choice and disables Gradle project export to match the requested package format.
4. Build through Unity. A mismatch fails before building and asks you to apply the profile. Validation never changes compilation settings halfway through a build.

Android defaults to IL2CPP + ARM64 + APK. iOS/WebGL require IL2CPP. Windows/macOS default to Mono and can use IL2CPP with the required host toolchain. All default profiles use Low managed stripping. Unity shares backend and stripping through the Standalone group for Windows/macOS; PMR stores independent templates, which must be reapplied when changing desktop platform. No signing credentials, identifiers, scenes or output paths are changed.

`PMR_Environment` belongs to the runtime assembly. `Target`, `IsEditor`, and `IsIl2Cpp` derive from Unity's built-in platform/editor/backend symbols. `IsDevelopmentBuild` reads `Debug.isDebugBuild`, avoiding the deprecated `DEVELOPMENT_BUILD` compilation selector in Unity 6.6. In the Editor, `Target` means the active Player target; `IsEditor` remains true and `IsIl2Cpp` false. Unsupported targets return `Unknown`. The selected policy never overrides the actual compiled environment. Existing AOT providers remain declaration-only.

Platform-specific SDK references must also be enclosed by Unity compilation directives; a runtime `if` cannot isolate an unavailable API:

```csharp
#if UNITY_ANDROID && !UNITY_EDITOR
// Android Player integration
#elif UNITY_IOS && !UNITY_EDITOR
// iOS Player integration
#endif
```

`PMR_Setting` and `PMR_PlatformBuildProcessor` implementations live in `PMRFrameworkEditor`. All five Editor strategies are available for selection on every host; do not wrap them in target-only macros. Platform behavior is owned by separate classes under `Platforms/`; the settings surface routes actions through `PMR_BuildPolicy`. No runtime assembly references UnityEditor or loads the settings file.

See [build policy checks](../../Tests~/BuildSettings/README.md) for profile isolation, mismatch rejection, Unity persistence/Undo, and the compile-symbol matrix. These checks do not certify a native build for every target. Android needs its Unity module/SDK/NDK; iOS final signing/archive needs macOS/Xcode. Native module and host-toolchain requirements still apply to other targets.
