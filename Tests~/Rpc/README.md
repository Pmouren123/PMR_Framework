# RPC checks

Run `dotnet run --project Tests~/Rpc/RpcChecks.csproj` from the framework root for isolated serializer wire, reset and allocation checks. The host stubs model the registry reset event and JSON fallback; they do not prove Unity JSON or IL2CPP behavior.

In the Unity Editor (Edit Mode), run **GameObject → PMR_Framework → RoomNet → 调试 → RPC 自检**, or invoke `PMR.PMR_RpcSelfTest.Run()` via MCP. This checks the actual Unity RPC dispatch, permission checks, receive-only methods, binding reuse, receiver indexing, late spawn, nested broadcasts, despawn/respawn, and warmed typed-invoker allocations using temporary hidden objects. The general `PMR_RoomNetSelfTest.Run()` includes these checks.

Neither suite replaces a Host/Client IL2CPP target-player test. Unknown receive-only generic signatures still use the compatibility reflection path.
