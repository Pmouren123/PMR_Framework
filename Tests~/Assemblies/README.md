# Assembly ownership checks

Run the complete contents of `AssemblyOwnershipChecks.cs` through Unity MCP `execute_code` while the project is in Edit Mode. The legacy `public static string Run()` entry returns a PASS report or throws with the violated boundary. Alternatively, compile the file into a temporary Editor assembly and call `AssemblyOwnershipChecks.Run()`.

The checks use Unity's real Editor and Player compilation graphs, not directory assumptions. They cover module source ownership, core-to-module isolation, CLI ownership, SteamNet -> RoomNet, runtime-to-Editor references, dependency cycles and exclusive Editor-only EPPlus usage. SDK-gated assemblies remain subject to the installed packages and active defines.

Run `Modules/unity-project-matrix/Tests~/ProjectMatrixAssemblyMigrationChecks.cs` the same way for the real pre-split version-2 binary fixture and legacy source-cell type names. It creates only an unsaved ScriptableObject and destroys it in finally.

These graph checks supplement Unity compilation. Use `PlayerBuildInterface.CompilePlayerScripts` for an actual target-platform script compile; a graph check alone does not compile Player-only branches or certify a full build.
