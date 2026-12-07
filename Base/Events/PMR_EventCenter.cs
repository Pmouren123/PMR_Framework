using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine.Events;

namespace PMR
{
    /// <summary>Common inspection and cleanup contract for managed events.</summary>
    public interface IPMR_Event
    {
        int SubscriberCount { get; }
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        int InvokeCount { get; }
        IReadOnlyList<PMR_EventSubscriberInfo> GetSubscribers();
#endif
        void Clear();
    }

    /// <summary>A typed collection of events owned by one Global or Scene framework.</summary>
    /// <remarks>Create named events in the constructor with CreateEvent. Framework exit clears
    /// every owned event; a released center cannot be registered again. No business lifecycle hooks.</remarks>
    public abstract class PMR_EventCenter
    {
        private readonly Dictionary<string, IPMR_Event> events = new Dictionary<string, IPMR_Event>(StringComparer.Ordinal);
        private readonly ReadOnlyDictionary<string, IPMR_Event> eventView;
        private bool released;

        protected PMR_EventCenter() { eventView = new ReadOnlyDictionary<string, IPMR_Event>(events); }

        public bool IsRegistered { get; private set; }
        public PMR_RegistrationScope Scope { get; private set; }
        public string FrameworkKey { get; private set; } = string.Empty;
        public IReadOnlyDictionary<string, IPMR_Event> Events => eventView;

        public bool HasEvent(string name) => !released && name != null && events.ContainsKey(name);
        public bool HasEvent<T>(string name) => !released && name != null && events.TryGetValue(name, out var ev) && ev is PMR_Event<T>;

        public void Register(string name, UnityAction listener) => RequireEvent<PMR_Event>(name).Register(listener);
        public void Register(string name, UnityAction listener, int triggerCount) => RequireEvent<PMR_Event>(name).Register(listener, triggerCount);
        public void Register<T>(string name, UnityAction<T> listener) => RequireEvent<PMR_Event<T>>(name).Register(listener);
        public void Register<T>(string name, UnityAction<T> listener, int triggerCount) => RequireEvent<PMR_Event<T>>(name).Register(listener, triggerCount);
        public void UnRegister(string name, UnityAction listener)
        { if (IsRegistered && !released) RequireEvent<PMR_Event>(name).UnRegister(listener); }
        public void UnRegister<T>(string name, UnityAction<T> listener)
        { if (IsRegistered && !released) RequireEvent<PMR_Event<T>>(name).UnRegister(listener); }

#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
#endif
        public void Invoke(string name) => RequireEvent<PMR_Event>(name).Invoke();
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
#endif
        public void Invoke<T>(string name, T value) => RequireEvent<PMR_Event<T>>(name).Invoke(value);

        private TEvent RequireEvent<TEvent>(string name) where TEvent : class, IPMR_Event
        {
            if (released) throw new ObjectDisposedException(GetType().Name);
            if (!IsRegistered) throw new InvalidOperationException("Register the event center with a framework before using it.");
            if (string.IsNullOrEmpty(name) || !events.TryGetValue(name, out var ev))
                throw new KeyNotFoundException("Event is not defined: " + name);
            return ev as TEvent ?? throw new InvalidOperationException("Event payload type does not match: " + name);
        }

        protected PMR_Event CreateEvent(string name) => OwnEvent(name, new PMR_Event());
        protected PMR_Event<T> CreateEvent<T>(string name) => OwnEvent(name, new PMR_Event<T>());

        /// <summary>Transfers cleanup ownership of an event to this center. Use for custom event types.</summary>
        protected TEvent OwnEvent<TEvent>(string name, TEvent instance) where TEvent : class, IPMR_Event
        {
            if (released) throw new ObjectDisposedException(GetType().Name);
            if (IsRegistered) throw new InvalidOperationException("Define events before registering the center.");
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("An event name is required.", nameof(name));
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            events.Add(name, instance);
            return instance;
        }

        internal bool Bind(PMR_RegistrationScope scope, string key)
        {
            if (released || IsRegistered) return false;
            Scope = scope;
            FrameworkKey = key ?? string.Empty;
            IsRegistered = true;
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
            foreach (var ev in events.Values)
                (ev as IPMR_ManagedEventDiagnostics)?.SetRegistered(true);
#endif
            return true;
        }

        internal void Release()
        {
            if (released) return;
            released = true;
            IsRegistered = false;
#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
            foreach (var ev in events.Values)
                (ev as IPMR_ManagedEventDiagnostics)?.SetRegistered(false);
#endif
            var errors = new PMR_LifecycleErrors();
            foreach (var pair in events)
                errors.Capture(pair.Value.Clear, GetType().FullName + "." + pair.Key + " event cleanup");
            errors.ThrowIfAny("Event center cleanup failed");
        }
    }
}
