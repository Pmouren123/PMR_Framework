using System;
using System.Collections.Generic;

namespace PMR
{
    /// <summary>One repository per framework owner. Lookups never create or cross owners.</summary>
    internal sealed class PMR_EventCenterMgr
    {
        private readonly Dictionary<Type, PMR_EventCenter> centers = new Dictionary<Type, PMR_EventCenter>();
        private readonly PMR_RegistrationScope scope;
        private readonly string key;
        private bool clearing;

        internal PMR_EventCenterMgr(PMR_RegistrationScope scope, string key = "")
        {
            this.scope = scope;
            this.key = key ?? string.Empty;
        }

        internal IReadOnlyList<PMR_EventCenter> Snapshot() => new List<PMR_EventCenter>(centers.Values);
        internal T Get<T>() where T : PMR_EventCenter => centers.TryGetValue(typeof(T), out var center) ? (T)center : null;

        internal bool Register(PMR_EventCenter center)
        {
            if (clearing || center == null || centers.ContainsKey(center.GetType())) return false;
            if (PMR_RuntimeRegistry.TryGetEventCenterRegistration(center.GetType(), out var registration) &&
                (registration.Scope != scope || (!string.IsNullOrEmpty(registration.SceneKey) && registration.SceneKey != key)))
                return false;
            if (!center.Bind(scope, key)) return false;
            centers.Add(center.GetType(), center);
            return true;
        }

        internal T Create<T>() where T : PMR_EventCenter, new()
        {
            if (clearing || centers.ContainsKey(typeof(T)) ||
                PMR_RuntimeRegistry.TryGetEventCenterRegistration(typeof(T), out _)) return null;
            var center = new T();
            return Register(center) ? center : null;
        }

        internal bool Destroy<T>() where T : PMR_EventCenter
        {
            if (!centers.TryGetValue(typeof(T), out var center)) return false;
            centers.Remove(typeof(T));
            center.Release();
            return true;
        }

        internal void CreateRegistered()
        {
            foreach (var registration in new List<PMR_RuntimeRegistry.EventCenterRegistration>(PMR_RuntimeRegistry.EventCenters))
            {
                if (registration.Scope != scope ||
                    (!string.IsNullOrEmpty(registration.SceneKey) && registration.SceneKey != key) ||
                    centers.ContainsKey(registration.CenterType)) continue;
                var center = registration.Factory();
                if (center == null || center.GetType() != registration.CenterType || !Register(center))
                    throw new InvalidOperationException("Unable to register event center: " + registration.CenterType.FullName);
            }
        }

        internal void Clear()
        {
            if (clearing) return;
            clearing = true;
            var snapshot = new List<PMR_EventCenter>(centers.Values);
            centers.Clear();
            var errors = new PMR_LifecycleErrors();
            try
            {
                for (int i = snapshot.Count - 1; i >= 0; i--)
                    errors.Capture(snapshot[i].Release, snapshot[i].GetType().FullName + " cleanup");
                errors.ThrowIfAny("Event center repository cleanup failed");
            }
            finally { clearing = false; }
        }
    }
}
