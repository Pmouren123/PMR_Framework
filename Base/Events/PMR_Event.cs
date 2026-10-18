using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Events;

namespace PMR
{
    public static class PMR_EventStats
    {
        public static bool Enabled = true;
    }

    public class PMR_Event
    {
        private readonly List<UnityAction> listeners = new List<UnityAction>();
        private readonly Dictionary<UnityAction, int> countTracker = new Dictionary<UnityAction, int>();
        private readonly Dictionary<UnityAction, PMR_SystemRegistrationInfo> scopeTracker =
            new Dictionary<UnityAction, PMR_SystemRegistrationInfo>();
        private UnityAction[] invokeCache = Array.Empty<UnityAction>();
        private readonly List<UnityAction> deadListeners = new List<UnityAction>();

        public int SubscriberCount => listeners.Count;
        public int InvokeCount { get; private set; }

        public IReadOnlyList<PMR_EventSubscriberInfo> GetSubscribers()
        {
            var result = new List<PMR_EventSubscriberInfo>(listeners.Count);
            for (int i = 0; i < listeners.Count; i++)
            {
                UnityAction listener = listeners[i];
                int remaining = countTracker.TryGetValue(listener, out int count) ? count : -1;
                PMR_SystemRegistrationInfo scope = scopeTracker.TryGetValue(listener, out PMR_SystemRegistrationInfo tracked)
                    ? tracked
                    : new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
                result.Add(PMR_RegistrationScopeUtility.FromDelegate(listener, remaining, scope));
            }
            return result;
        }

        public void Register(UnityAction listener)
        {
            Register(listener, PMR_RegistrationScope.Global);
        }

        public void Register(UnityAction listener, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = -1;
            scopeTracker[listener] = new PMR_SystemRegistrationInfo(scope,
                scope == PMR_RegistrationScope.Scene ? sceneName : string.Empty);
        }

        /// <param name="triggerCount">触发次数，触发指定次数后自动注销</param>
        public void Register(UnityAction listener, int triggerCount)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = Math.Max(1, triggerCount);
            scopeTracker[listener] = new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        public void Register(UnityAction listener, int triggerCount, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = Math.Max(1, triggerCount);
            scopeTracker[listener] = new PMR_SystemRegistrationInfo(scope,
                scope == PMR_RegistrationScope.Scene ? sceneName : string.Empty);
        }

        public void UnRegister(UnityAction listener)
        {
            if (listener == null) return;
            listeners.Remove(listener);
            countTracker.Remove(listener);
            scopeTracker.Remove(listener);
        }

        private static bool IsTargetDead(Delegate listener)
        {
            return listener.Target is UnityEngine.Object unityObj && unityObj == null;
        }

        public void Invoke()
        {
            if (PMR_EventStats.Enabled) InvokeCount++;
            int count = listeners.Count;
            if (count == 0) return;

            if (invokeCache.Length < count)
                invokeCache = new UnityAction[count];
            listeners.CopyTo(invokeCache);

            deadListeners.Clear();
            for (int i = 0; i < count; i++)
            {
                var listener = invokeCache[i];
                if (listener == null) continue;

                // 目标对象已销毁, 自动清理
                if (IsTargetDead(listener))
                {
                    deadListeners.Add(listener);
                    continue;
                }

                try
                {
                    listener.Invoke();
                }
                catch (System.Exception ex)
                {
                    UnityEngine.Debug.LogError($"[PMR_Event] 监听器抛出异常, 已跳过:{listener.Target}.{listener.Method.Name}\n{ex}");
                }

                if (countTracker.TryGetValue(listener, out int remaining) && remaining > 0)
                {
                    remaining--;
                    if (remaining <= 0)
                        deadListeners.Add(listener);
                    else
                        countTracker[listener] = remaining;
                }
            }

            CleanupDead();
        }

        private void CleanupDead()
        {
            if (deadListeners.Count == 0) return;
            for (int i = 0; i < deadListeners.Count; i++)
            {
                listeners.Remove(deadListeners[i]);
                countTracker.Remove(deadListeners[i]);
                scopeTracker.Remove(deadListeners[i]);
            }
            deadListeners.Clear();
        }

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

        public void Clear()
        {
            listeners.Clear();
            countTracker.Clear();
            scopeTracker.Clear();
            InvokeCount = 0;
        }
    }

    public class PMR_Event<T>
    {
        private readonly List<UnityAction<T>> listeners = new List<UnityAction<T>>();
        private readonly Dictionary<UnityAction<T>, int> countTracker = new Dictionary<UnityAction<T>, int>();
        private readonly Dictionary<UnityAction<T>, PMR_SystemRegistrationInfo> scopeTracker =
            new Dictionary<UnityAction<T>, PMR_SystemRegistrationInfo>();
        private UnityAction<T>[] invokeCache = Array.Empty<UnityAction<T>>();
        private readonly List<UnityAction<T>> deadListeners = new List<UnityAction<T>>();

        public int SubscriberCount => listeners.Count;
        public int InvokeCount { get; private set; }

        public IReadOnlyList<PMR_EventSubscriberInfo> GetSubscribers()
        {
            var result = new List<PMR_EventSubscriberInfo>(listeners.Count);
            for (int i = 0; i < listeners.Count; i++)
            {
                UnityAction<T> listener = listeners[i];
                int remaining = countTracker.TryGetValue(listener, out int count) ? count : -1;
                PMR_SystemRegistrationInfo scope = scopeTracker.TryGetValue(listener, out PMR_SystemRegistrationInfo tracked)
                    ? tracked
                    : new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
                result.Add(PMR_RegistrationScopeUtility.FromDelegate(listener, remaining, scope));
            }
            return result;
        }

        public void Register(UnityAction<T> listener)
        {
            Register(listener, PMR_RegistrationScope.Global);
        }

        public void Register(UnityAction<T> listener, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = -1;
            scopeTracker[listener] = new PMR_SystemRegistrationInfo(scope,
                scope == PMR_RegistrationScope.Scene ? sceneName : string.Empty);
        }

        /// <param name="triggerCount">触发次数，触发指定次数后自动注销</param>
        public void Register(UnityAction<T> listener, int triggerCount)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = Math.Max(1, triggerCount);
            scopeTracker[listener] = new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        public void Register(UnityAction<T> listener, int triggerCount, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (listener == null) return;
            if (listeners.Contains(listener)) return;
            listeners.Add(listener);
            countTracker[listener] = Math.Max(1, triggerCount);
            scopeTracker[listener] = new PMR_SystemRegistrationInfo(scope,
                scope == PMR_RegistrationScope.Scene ? sceneName : string.Empty);
        }

        public void UnRegister(UnityAction<T> listener)
        {
            if (listener == null) return;
            listeners.Remove(listener);
            countTracker.Remove(listener);
            scopeTracker.Remove(listener);
        }

        private static bool IsTargetDead(Delegate listener)
        {
            return listener.Target is UnityEngine.Object unityObj && unityObj == null;
        }

        public void Invoke(T arg)
        {
            if (PMR_EventStats.Enabled) InvokeCount++;
            int count = listeners.Count;
            if (count == 0) return;

            if (invokeCache.Length < count)
                invokeCache = new UnityAction<T>[count];
            listeners.CopyTo(invokeCache);

            deadListeners.Clear();
            for (int i = 0; i < count; i++)
            {
                var listener = invokeCache[i];
                if (listener == null) continue;

                // 目标对象已销毁, 自动清理
                if (IsTargetDead(listener))
                {
                    deadListeners.Add(listener);
                    continue;
                }

                try
                {
                    listener.Invoke(arg);
                }
                catch (System.Exception ex)
                {
                    UnityEngine.Debug.LogError($"[PMR_Event<{typeof(T).Name}>] 监听器抛出异常, 已跳过:{listener.Target}.{listener.Method.Name}\n{ex}");
                }

                if (countTracker.TryGetValue(listener, out int remaining) && remaining > 0)
                {
                    remaining--;
                    if (remaining <= 0)
                        deadListeners.Add(listener);
                    else
                        countTracker[listener] = remaining;
                }
            }

            CleanupDead();
        }

        private void CleanupDead()
        {
            if (deadListeners.Count == 0) return;
            for (int i = 0; i < deadListeners.Count; i++)
            {
                listeners.Remove(deadListeners[i]);
                countTracker.Remove(deadListeners[i]);
                scopeTracker.Remove(deadListeners[i]);
            }
            deadListeners.Clear();
        }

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

        public void Clear()
        {
            listeners.Clear();
            countTracker.Clear();
            scopeTracker.Clear();
            InvokeCount = 0;
        }
    }
}
