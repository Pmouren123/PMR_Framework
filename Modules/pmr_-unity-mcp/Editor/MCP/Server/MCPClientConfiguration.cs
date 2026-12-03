// Copyright (C) PMR. Licensed under MIT.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    // Keep client formats independent of Unity and of the machine running the editor.
    internal static class MCPClientConfiguration
    {
        internal const string DeepSeekTargetName = "DeepSeek Harness";
        private const string BeginMarker = "# BEGIN PMR Unity MCP";
        private const string EndMarker = "# END PMR Unity MCP";

        internal static string ExpandUserPath(string path, string userHome)
        {
            if (path == "~") return Path.GetFullPath(userHome);
            if (path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
                path = Path.Combine(userHome, path.Substring(2));
            return Path.GetFullPath(path);
        }

        internal static string GetDeepSeekConfigPath(string userHome, string dshHome)
        {
            var root = string.IsNullOrWhiteSpace(dshHome) ? Path.Combine(userHome, ".dsh") : dshHome;
            return Path.Combine(ExpandUserPath(root, userHome), "cordis.patch.yml");
        }

        internal static string CreateDeepSeekPatch(string serverUrl)
        {
            if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new ArgumentException("Expected an HTTP MCP endpoint.", nameof(serverUrl));

            // A separate client row leaves the manager's complete servers map untouched.
            return BeginMarker + "\n" +
                   "- insert:\n" +
                   "    - id: pmr-unity-mcp\n" +
                   "      name: '@deepseek-ai/dsh-mcp-client'\n" +
                   "      config:\n" +
                   "        serverName: pmr\n" +
                   "        transport: streamable-http\n" +
                   "        url: '" + serverUrl.Replace("'", "''") + "'\n" +
                   EndMarker + "\n";
        }

        internal static string MergeDeepSeekPatch(string content, string serverUrl)
        {
            content = content ?? string.Empty;
            var newline = content.Contains("\r\n") ? "\r\n" : "\n";
            var block = CreateDeepSeekPatch(serverUrl).Replace("\n", newline);
            var starts = Regex.Matches(content, "(?m)^" + Regex.Escape(BeginMarker) + "\\r?$");
            var ends = Regex.Matches(content, "(?m)^" + Regex.Escape(EndMarker) + "\\r?$");
            if (starts.Count != ends.Count || starts.Count > 1 ||
                (starts.Count == 1 && starts[0].Index >= ends[0].Index))
                throw new FormatException("PMR 配置标记不完整或重复。请修复标记，或复制配置到独立 --patch 文件。");

            if (starts.Count == 1)
            {
                var start = starts[0].Index;
                var end = ends[0].Index + ends[0].Length;
                if (end < content.Length && content[end] == '\n') end++;
                return content.Substring(0, start) + block + content.Substring(end);
            }

            // Preserve arbitrary YAML tags, comments and unrelated entries verbatim.
            // Only append to a conventional block sequence, never guess at flow YAML.
            var meaningfulLines = content.Split('\n')
                .Select(line => line.TrimEnd('\r'))
                .Where(line => !string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith("#", StringComparison.Ordinal))
                .ToArray();
            if (meaningfulLines.Length == 1 && Regex.IsMatch(meaningfulLines[0], @"^\[\s*\]\s*(#.*)?$"))
            {
                content = Regex.Replace(content, @"(?m)^\[\s*\]\s*(#[^\r\n]*)?\r?$", "$1");
            }
            else if (meaningfulLines.Length > 0 &&
                     (!Regex.IsMatch(meaningfulLines[0], @"^-(\s|$)") ||
                      meaningfulLines.Any(line => Regex.IsMatch(line, @"^(---|\.\.\.|%)(\s|$)"))))
            {
                throw new FormatException("现有 Harness patch 不是普通 YAML 列表。原文件未改动；请复制配置到独立文件，并通过 dsh web --patch <文件路径> 加载。");
            }

            if (Regex.IsMatch(content, @"(?m)^[ \t]*(?:-[ \t]+)?(id:[ \t]*['"" ]*pmr-unity-mcp|serverName:[ \t]*['"" ]*pmr)[ \t]*['""]?[ \t]*(#.*)?\r?$"))
                throw new FormatException("已有手动 PMR 配置。请先合并或移除重复项，避免 Harness 注册同名服务器。");

            return content + (content.Length > 0 && !content.EndsWith("\n", StringComparison.Ordinal) ? newline : string.Empty) + block;
        }

        internal static void WriteDeepSeekConfiguration(string configPath, string serverUrl)
        {
            var exists = File.Exists(configPath);
            var previous = exists ? File.ReadAllText(configPath) : string.Empty;
            var updated = MergeDeepSeekPatch(previous, serverUrl);
            if (exists && previous == updated) return;
            var directory = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            if (exists) File.Copy(configPath, configPath + ".pmr.bak", true);
            File.WriteAllText(configPath, updated, new UTF8Encoding(false));
        }

        internal static bool IsDeepSeekConfigured(string content, string serverUrl)
        {
            try
            {
                return !string.IsNullOrEmpty(content) && content.Contains(BeginMarker) &&
                       string.Equals(content, MergeDeepSeekPatch(content, serverUrl), StringComparison.Ordinal);
            }
            catch (FormatException) { return false; }
        }
    }
}
