# Unified Command Undo checks

Run `dotnet run --project Tests~/CommandUndo/CommandUndoChecks.csproj` with .NET 8 from the framework root. Unity ignores `Tests~`.

These checks compile the production PMR_BaseSystem, CommandExecutor, CommandHistory, Command bases and CLI sources. Only Unity and unrelated framework services are stubbed. They cover repeated execution and reversal, System/CLI/editor-style channel isolation, parameterless and generic commands, success/rejection/exception retry, host invalidation, asynchronous completion/failure/concurrency, read-only queries, irreversible barriers, typed Undo ordering, history limits and reset/disposal.

The framework-owned CLIRuntimeHelper remains excluded because its UI bindings require Unity UI and TextMeshPro. These checks supplement full Unity compilation and an editor smoke check.

Run `./Tests~/CommandUndo/VerifyTemplates.ps1` to generate and compile nine real command template variants, including qualified names, nested generic arguments and sync/async typed host helpers. The script compiles output beneath the ignored obj directory.
