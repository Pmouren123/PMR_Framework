using System;
using System.Collections.Generic;
using PMR_System;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// Explicit registrations used by PMR player code. Registration code should run before the
    /// MainFrameWork Awake, typically from a bootstrap component with an earlier execution order.
    /// </summary>
    public static class PMR_RuntimeRegistry
    {
        public const int UseSerializedPriority = int.MinValue;

        public static event Action Resetting;

        private static readonly Dictionary<Type, SystemRegistration> systems =
            new Dictionary<Type, SystemRegistration>();
        private static readonly List<SystemRegistration> systemOrder = new List<SystemRegistration>();
        private static readonly Dictionary<string, ServiceRegistration> services =
            new Dictionary<string, ServiceRegistration>(StringComparer.Ordinal);
        private static readonly List<string> serviceOrder = new List<string>();
        private static readonly Dictionary<Type, Action<object, PMR_ServiceContainer>> injectors =
            new Dictionary<Type, Action<object, PMR_ServiceContainer>>();
        private static readonly Dictionary<Type, Action<PMR_ServiceContainer, object>> systemBindings =
            new Dictionary<Type, Action<PMR_ServiceContainer, object>>();
        private static readonly Dictionary<Type, Func<object>> modelFactories =
            new Dictionary<Type, Func<object>>();
        private static readonly Dictionary<Type, Action<object, object>> modelCopiers =
            new Dictionary<Type, Action<object, object>>();
        private static readonly Dictionary<Type, FlowRegistration> flows =
            new Dictionary<Type, FlowRegistration>();

        internal static void Reset()
        {
            systems.Clear();
            systemOrder.Clear();
            services.Clear();
            serviceOrder.Clear();
            injectors.Clear();
            systemBindings.Clear();
            modelFactories.Clear();
            modelCopiers.Clear();
            flows.Clear();
            Resetting?.Invoke();
        }

        public static void RegisterSystem<T>(
            PMR_RegistrationScope scope = PMR_RegistrationScope.Global,
            int priority = UseSerializedPriority)
            where T : PMR_BaseSystem
        {
            Type type = typeof(T);
            var registration = new SystemRegistration(
                type,
                scope,
                priority,
                gameObject => gameObject.AddComponent<T>(),
                system => system is T);

            if (!systems.ContainsKey(type))
                systemOrder.Add(registration);
            else
            {
                for (int i = 0; i < systemOrder.Count; i++)
                {
                    if (systemOrder[i].SystemType != type) continue;
                    systemOrder[i] = registration;
                    break;
                }
            }

            systems[type] = registration;
        }

        public static void RegisterService<TService, TImplementation>(
            string id,
            Func<TImplementation> factory,
            PMR_ServiceLifetime lifetime = PMR_ServiceLifetime.Singleton,
            PMR_RegistrationScope scope = PMR_RegistrationScope.Global,
            bool registerConcrete = true)
            where TService : class
            where TImplementation : class, TService
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A stable registration id is required.", nameof(id));
            if (factory == null) throw new ArgumentNullException(nameof(factory));

            var registration = new ServiceRegistration(
                typeof(TService),
                typeof(TImplementation),
                () => factory(),
                lifetime,
                scope,
                registerConcrete);

            if (!services.ContainsKey(id))
                serviceOrder.Add(id);
            services[id] = registration;
        }

        public static void RegisterService<TService>(
            string id,
            Func<TService> factory,
            PMR_ServiceLifetime lifetime = PMR_ServiceLifetime.Singleton,
            PMR_RegistrationScope scope = PMR_RegistrationScope.Global)
            where TService : class
        {
            RegisterService<TService, TService>(id, factory, lifetime, scope, false);
        }

        public static void RegisterInjector<T>(Action<T, PMR_ServiceContainer> injector)
            where T : class
        {
            if (injector == null) throw new ArgumentNullException(nameof(injector));
            injectors[typeof(T)] = (target, container) =>
            {
                if (target is T typedTarget)
                    injector(typedTarget, container);
            };
        }

        public static void RegisterSystemBinding<T>(Action<PMR_ServiceContainer, T> binding)
            where T : class, ISystem
        {
            if (binding == null) throw new ArgumentNullException(nameof(binding));
            systemBindings[typeof(T)] = (container, system) =>
            {
                if (system is T typedSystem)
                    binding(container, typedSystem);
            };
        }

        /// <summary>Registers construction and state-copy metadata, never a Model instance.</summary>
        public static void RegisterModelFactory<T>(Func<T> factory, Action<T, T> copyState = null)
            where T : class
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            modelFactories[typeof(T)] = () => factory();

            if (copyState != null)
            {
                modelCopiers[typeof(T)] = (target, source) =>
                {
                    if (target is T typedTarget && source is T typedSource)
                        copyState(typedTarget, typedSource);
                };
            }
        }

        public static void RegisterFlow<T>(
            PMR_FlowAttribute[] declaredFlows = null,
            PMR_FlowBeforeAttribute[] before = null,
            PMR_FlowAfterAttribute[] after = null)
        {
            flows[typeof(T)] = new FlowRegistration(declaredFlows, before, after);
        }

        internal static IReadOnlyList<SystemRegistration> Systems => systemOrder;

        internal static bool TryGetSystemDefaults(
            object system,
            out PMR_RegistrationScope scope,
            out int priority)
        {
            if (system != null && systems.TryGetValue(system.GetType(), out SystemRegistration registration))
            {
                scope = registration.Scope;
                priority = registration.Priority;
                return true;
            }

            scope = PMR_RegistrationScope.Global;
            priority = UseSerializedPriority;
            return false;
        }

        internal static int ResolveSystemPriority(object system, int serializedPriority)
        {
            return TryGetSystemDefaults(system, out _, out int registeredPriority) &&
                   registeredPriority != UseSerializedPriority
                ? registeredPriority
                : serializedPriority;
        }

        internal static void ApplyServices(PMR_ServiceContainer container, PMR_RegistrationScope scope)
        {
            if (container == null) return;

            for (int i = 0; i < serviceOrder.Count; i++)
            {
                ServiceRegistration registration = services[serviceOrder[i]];
                if (registration.Scope != scope) continue;
                container.Register(registration);
            }
        }

        internal static void ApplySystemBinding(PMR_ServiceContainer container, object system)
        {
            if (container == null || system == null) return;
            if (systemBindings.TryGetValue(system.GetType(), out Action<PMR_ServiceContainer, object> binding))
                binding(container, system);
        }

        internal static void Inject(PMR_ServiceContainer container, object target)
        {
            if (container == null || target == null) return;
            if (injectors.TryGetValue(target.GetType(), out Action<object, PMR_ServiceContainer> injector))
                injector(target, container);
        }

        internal static bool TryCreateModel<T>(out T model) where T : class
        {
            if (modelFactories.TryGetValue(typeof(T), out Func<object> factory) && factory() is T typedModel)
            {
                model = typedModel;
                return true;
            }

            model = null;
            return false;
        }

        public static bool TryCopyModel(object target, object source)
        {
            if (target == null || source == null || target.GetType() != source.GetType())
                return false;
            if (!modelCopiers.TryGetValue(target.GetType(), out Action<object, object> copier))
                return false;

            copier(target, source);
            return true;
        }

        internal static PMR_FlowAttribute[] GetFlows(Type type)
        {
            return type != null && flows.TryGetValue(type, out FlowRegistration registration)
                ? registration.Flows
                : Array.Empty<PMR_FlowAttribute>();
        }

        internal static PMR_FlowBeforeAttribute[] GetFlowBefore(Type type)
        {
            return type != null && flows.TryGetValue(type, out FlowRegistration registration)
                ? registration.Before
                : Array.Empty<PMR_FlowBeforeAttribute>();
        }

        internal static PMR_FlowAfterAttribute[] GetFlowAfter(Type type)
        {
            return type != null && flows.TryGetValue(type, out FlowRegistration registration)
                ? registration.After
                : Array.Empty<PMR_FlowAfterAttribute>();
        }

        internal sealed class SystemRegistration
        {
            public SystemRegistration(Type systemType, PMR_RegistrationScope scope, int priority,
                Func<GameObject, PMR_BaseSystem> factory, Func<ISystem, bool> matches)
            {
                SystemType = systemType;
                Scope = scope;
                Priority = priority;
                Factory = factory;
                Matches = matches;
            }

            public Type SystemType { get; }
            public PMR_RegistrationScope Scope { get; }
            public int Priority { get; }
            public Func<GameObject, PMR_BaseSystem> Factory { get; }
            public Func<ISystem, bool> Matches { get; }
        }

        internal sealed class ServiceRegistration
        {
            public ServiceRegistration(Type serviceType, Type implementationType, Func<object> factory,
                PMR_ServiceLifetime lifetime, PMR_RegistrationScope scope, bool registerConcrete)
            {
                ServiceType = serviceType;
                ImplementationType = implementationType;
                Factory = factory;
                Lifetime = lifetime;
                Scope = scope;
                RegisterConcrete = registerConcrete;
            }

            public Type ServiceType { get; }
            public Type ImplementationType { get; }
            public Func<object> Factory { get; }
            public PMR_ServiceLifetime Lifetime { get; }
            public PMR_RegistrationScope Scope { get; }
            public bool RegisterConcrete { get; }
        }

        private sealed class FlowRegistration
        {
            public FlowRegistration(PMR_FlowAttribute[] declaredFlows, PMR_FlowBeforeAttribute[] before,
                PMR_FlowAfterAttribute[] after)
            {
                Flows = declaredFlows ?? Array.Empty<PMR_FlowAttribute>();
                Before = before ?? Array.Empty<PMR_FlowBeforeAttribute>();
                After = after ?? Array.Empty<PMR_FlowAfterAttribute>();
            }

            public PMR_FlowAttribute[] Flows { get; }
            public PMR_FlowBeforeAttribute[] Before { get; }
            public PMR_FlowAfterAttribute[] After { get; }
        }
    }
}
