# Tool surface checks

Run `dotnet run --project Tests~/ToolSurface/ToolSurfaceChecks.csproj` from the MCP module root.

Links the production registry, schema builder, exporter, execution bridge, invoker and PMR package tool. Unity APIs and the framework package backend are host stubs; these checks never fetch or replace real packages. Covers grouped discovery, action schemas, exposure restrictions, disabled actions, argument validation, execution identity, query/mutation scheduling, package delegation and busy refusal, and MCP error classification. A real Unity compile is still required for assembly/API compatibility.
