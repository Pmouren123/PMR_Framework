# CLI AOT boundary checks

Run from the framework root with .NET 8:

```
dotnet run --project Tests~/CliAot/CliAotChecks.csproj
dotnet run --project Tests~/CliAot/CliAotChecks.csproj -p:CliAotPlayer=true
```

These compile the shipped analyzer and production CLI processor, metadata, catalog, invoker and generated registry. Unity and command host services are stubbed. Checks cover generated factories/typed calls, field arguments, custom-parser precedence, original business exceptions, old generated declarations, reset replay, and missing-declaration rejection with the reflection fallback excluded under `ENABLE_IL2CPP`.

Constructor counters verify that installation/reset replay construct no Commands or hosts, declaration entries contain no live instances, and only an explicit factory call creates a Command.

The second run exercises the IL2CPP conditional C# path on .NET. It does not run UnityLinker or build a native IL2CPP Player. Use the target Player verification described in `Skills/pmr-framework/references/aot.md` to verify actual stripping/native execution. Run the existing CommandUndo checks for production session/executor, authority, asynchronous execution and Undo coverage.
