// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    internal enum MCPToolCallStatus { Success, Interrupted, Error }

    internal struct MCPLogEntry
    {
        public long Sequence;
        public DateTime Timestamp;
        public string ToolName;
        public MCPToolCallStatus Status;
        public string ResultSummary;
        public string ImageDataUri;
    }

    /// <summary>Thread-safe history. Construct on the Unity editor thread; notifications return to its context.</summary>
    internal class MCPInteractionLog : IDisposable
    {
        private const string ImageDataUriPrefix = "data:image/png;base64,";
        private readonly MCPLogEntry[] _buffer;
        private readonly Queue<MCPLogEntry> _notifications = new Queue<MCPLogEntry>();
        private readonly object _lock = new object();
        private readonly object _notificationGate = new object();
        private readonly SynchronizationContext _editorContext;
        private readonly int _editorThreadId;
        private Action<MCPLogEntry> _onEntryAdded;
        private int _head;
        private int _count;
        private long _version;
        private long _sequence;
        private bool _dispatchScheduled;
        private bool _draining;
        private bool _disposed;

        public event Action<MCPLogEntry> OnEntryAdded
        {
            add { lock (_lock) { if (!_disposed) _onEntryAdded += value; } }
            remove { lock (_lock) _onEntryAdded -= value; }
        }

        public MCPInteractionLog(int capacity = 200)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            _buffer = new MCPLogEntry[capacity];
            _editorThreadId = Thread.CurrentThread.ManagedThreadId;
            var context = SynchronizationContext.Current;
            _editorContext = context != null && context.GetType() != typeof(SynchronizationContext) ? context : null;
        }

        public void Add(string toolName, MCPToolCallStatus status, string resultSummary)
        {
            bool schedule = false;
            lock (_lock)
            {
                if (_disposed) return;
                // Construct and commit inside the same lock as Clear, including large image summaries.
                var imageDataUri = resultSummary != null && resultSummary.StartsWith(ImageDataUriPrefix, StringComparison.Ordinal)
                    ? resultSummary : null;
                var entry = new MCPLogEntry
                {
                    Sequence = ++_sequence,
                    Timestamp = DateTime.Now, ToolName = toolName, Status = status, ImageDataUri = imageDataUri,
                    ResultSummary = imageDataUri != null ? "Screenshot captured successfully."
                        : resultSummary != null && resultSummary.Length > 200 ? resultSummary.Substring(0, 197) + "..."
                        : resultSummary ?? string.Empty
                };
                _buffer[_head] = entry;
                _head = (_head + 1) % _buffer.Length;
                if (_count < _buffer.Length) _count++;
                if (_onEntryAdded != null)
                {
                    // UI notification retention is bounded by the history capacity too.
                    if (_notifications.Count == _buffer.Length) _notifications.Dequeue();
                    _notifications.Enqueue(entry);
                    if (!_dispatchScheduled) { _dispatchScheduled = true; schedule = true; }
                }
            }
            if (schedule) PostDrain();
        }

        private void PostDrain()
        {
            // Never fall back to a thread-pool callback for UI notifications. Without an editor context,
            // GetEntries on the construction thread can drain pending notifications safely.
            if (_editorContext == null) return;
            try { _editorContext.Post(_ => DrainNotifications(), null); }
            catch { lock (_lock) _dispatchScheduled = false; }
        }

        private void DrainNotifications()
        {
            if (Thread.CurrentThread.ManagedThreadId != _editorThreadId) return;
            lock (_lock)
            {
                if (_disposed || _draining) return;
                _draining = true;
            }
            try
            {
                for (var i = 0; i < 64; i++)
                {
                    lock (_notificationGate)
                    {
                        MCPLogEntry entry;
                        Action<MCPLogEntry> handlers;
                        long version;
                        lock (_lock)
                        {
                            if (_disposed || _notifications.Count == 0) break;
                            entry = _notifications.Dequeue();
                            handlers = _onEntryAdded;
                            version = _version;
                        }
                        if (handlers == null) continue;
                        foreach (Action<MCPLogEntry> handler in handlers.GetInvocationList())
                        {
                            lock (_lock) { if (_disposed || version != _version) break; }
                            // Clear/Dispose coordinate with delivery, but callbacks never hold the buffer
                            // lock: a UI observer may synchronously wait for a worker that adds a log.
                            // A bad subscriber must not fail tools or recursively log errors.
                            try { handler(entry); } catch { }
                        }
                    }
                }
            }
            finally
            {
                bool schedule;
                lock (_lock)
                {
                    _draining = false;
                    schedule = !_disposed && _notifications.Count > 0;
                    _dispatchScheduled = schedule;
                }
                if (schedule) PostDrain();
            }
        }

        public List<MCPLogEntry> GetEntries()
        {
            if (_editorContext == null) DrainNotifications();
            lock (_lock)
            {
                var result = new List<MCPLogEntry>(_count);
                for (var i = 0; i < _count; i++)
                    result.Add(_buffer[(_head - 1 - i + _buffer.Length) % _buffer.Length]);
                return result;
            }
        }

        public void Clear()
        {
            lock (_notificationGate)
            lock (_lock)
            {
                _head = 0; _count = 0; _version++;
                Array.Clear(_buffer, 0, _buffer.Length);
                _notifications.Clear();
            }
        }

        public void Dispose()
        {
            lock (_notificationGate)
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                _onEntryAdded = null;
                Clear();
            }
        }
    }
}
