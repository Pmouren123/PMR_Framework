# Client configuration checks

Run `dotnet run --project Tests~/ClientConfiguration/ClientConfigurationChecks.csproj` from the MCP module root. Optionally pass `-- <output.patch.yml>` to export the generated native Harness patch for an independent YAML parser or `dsh web --patch <output.patch.yml>` smoke check.

Links the production configuration helper. Uses isolated temporary files, never the user's actual Harness configuration. Covers multiple user homes, `DSH_HOME`, tilde/space/Unicode paths, native transport configuration, port updates, repeated writes, preserving unrelated YAML and newline conventions, backups, and refusal without file mutation for unsupported layouts or broken/duplicate PMR markers. Unity panel and project-skill integration also require a real Editor compile/readback.

For a live transport check, install the public SDK used by Harness 0.2.2-rc.5 into an isolated temporary directory with `npm install --prefix <temp-sdk-dir> --ignore-scripts --no-audit --no-fund @modelcontextprotocol/client@2.2.0`, then run `node Tests~/ClientConfiguration/HarnessSdkSmoke.mjs <temp-sdk-dir> [MCP URL]` while Unity's MCP server is running. It performs initialize, tools/list and a read-only test_connection call, without an LLM or API key. This validates SDK/transport compatibility; it does not test a model's tool selection.
