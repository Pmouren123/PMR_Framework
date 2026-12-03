using System;
using System.IO;
using PMR.UnityMCP.Editor.MCP.Server;

internal static class Program
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }

    private static void Refuses(string content)
    {
        try { MCPClientConfiguration.MergeDeepSeekPatch(content, "http://127.0.0.1:8765/"); }
        catch (FormatException) { checks++; return; }
        throw new Exception("Expected refusal: " + content);
    }

    public static void Main(string[] args)
    {
        const string url = "http://127.0.0.1:8765/";
        const string otherUrl = "http://127.0.0.1:9123/";
        var homeA = Path.Combine(Path.GetTempPath(), "PMR user A");
        var homeB = Path.Combine(Path.GetTempPath(), "PMR 用户 B");
        Check(MCPClientConfiguration.GetDeepSeekConfigPath(homeA, null) == Path.Combine(homeA, ".dsh", "cordis.patch.yml"), "Default user home");
        Check(MCPClientConfiguration.GetDeepSeekConfigPath(homeB, " ") == Path.Combine(homeB, ".dsh", "cordis.patch.yml"), "A different machine/user and blank environment");
        Check(MCPClientConfiguration.GetDeepSeekConfigPath(homeB, "~/Harness data") == Path.Combine(homeB, "Harness data", "cordis.patch.yml"), "DSH_HOME tilde expansion and spaces");
        Check(MCPClientConfiguration.GetDeepSeekConfigPath(homeA, homeB) == Path.Combine(homeB, "cordis.patch.yml"), "Explicit DSH_HOME");
        Check(MCPClientConfiguration.ExpandUserPath("~\\Harness", homeA) == Path.Combine(homeA, "Harness"), "Windows-style tilde");

        var generated = MCPClientConfiguration.MergeDeepSeekPatch("", url);
        Check(generated.Contains("transport: streamable-http") && generated.Contains("@deepseek-ai/dsh-mcp-client"), "Native Harness format");
        Check(!generated.Contains(homeA) && !generated.Contains(homeB), "Shareable content contains no machine path");
        Check(MCPClientConfiguration.IsDeepSeekConfigured(generated, url) && !MCPClientConfiguration.IsDeepSeekConfigured(generated, otherUrl), "Status checks PMR and active port");
        Check(!MCPClientConfiguration.IsDeepSeekConfigured("[]", url), "An existing file is not a configured server");
        Check(MCPClientConfiguration.MergeDeepSeekPatch(generated, url) == generated, "Repeat configure is idempotent");
        var updated = MCPClientConfiguration.MergeDeepSeekPatch(generated, otherUrl);
        Check(!updated.Contains(url) && updated.Contains(otherUrl), "Port changes replace the managed block");

        var other = "# user configuration\r\n- id: model\r\n  config:\r\n    key: !!js process.env.DEEPSEEK_API_KEY\r\n";
        var merged = MCPClientConfiguration.MergeDeepSeekPatch(other, url);
        Check(merged.StartsWith(other) && !merged.Replace("\r\n", "").Contains("\n"), "Preserve unrelated YAML tags/comments and CRLF");
        Check(MCPClientConfiguration.MergeDeepSeekPatch(merged + "# after\r\n", otherUrl).EndsWith("# after\r\n"), "Preserve suffix after managed block");
        Check(MCPClientConfiguration.MergeDeepSeekPatch("# empty patch\n[]\n", url).StartsWith("# empty patch\n"), "Handle Harness empty flow-list default");
        Check(MCPClientConfiguration.MergeDeepSeekPatch("# only comments\n", url).StartsWith("# only comments\n"), "Handle comments-only file");
        Refuses("[ { id: other } ]");
        Refuses("servers: {}");
        Refuses("- id: other\n...\n");
        Refuses("# BEGIN PMR Unity MCP\n- insert: []\n");
        Refuses(generated + generated);
        Refuses("- insert:\n    - id: manual\n      config:\n        serverName: pmr\n");
        Refuses("- insert:\n    - id: pmr-unity-mcp\n");

        var temp = Path.Combine(Path.GetTempPath(), "pmr-harness-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var path = Path.Combine(temp, "nested folder", "cordis.patch.yml");
            MCPClientConfiguration.WriteDeepSeekConfiguration(path, url);
            Check(File.ReadAllText(path) == generated && !File.Exists(path + ".pmr.bak"), "Fresh machine configuration creates parent directories");
            MCPClientConfiguration.WriteDeepSeekConfiguration(path, otherUrl);
            Check(File.ReadAllText(path + ".pmr.bak") == generated, "Back up previous config before update");
            MCPClientConfiguration.WriteDeepSeekConfiguration(path, otherUrl);
            Check(File.ReadAllText(path + ".pmr.bak") == generated, "Idempotent write preserves backup");
            File.WriteAllText(path, "{ invalid-for-patch: true }");
            try { MCPClientConfiguration.WriteDeepSeekConfiguration(path, url); }
            catch (FormatException) { }
            Check(File.ReadAllText(path) == "{ invalid-for-patch: true }", "Refusal leaves existing file unchanged");
            Check(File.ReadAllText(path + ".pmr.bak") == generated, "Refusal also leaves backup unchanged");
        }
        finally { Directory.Delete(temp, true); }

        // Optional export for an independent YAML parser / official Harness smoke check.
        if (args.Length > 0) File.WriteAllText(args[0], generated);
        Console.WriteLine($"Passed {checks} client configuration checks.");
    }
}
