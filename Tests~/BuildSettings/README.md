# PMR build policy checks

Run from the framework root:

```
dotnet run --project Tests~/BuildSettings/BuildSettingsChecks.csproj
dotnet run --project Tests~/BuildSettings/BuildSettingsChecks.csproj -p:LegacyUnity=true
pwsh -File Tests~/BuildSettings/VerifyEnvironments.ps1
```

Policy checks compile production settings/strategies/controller with Unity services stubbed. They cover applying native-setting API calls, independent profile templates, fixed IL2CPP targets, Android ARM64/backend constraints, APK/AAB, stripping, wrong-target rejection, read-only build validation, idle/module guards, and desktop Standalone group sharing. Modern and legacy runs exercise the NamedBuildTarget and BuildTargetGroup API branches; the legacy branch check does not certify a full Unity 2022.3 build.

The environment matrix compiles the production runtime environment under Android, iOS, Windows Mono/IL2CPP, macOS, WebGL, Android-in-Editor and unknown-target symbols. It distinguishes the active target from the Editor host and excludes Player IL2CPP behavior from Editor execution. These are managed checks, not native Player builds.

`UnityChecks.cs` is a repeatable native Editor fixture. Run it only in an isolated Windows x64 Unity project: it intentionally writes that project's settings. Copy the runtime `Core/Platform` sources, the PMR settings/profile/controller/base processor/provider/validator sources, `Editor/Build/Platforms`, and `Editor/Toolkit/PMR_InspectorGUI.cs`, then place `UnityChecks.cs` under its Editor folder. Run `PMR.Tests.BuildSettingsUnityChecks.Write` through Unity batch `-executeMethod`, close Unity, and run `Read` in a new batch process. Require the `PMR_SETTING_NATIVE_WRITE_PASS` and `PMR_SETTING_NATIVE_READ_PASS` log markers and no compilation errors.

The native fixture verifies real PlayerSettings changes, serialized editing/Undo through the actual SettingsProvider lifecycle, profile saving, wrong-target rejection, and fresh-process persistence. The production settings/provider code and this fixture have passed complete core Runtime/Editor compilation and the separate Write/Read process checks on Unity 2022.3.62f1 (Addressables 1.22.3, uGUI 1.0.0, TMP 3.0.7), as well as the isolated settings checks on Unity 6000.6.0f1. It does not build a native Player, test signing, or replace visual inspection of the settings page.
