// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Text;
using UnityEngine;

namespace PMR.UnityMCP.Editor.Services.UnityLogs
{
    internal class UnityLogsRepository : IDisposable
    {
        private const int MaxLogs = 200;
        private readonly LogEntry[] _logs = new LogEntry[MaxLogs];
        private readonly object _lock = new object();
        private Application.LogCallback _listener;
        private int _head;
        private int _count;
        private long _generation;
        private bool _isListening;
        private bool _disposed;

        public void StartListening()
        {
            lock (_lock)
            {
                if (_disposed || _isListening) return;
                _isListening = true;
                var generation = ++_generation;
                _listener = (message, stack, type) => OnLogReceived(message, stack, type, generation);
                Application.logMessageReceivedThreaded += _listener;
            }
        }

        public void StopListening()
        {
            lock (_lock)
            {
                if (!_isListening) return;
                _isListening = false;
                _generation++;
                Application.logMessageReceivedThreaded -= _listener;
                _listener = null;
            }
        }

        public string GetRecentLogs(string logType = "all", int count = 30, int sinceSeconds = 0)
        {
            // This method and the threaded listener use managed code only.
            count = Math.Max(1, Math.Min(MaxLogs, count));
            var filter = (logType ?? "all").ToLowerInvariant();
            var cutoff = sinceSeconds > 0 ? DateTime.Now.AddSeconds(-sinceSeconds) : (DateTime?)null;
            LogEntry[] snapshot;
            lock (_lock)
            {
                snapshot = new LogEntry[_count];
                for (var i = 0; i < _count; i++)
                    snapshot[i] = _logs[(_head - 1 - i + MaxLogs) % MaxLogs];
            }
            if (snapshot.Length == 0) return null;
            var sb = new StringBuilder();
            var matchCount = 0;
            for (var i = 0; i < snapshot.Length && matchCount < count; i++)
            {
                var entry = snapshot[i];
                if (cutoff.HasValue && entry.Timestamp < cutoff.Value || !MatchesFilter(entry.Type, filter)) continue;
                sb.AppendLine($"[{ToLabel(entry.Type)}] {FirstLine(entry.Message)}");
                matchCount++;
            }
            if (matchCount == 0)
                return sinceSeconds > 0 ? $"No {filter} entries found in cached logs from the last {sinceSeconds} second(s)"
                    : $"No {filter} entries found in cached logs";
            var suffix = sinceSeconds > 0 ? $", last {sinceSeconds}s" : string.Empty;
            return $"Console logs ({matchCount} entries, filter: {filter}, source: cache{suffix}):\n{sb}";
        }

        public void Clear()
        {
            lock (_lock)
            {
                Array.Clear(_logs, 0, _logs.Length);
                _head = 0; _count = 0;
            }
        }

        private void OnLogReceived(string message, string stackTrace, LogType type, long generation)
        {
            if (string.IsNullOrEmpty(message) || message.StartsWith("[PMR]", StringComparison.Ordinal) ||
                message.StartsWith("[PMR MCP Server]", StringComparison.Ordinal)) return;
            lock (_lock)
            {
                if (_disposed || !_isListening || generation != _generation) return;
                _logs[_head] = new LogEntry { Message = message, StackTrace = stackTrace, Type = type, Timestamp = DateTime.Now };
                _head = (_head + 1) % MaxLogs;
                if (_count < MaxLogs) _count++;
            }
        }

        private static bool MatchesFilter(LogType type, string filter)
        {
            switch (filter)
            {
                case "error": return type == LogType.Error || type == LogType.Assert || type == LogType.Exception;
                case "warning": return type == LogType.Warning;
                case "log": return type == LogType.Log;
                default: return true;
            }
        }
        private static string ToLabel(LogType type)
        {
            switch (type)
            {
                case LogType.Warning: return "WARN";
                case LogType.Error: case LogType.Assert: case LogType.Exception: return "ERROR";
                default: return "LOG";
            }
        }
        private static string FirstLine(string message)
        {
            if (string.IsNullOrEmpty(message)) return string.Empty;
            var end = message.IndexOf('\n');
            return end < 0 ? message : message.Substring(0, end);
        }
        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                StopListening();
                Clear();
            }
        }
        private struct LogEntry
        {
            public string Message;
            public string StackTrace;
            public LogType Type;
            public DateTime Timestamp;
        }
    }
}
