using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Events;

namespace PMR
{
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
    public static class PMR_EventStats
    {
        public static bool Enabled;
        /// <summary>Editor-only call-site capture. Enabled explicitly by the recording button.</summary>
        public static bool CaptureCallers;
    }

#endif

    public class PMR_Event : IPMR_Event
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        , IPMR_EventCallerDiagnostics, IPMR_ManagedEventDiagnostics
#endif
    {
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        private bool diagnosticsRegistered;
        void IPMR_ManagedEventDiagnostics.SetRegistered(bool value) => diagnosticsRegistered = value;
        private PMR_EventCallerTracker callerTracker;
        public IReadOnlyList<PMR_EventCallerInfo> GetCallers()
            => callerTracker?.Snapshot() ?? Array.Empty<PMR_EventCallerInfo>();
#endif
        private readonly List<UnityAction> listeners = new List<UnityAction>();
        private readonly Dictionary<UnityAction, int> countTracker = new Dictionary<UnityAction, int>();
        private UnityAction[] invokeCache = Array.Empty<UnityAction>();

        public int SubscriberCount => listeners.Count;
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        public int InvokeCount { get; private set; }

        public IReadOnlyList<PMR_EventSubscriberInfo> GetSubscribers()
        {
            var result = new List<PMR_EventSubscriberInfo>(listeners.Count);
            for (int i = 0; i < listeners.Count; i++)
            {
                UnityAction listener = listeners[i];
                int remaining = countTracker.TryGetValue(listener, out int count) ? count : -1;
                result.Add(PMR_EventSubscriberInfo.FromDelegate(listener, remaining));
            }
            return result;
        }
#endif

        public void Register(UnityAction listener)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = -1;
        }

        /// <param name="triggerCount">触发次数，触发指定次数后自动注销</param>
        public void Register(UnityAction listener, int triggerCount)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = Math.Max(1, triggerCount);
        }

        public void UnRegister(UnityAction listener)
        {
            if (listener == null) return;
            listeners.Remove(listener);
            countTracker.Remove(listener);
        }

        private static bool IsTargetDead(Delegate listener)
        {
            return listener.Target is UnityEngine.Object unityObj && unityObj == null;
        }

#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
#endif
        public void Invoke()
        {
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
            if (diagnosticsRegistered && PMR_EventStats.Enabled)
            {
                PMR_EventCallerTracker.Record(ref callerTracker);
                InvokeCount++;
            }
#endif
            int count = listeners.Count;
            if (count == 0) return;

            // Each nested dispatch owns its snapshot until it completes.
            var snapshot = invokeCache.Length >= count ? invokeCache : new UnityAction[count];
            invokeCache = Array.Empty<UnityAction>();
            listeners.CopyTo(snapshot);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var listener = snapshot[i];
                    if (listener == null || !countTracker.TryGetValue(listener, out int remaining)) continue;
                    if (IsTargetDead(listener))
                    {
                        UnRegister(listener);
                        continue;
                    }

                    // Consume before calling so a one-shot cannot invoke itself recursively.
                    if (remaining == 1) UnRegister(listener);
                    else if (remaining > 1) countTracker[listener] = remaining - 1;
                    try { listener.Invoke(); }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[PMR_Event] 监听器抛出异常, 已跳过:{listener.Target}.{listener.Method.Name}\n{ex}");
                    }
                }
            }
            finally
            {
                Array.Clear(snapshot, 0, snapshot.Length);
                if (invokeCache.Length < snapshot.Length) invokeCache = snapshot;
            }
        }

#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        public string DebugAllActionName()
        {
            if (listeners.Count == 0) return "PMR_Event: 无订阅者";

            var sb = new StringBuilder();
            sb.AppendLine($"PMR_Event: {SubscriberCount} 个订阅者, 已触发 {InvokeCount} 次");
            for (int i = 0; i < listeners.Count; i++)
            {
                var d = (Delegate)listeners[i];
                string methodName = d.Method.DeclaringType != null
                    ? $"{d.Method.DeclaringType.Name}.{d.Method.Name}"
                    : d.Method.Name;

                int remaining = countTracker.TryGetValue(listeners[i], out int r) ? r : -1;
                string countInfo = remaining > 0 ? $" (剩余触发次数: {remaining})" : "";

                string targetInfo = d.Target != null ? $" [{d.Target}]" : " [静态]";
                sb.AppendLine($"  [{i}] {methodName}{targetInfo}{countInfo}");
            }

            return sb.ToString().TrimEnd();
        }
#endif

        public void Clear()
        {
            listeners.Clear();
            countTracker.Clear();
            Array.Clear(invokeCache, 0, invokeCache.Length);
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
            InvokeCount = 0;
            callerTracker = null;
#endif
        }
    }

    public class PMR_Event<T> : IPMR_Event
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        , IPMR_EventCallerDiagnostics, IPMR_ManagedEventDiagnostics
#endif
    {
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        private bool diagnosticsRegistered;
        void IPMR_ManagedEventDiagnostics.SetRegistered(bool value) => diagnosticsRegistered = value;
        private PMR_EventCallerTracker callerTracker;
        public IReadOnlyList<PMR_EventCallerInfo> GetCallers()
            => callerTracker?.Snapshot() ?? Array.Empty<PMR_EventCallerInfo>();
#endif
        private readonly List<UnityAction<T>> listeners = new List<UnityAction<T>>();
        private readonly Dictionary<UnityAction<T>, int> countTracker = new Dictionary<UnityAction<T>, int>();
        private UnityAction<T>[] invokeCache = Array.Empty<UnityAction<T>>();

        public int SubscriberCount => listeners.Count;
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        public int InvokeCount { get; private set; }

        public IReadOnlyList<PMR_EventSubscriberInfo> GetSubscribers()
        {
            var result = new List<PMR_EventSubscriberInfo>(listeners.Count);
            for (int i = 0; i < listeners.Count; i++)
            {
                UnityAction<T> listener = listeners[i];
                int remaining = countTracker.TryGetValue(listener, out int count) ? count : -1;
                result.Add(PMR_EventSubscriberInfo.FromDelegate(listener, remaining));
            }
            return result;
        }
#endif

        public void Register(UnityAction<T> listener)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = -1;
        }

        /// <param name="triggerCount">触发次数，触发指定次数后自动注销</param>
        public void Register(UnityAction<T> listener, int triggerCount)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = Math.Max(1, triggerCount);
        }

        public void UnRegister(UnityAction<T> listener)
        {
            if (listener == null) return;
            listeners.Remove(listener);
            countTracker.Remove(listener);
        }

        private static bool IsTargetDead(Delegate listener)
        {
            return listener.Target is UnityEngine.Object unityObj && unityObj == null;
        }

#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
#endif
        public void Invoke(T arg)
        {
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
            if (diagnosticsRegistered && PMR_EventStats.Enabled)
            {
                PMR_EventCallerTracker.Record(ref callerTracker);
                InvokeCount++;
            }
#endif
            int count = listeners.Count;
            if (count == 0) return;

            // Each nested dispatch owns its snapshot until it completes.
            var snapshot = invokeCache.Length >= count ? invokeCache : new UnityAction<T>[count];
            invokeCache = Array.Empty<UnityAction<T>>();
            listeners.CopyTo(snapshot);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var listener = snapshot[i];
                    if (listener == null || !countTracker.TryGetValue(listener, out int remaining)) continue;
                    if (IsTargetDead(listener))
                    {
                        UnRegister(listener);
                        continue;
                    }

                    // Consume before calling so a one-shot cannot invoke itself recursively.
                    if (remaining == 1) UnRegister(listener);
                    else if (remaining > 1) countTracker[listener] = remaining - 1;
                    try { listener.Invoke(arg); }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[PMR_Event<{typeof(T).Name}>] 监听器抛出异常, 已跳过:{listener.Target}.{listener.Method.Name}\n{ex}");
                    }
                }
            }
            finally
            {
                Array.Clear(snapshot, 0, snapshot.Length);
                if (invokeCache.Length < snapshot.Length) invokeCache = snapshot;
            }
        }

#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        public string DebugAllActionName()
        {
            if (listeners.Count == 0) return $"PMR_Event<{typeof(T).Name}>: 无订阅者";

            var sb = new StringBuilder();
            sb.AppendLine($"PMR_Event<{typeof(T).Name}>: {SubscriberCount} 个订阅者, 已触发 {InvokeCount} 次");
            for (int i = 0; i < listeners.Count; i++)
            {
                var d = (Delegate)listeners[i];
                string methodName = d.Method.DeclaringType != null
                    ? $"{d.Method.DeclaringType.Name}.{d.Method.Name}"
                    : d.Method.Name;

                int remaining = countTracker.TryGetValue(listeners[i], out int r) ? r : -1;
                string countInfo = remaining > 0 ? $" (剩余触发次数: {remaining})" : "";

                string targetInfo = d.Target != null ? $" [{d.Target}]" : " [静态]";
                sb.AppendLine($"  [{i}] {methodName}{targetInfo}{countInfo}");
            }

            return sb.ToString().TrimEnd();
        }
#endif

        public void Clear()
        {
            listeners.Clear();
            countTracker.Clear();
            Array.Clear(invokeCache, 0, invokeCache.Length);
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
            InvokeCount = 0;
            callerTracker = null;
#endif
        }
    }
}
