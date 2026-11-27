# Command Undo checks

Run `dotnet run --project Tests~/CommandUndo/CommandUndoChecks.csproj` with .NET 8 from the framework root. Unity ignores the `Tests~` folder.

These checks compile the production Command bases and CLI sources with small Unity/host stubs. They exercise CLI and editor-style dispatch, independent channel snapshots, sequential Undo, parameterless and asynchronous commands, failure/retry, registration invalidation, explicit receipt precedence, history limits and reset. They do not replace Unity compilation or an in-editor smoke check.
