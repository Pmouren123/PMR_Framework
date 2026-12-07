#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace PMR
{
    internal interface IPMR_ManagedEventDiagnostics
    {
        void SetRegistered(bool value);
    }

    /// <summary>Optional diagnostics contract; custom IPMR_Event implementations need not implement it.</summary>
    public interface IPMR_EventCallerDiagnostics
    {
        IReadOnlyList<PMR_EventCallerInfo> GetCallers();
    }

    /// <summary>An observed Invoke call site, not a declaration or a retained caller object.</summary>
    public readonly struct PMR_EventCallerInfo
    {
        internal PMR_EventCallerInfo(Type type, string method, string file, int line, int count, DateTime lastCall)
        {
            DeclaringType = type;
            MethodName = method;
            SourceFile = file;
            SourceLine = line;
            InvokeCount = count;
            LastInvocationUtc = lastCall;
        }

        public Type DeclaringType { get; }
        public string MethodName { get; }
        public string SourceFile { get; }
        public int SourceLine { get; }
        public int InvokeCount { get; }
        public DateTime LastInvocationUtc { get; }
    }

    internal sealed class PMR_EventCallerTracker
    {
        internal const int Capacity = 64;
        private readonly List<PMR_EventCallerInfo> callers = new List<PMR_EventCallerInfo>();

        // Record is called directly by Invoke, so frame 2 is the business caller.
        // Player builds omit this entire type; Editor recording is enabled explicitly.
        [Conditional("UNITY_EDITOR"), Conditional("PMR_EVENT_DIAGNOSTICS")]
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Record(ref PMR_EventCallerTracker tracker)
        {
            if (!PMR_EventStats.Enabled || !PMR_EventStats.CaptureCallers) return;
            var stack = new StackTrace(2, true);
            var frame = stack.GetFrame(0);
            // The center facade is an implementation frame; attribute the business caller.
            if (frame?.GetMethod()?.DeclaringType == typeof(PMR_EventCenter)) frame = stack.GetFrame(1);
            var method = frame?.GetMethod();
            if (method == null) return;
            if (tracker == null) tracker = new PMR_EventCallerTracker();
            string name = (method.DeclaringType?.FullName ?? "<unknown>") + "." + method.Name;
            string file = frame.GetFileName() ?? string.Empty;
            int line = frame.GetFileLineNumber();
            int count = 1;
            for (int i = 0; i < tracker.callers.Count; i++)
            {
                var previous = tracker.callers[i];
                if (previous.MethodName != name || previous.SourceFile != file || previous.SourceLine != line) continue;
                count = previous.InvokeCount + 1;
                tracker.callers.RemoveAt(i);
                break;
            }
            if (tracker.callers.Count == Capacity) tracker.callers.RemoveAt(0);
            tracker.callers.Add(new PMR_EventCallerInfo(method.DeclaringType, name, file, line, count, DateTime.UtcNow));
        }

        internal IReadOnlyList<PMR_EventCallerInfo> Snapshot()
        {
            var result = new List<PMR_EventCallerInfo>(callers);
            result.Reverse();
            return result;
        }
    }
}

#endif
