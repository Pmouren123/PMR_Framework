using System;
using System.Collections.Generic;
using PMR_Command;
using PMR_Model;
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

        private static readonly Dictionary<Type, EventCenterRegistration> eventCenters =
            new Dictionary<Type, EventCenterRegistration>();
        internal static IEnumerable<EventCenterRegistration> EventCenters => eventCenters.Values;

        /// <summary>Declares a factory before framework startup; does not construct an instance.</summary>
        public static void RegisterEventCenter<T>(PMR_RegistrationScope scope = PMR_RegistrationScope.Global,
            string sceneKey = null) where T : PMR_EventCenter, new()
        {
            RegisterEventCenter(typeof(T), scope, sceneKey, () => new T());
        }

        public static void RegisterEventCenter(Type centerType, PMR_RegistrationScope scope,
            string sceneKey, Func<PMR_EventCenter> factory)
        {
            if (centerType == null) throw new ArgumentNullException(nameof(centerType));
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            if (centerType.IsAbstract || centerType.ContainsGenericParameters || !typeof(PMR_EventCenter).IsAssignableFrom(centerType))
                throw new ArgumentException("A concrete PMR_EventCenter type is required.", nameof(centerType));
            if (scope != PMR_RegistrationScope.Global && scope != PMR_RegistrationScope.Scene)
                throw new ArgumentOutOfRangeException(nameof(scope));
            eventCenters[centerType] = new EventCenterRegistration(centerType, scope,
                scope == PMR_RegistrationScope.Scene ? sceneKey?.Trim() ?? string.Empty : string.Empty, factory);
        }

        internal static bool TryGetEventCenterRegistration(Type type, out EventCenterRegistration registration)
            => eventCenters.TryGetValue(type, out registration);

        internal sealed class EventCenterRegistration
        {
            internal EventCenterRegistration(Type type, PMR_RegistrationScope scope, string key, Func<PMR_EventCenter> factory)
            { CenterType = type; Scope = scope; SceneKey = key; Factory = factory; }
            internal Type CenterType { get; }
            internal PMR_RegistrationScope Scope { get; }
            internal string SceneKey { get; }
            internal Func<PMR_EventCenter> Factory { get; }
        }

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
        private static readonly Dictionary<Type, ModelRegistration> models =
            new Dictionary<Type, ModelRegistration>();
        private static readonly Dictionary<Type, List<CommandRegistration>> commandsBySystem =
            new Dictionary<Type, List<CommandRegistration>>();
        [ThreadStatic] private static int systemCreationDepth;
        private static readonly Dictionary<Type, Action<object, object>> modelCopiers =
            new Dictionary<Type, Action<object, object>>();
        private static readonly Dictionary<Type, FlowRegistration> flows =
            new Dictionary<Type, FlowRegistration>();

        internal static void Reset()
        {
            eventCenters.Clear();
            systems.Clear();
            systemOrder.Clear();
            services.Clear();
            serviceOrder.Clear();
            injectors.Clear();
            systemBindings.Clear();
            modelFactories.Clear();
            models.Clear();
            commandsBySystem.Clear();
            modelCopiers.Clear();
            flows.Clear();
            Resetting?.Invoke();
        }

        /// <summary>Declares ownership and priority for existing components; never creates a missing System.</summary>
        public static void RegisterSystem<T>(
            PMR_RegistrationScope scope = PMR_RegistrationScope.Global,
            int priority = UseSerializedPriority,
            string sceneKey = null)
            where T : PMR_BaseSystem
        {
            RegisterSystem(
                typeof(T),
                scope,
                priority,
                sceneKey,
                gameObject => CreateSystemComponent<T>(gameObject),
                system => system is T);
        }

        /// <summary>Declares ownership and priority for existing components; never creates a missing System.</summary>
        public static void RegisterSystem(
            Type systemType,
            PMR_RegistrationScope scope = PMR_RegistrationScope.Global,
            int priority = UseSerializedPriority,
            string sceneKey = null)
        {
            if (systemType == null)
                throw new ArgumentNullException(nameof(systemType));
            if (systemType.IsAbstract || !typeof(PMR_BaseSystem).IsAssignableFrom(systemType))
            {
                Debug.LogWarning(
                    "[PMR_RuntimeRegistry] RegisterSystem requires a concrete PMR_BaseSystem type: " +
                    systemType.FullName);
                return;
            }

            RegisterSystem(
                systemType,
                scope,
                priority,
                sceneKey,
                gameObject => CreateSystemComponent(gameObject, systemType),
                system => system != null && systemType.IsInstanceOfType(system));
        }

        public static void RegisterModel<T>(
            PMR_RegistrationScope scope = PMR_RegistrationScope.Global,
            string sceneKey = null) where T : PMR_BaseModel, new()
        {
            RegisterModel(
                typeof(T),
                scope,
                sceneKey,
                () => TryCreateModel(out T model) ? model : new T());
        }

        public static void RegisterModel(
            Type modelType,
            PMR_RegistrationScope scope,
            string sceneKey,
            Func<PMR_BaseModel> factory)
        {
            if (modelType == null)
                throw new ArgumentNullException(nameof(modelType));
            if (factory == null)
                throw new ArgumentNullException(nameof(factory));
            if (modelType.IsAbstract || !typeof(PMR_BaseModel).IsAssignableFrom(modelType))
            {
                Debug.LogWarning(
                    "[PMR_RuntimeRegistry] RegisterModel requires a concrete PMR_BaseModel type: " +
                    modelType.FullName);
                return;
            }

            models[modelType] = new ModelRegistration(
                modelType,
                scope,
                scope == PMR_RegistrationScope.Scene ? sceneKey?.Trim() ?? string.Empty : string.Empty,
                factory);
        }

        public static void RegisterCommand<TSystem, TCommand>()
            where TSystem : PMR_BaseSystem
            where TCommand : BaseCommand, new()
        {
            RegisterCommand(typeof(TSystem), typeof(TCommand), () => new TCommand());
        }

        public static void RegisterCommand(Type systemType, Type commandType, Func<ICommand> factory)
        {
            if (systemType == null)
                throw new ArgumentNullException(nameof(systemType));
            if (commandType == null)
                throw new ArgumentNullException(nameof(commandType));
            if (factory == null)
                throw new ArgumentNullException(nameof(factory));
            if (!typeof(PMR_BaseSystem).IsAssignableFrom(systemType))
            {
                Debug.LogWarning(
                    "[PMR_RuntimeRegistry] RegisterCommand requires a PMR_BaseSystem host type: " +
                    systemType.FullName);
                return;
            }
            if (commandType.IsAbstract || !typeof(ICommand).IsAssignableFrom(commandType))
            {
                Debug.LogWarning(
                    "[PMR_RuntimeRegistry] RegisterCommand requires a concrete ICommand type: " +
                    commandType.FullName);
                return;
            }

            if (!commandsBySystem.TryGetValue(systemType, out List<CommandRegistration> list))
            {
                list = new List<CommandRegistration>();
                commandsBySystem.Add(systemType, list);
            }

            var registration = new CommandRegistration(systemType, commandType, factory);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].CommandType != commandType)
                    continue;
                list[i] = registration;
                return;
            }

            list.Add(registration);
        }

        internal static IEnumerable<ModelRegistration> Models => models.Values;
        internal static bool IsCreatingSystem => systemCreationDepth > 0;

        internal static T CreateSystemComponent<T>(GameObject host) where T : PMR_BaseSystem
        {
            return CreateSystemComponent(host, typeof(T)) as T;
        }

        internal static PMR_BaseSystem CreateSystemComponent(GameObject host, Type systemType)
        {
            if (host == null || systemType == null)
                return null;

            systemCreationDepth++;
            try
            {
                PMR_BaseSystem system = host.AddComponent(systemType) as PMR_BaseSystem;
                if (system != null)
                    system.CreateRegisteredCommands();
                return system;
            }
            finally
            {
                systemCreationDepth--;
            }
        }

        internal static void CreateRegisteredCommands(PMR_BaseSystem system)
        {
            if (system == null)
                return;

            Type systemType = system.GetType();
            Type cursor = systemType;
            while (cursor != null)
            {
                if (commandsBySystem.TryGetValue(cursor, out List<CommandRegistration> registrations))
                {
                    for (int i = 0; i < registrations.Count; i++)
                    {
                        CommandRegistration registration = registrations[i];
                        if (system.ContainsCommandType(registration.CommandType))
                            continue;

                        ICommand command;
                        try
                        {
                            command = registration.Factory();
                        }
                        catch (Exception exception)
                        {
                            Debug.LogWarning(
                                "[PMR_RuntimeRegistry] Failed to create Command '" +
                                registration.CommandType.Name + "' for System '" +
                                systemType.Name + "': " + exception.Message);
                            continue;
                        }

                        if (command != null)
                            system.RegisterCommand(command);
                    }
                }

                if (cursor == typeof(PMR_BaseSystem))
                    break;
                cursor = cursor.BaseType;
            }
        }

        private static void RegisterSystem(
            Type systemType,
            PMR_RegistrationScope scope,
            int priority,
            string sceneKey,
            Func<GameObject, PMR_BaseSystem> factory,
            Func<ISystem, bool> matches)
        {
            var registration = new SystemRegistration(
                systemType,
                scope,
                priority,
                scope == PMR_RegistrationScope.Scene ? sceneKey?.Trim() ?? string.Empty : string.Empty,
                factory,
                matches);

            if (!systems.ContainsKey(systemType))
                systemOrder.Add(registration);
            else
            {
                for (int i = 0; i < systemOrder.Count; i++)
                {
                    if (systemOrder[i].SystemType != systemType) continue;
                    systemOrder[i] = registration;
                    break;
                }
            }

            systems[systemType] = registration;
        }

        internal static bool TryGetSystemRegistration(Type type, out SystemRegistration registration)
        {
            return systems.TryGetValue(type, out registration);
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
                string sceneKey, Func<GameObject, PMR_BaseSystem> factory, Func<ISystem, bool> matches)
            {
                SystemType = systemType;
                Scope = scope;
                Priority = priority;
                SceneKey = sceneKey;
                Factory = factory;
                Matches = matches;
            }

            public Type SystemType { get; }
            public PMR_RegistrationScope Scope { get; }
            public int Priority { get; }
            public string SceneKey { get; }
            public Func<GameObject, PMR_BaseSystem> Factory { get; }
            public Func<ISystem, bool> Matches { get; }
        }

        internal sealed class ModelRegistration
        {
            public ModelRegistration(Type modelType, PMR_RegistrationScope scope, string sceneKey,
                Func<PMR_BaseModel> factory)
            {
                ModelType = modelType;
                Scope = scope;
                SceneKey = sceneKey;
                Factory = factory;
            }

            public Type ModelType { get; }
            public PMR_RegistrationScope Scope { get; }
            public string SceneKey { get; }
            public Func<PMR_BaseModel> Factory { get; }
        }

        internal sealed class CommandRegistration
        {
            public CommandRegistration(Type systemType, Type commandType, Func<ICommand> factory)
            {
                SystemType = systemType;
                CommandType = commandType;
                Factory = factory;
            }

            public Type SystemType { get; }
            public Type CommandType { get; }
            public Func<ICommand> Factory { get; }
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
