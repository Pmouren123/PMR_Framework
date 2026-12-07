# Event center checks

Run from the framework root:

```powershell
dotnet run --project Tests~/Events/EventChecks.csproj --artifacts-path "$env:LOCALAPPDATA/Temp/PMREventChecks"
```

The harness compiles production events, event centers, repository, runtime declarations and the shipped registration analyzer. PMR_EVENT_DIAGNOSTICS enables Editor-equivalent caller capture in this harness. Only Unity primitives and unrelated framework hosts are substituted. It covers generated registration without instance construction, scope/key filtering, duplicate/rebinding rejection, owner cleanup and failures, recursive dispatch, finite invocation counts, clear during dispatch statistics, caller attribution with file/line, aggregation, pause and cleanup.

For engine behavior, execute `UnityChecks.cs` through Unity MCP `execute_code` in Play Mode with an initialized Global framework. It implements `IPMRCommand` to track temporary objects, creates temporary unsaved Scenes and leaves live centers for Debug AI readback. Query `PMRLive` events, then call that execution assembly's public `LiveEventCenterChecks.Cleanup()` and exit Play Mode. No test menu or saved test scene is installed. This checks actual framework facades, Scene entry/re-entry, isolation, exit during dispatch and startup rollback. Editor checks do not prove native IL2CPP Player execution.

The code-index fixtures verify Edit Mode relationships (properties/fields, aliases, branches, method-group/lambda callbacks, inherited members and same-name isolation) without constructing centers. Recording defaults off and requires a framework-bound center owning the event; standalone/unowned events and released centers are excluded.

`dotnet run --project Tests~/Events/PlayerChecks.csproj --artifacts-path "$env:LOCALAPPDATA/Temp/PMREventPlayerChecks"` compiles production events without UNITY_EDITOR or PMR_EVENT_DIAGNOSTICS. It verifies diagnostic types/fields/APIs and NoInlining are absent while normal dispatch/finite counts/cleanup work. This is a macro-isolation check, not a native IL2CPP build.

Center facade checks cover public typed/untyped Register, UnRegister, Invoke and HasEvent, finite counts, missing/wrong payload errors, bound/released rules, safe late unsubscribe and caller attribution through the facade. The code index also finds constructor-only named events and center-API callers/callbacks.
