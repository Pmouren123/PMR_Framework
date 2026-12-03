// Optional live check with the same public MCP SDK version used by Harness.
// Install @modelcontextprotocol/client@2.2.0 in a temporary directory first.
import { createRequire } from 'node:module';
import path from 'node:path';

if (!process.argv[2]) throw new Error('Usage: node HarnessSdkSmoke.mjs <SDK install directory> [MCP URL]');
const sdkRequire = createRequire(path.resolve(process.argv[2], 'package.json'));
const { Client, StreamableHTTPClientTransport } = sdkRequire('@modelcontextprotocol/client');
const client = new Client({ name: 'pmr-harness-compatibility-check', version: '1.0.0' }, { capabilities: {} });
try {
    await client.connect(new StreamableHTTPClientTransport(new URL(process.argv[3] || 'http://127.0.0.1:8765/')));
    const { tools } = await client.listTools();
    const definition = tools.find(tool => tool.name === 'test_connection');
    if (!definition) throw new Error('test_connection missing from the exported catalog');
    const result = await client.callTool({ name: 'test_connection', arguments: {} }, { toolDefinition: definition, timeout: 10000 });
    if (result.isError || !result.content?.some(block => block.type === 'text' && block.text.includes('PMR')))
        throw new Error('Invalid test_connection result');
    console.log(JSON.stringify({ ok: true, server: client.getServerVersion(), tools: tools.length, test_connection: 'passed' }));
} finally {
    await client.close();
}
