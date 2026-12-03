# Unified Command Undo checks

Run `dotnet run --project Tests~/CommandUndo/CommandUndoChecks.csproj` with .NET 8 from the framework root. Unity ignores `Tests~`.

These checks compile the production PMR_BaseSystem, CommandExecutor, CommandHistory, Command bases and CLI sources. Only Unity and unrelated framework services are stubbed. They cover repeated execution and reversal, System/CLI/editor-style channel isolation, parameterless and generic commands, success/rejection/exception retry, host invalidation, asynchronous completion/failure/concurrency, read-only queries, exclusion of executions without Undo receipts, preservation of previous receipts and history capacity, typed Undo ordering, history limits and reset/disposal.

The framework-owned CLIRuntimeHelper remains excluded because its UI bindings require Unity UI and TextMeshPro. These checks supplement full Unity compilation and an editor smoke check.

Slot command checks use the production Model/Slot implementations and both EditorCommands. They verify comma/quoted arguments, Model ambiguity, exact Position selection, fill snapshot rejection before mutation, data and original-handle restoration, dig/fill Undo ordering and lifecycle isolation. Append `-p:BaseIntermediateOutputPath=E:/UnityProject/PMRTest/Temp/PMRSlotCommandChecks/obj/ -p:OutputPath=E:/UnityProject/PMRTest/Temp/PMRSlotCommandChecks/bin/` to keep build output outside the checkout (adjust the project path).

EditorCommand checks also compile the production Editor core, discovery catalog and PMR_CLIBridge with Unity/service stubs. They cover offline AI discovery, command groups, execution without GM, shared output, completion/help, retry idempotency, Undo, async polling/busy state, reset retention and isolation from runtime sessions. They do not replace a real Unity UI or MCP transport smoke check.

Basic command checks cover ToolBarUse path handling (spaces, Unicode and quotes), invalid/failed menu dispatch, AI retry deduplication, exclusion of menu actions without Undo while preserving earlier receipts, AssetPing asset lookup, and SelectionInfo output without changing Undo history.

Mapping checks compile the production EditorCommandPathMapping attribute, config and store. They cover the PMRProjectSettings/CLI location, create-or-load reuse, default/Unicode names, immediate edits, automatic argument resolution for an unrelated tagged command, per-command isolation, full-path fallback, AI discovery, duplicate names, empty targets, wrong-owner rejection and resolver retention after reset. AssetDatabase and serialization services are stubbed; visual editing and actual Unity asset import require Editor verification.

AI mapping write checks cover get/create/upsert/remove, preservation of defaults and unrelated human entries, no-op retries, stable revisions and conflicts after AI/manual changes, rejection of invalid/duplicate aliases and untagged/unknown commands, occupied asset paths, save/Unity Undo hooks, immediate command resolution, and isolation from CLI Undo and menu execution.

Browser authoring checks verify custom folder hierarchy, layout JSON round trips, duplicate/invalid-name rejection, shortcut deduplication and recursive folder deletion without affecting unrelated entries. These use production layout/template code and do not replace Unity window interaction checks.

Run `./Tests~/CommandUndo/VerifyTemplates.ps1` to generate and compile nine base command template variants and four browser CLICommand/EditorCommand template variants (global/namespaced types and optional path mapping). The script compiles output beneath the ignored obj directory, including Editor-only code with `UNITY_EDITOR` defined.
