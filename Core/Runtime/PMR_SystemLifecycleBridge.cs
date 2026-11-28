using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    /// <summary>Unity notifications only; PMR business hooks are dispatched by the framework scheduler.</summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class PMR_SystemLifecycleBridge : MonoBehaviour
    {
        private readonly List<PMR_BaseSystem> systems = new List<PMR_BaseSystem>();

        private void Awake() => Discover();
        private void Start() => Discover();

        internal void Track(PMR_BaseSystem system)
        {
            if (!systems.Contains(system)) systems.Add(system);
        }

        private void Discover()
        {
            foreach (PMR_BaseSystem system in GetComponents<PMR_BaseSystem>())
            {
                if (systems.Contains(system)) continue;
                Track(system);
                RegisterDeclaredSystem(system);
            }
        }

        internal static void RegisterDeclaredSystem(PMR_BaseSystem system)
        {
            if (system == null || PMR_RuntimeRegistry.IsCreatingSystem ||
                !PMR_RuntimeRegistry.TryGetSystemRegistration(system.GetType(), out var registration)) return;
            if (PMR_Framework.Instance?.SystemMgr?.IsRegistered(system) == true) return;

            if (registration.Scope == PMR_RegistrationScope.Global)
                PMR_Framework.RegisterSystem(FrameworkType.Main, system);
            else
            {
                string key = registration.SceneKey;
                if (string.IsNullOrEmpty(key))
                    key = PMR_SceneRuntime.FindSceneFramework(system.gameObject.scene)?.FrameworkKey;
                if (!string.IsNullOrEmpty(key)) PMR_Framework.RegisterSystem(FrameworkType.Scene, key, system);
            }
        }

        private void OnDestroy()
        {
            var errors = new PMR_LifecycleErrors();
            for (int i = systems.Count - 1; i >= 0; i--)
            {
                PMR_BaseSystem system = systems[i];
                if (!ReferenceEquals(system, null))
                    errors.Capture(system.UnRegisterSystem, "Unity destruction of " + system.GetType().FullName);
            }
            systems.Clear();
            try { errors.ThrowIfAny("Unity System destruction cleanup failed"); }
            catch (System.Exception error) { Debug.LogException(error, this); }
        }
    }
}
