using System;
using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    /// <summary>Panel item name, independent of registration and CLI invocation names.</summary>
    public abstract class PMR_AliasAttribute : Attribute
    {
        protected PMR_AliasAttribute(string alias) { Alias = alias ?? string.Empty; }
        public string Alias { get; }
    }

    /// <summary>Panel folder path, ordered from outermost to innermost.</summary>
    public abstract class PMR_TagAttribute : Attribute
    {
        protected PMR_TagAttribute(params string[] tags) { Tags = tags ?? Array.Empty<string>(); }
        public string[] Tags { get; }
        public string Tag => Tags.Length > 0 ? Tags[0] : string.Empty;
    }

    /// <summary>声明现有 System 组件的框架归属；不会自动创建或挂载缺失组件。</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class RegisterSystemAttribute : Attribute
    {
        public RegisterSystemAttribute(FrameworkType frameworkType)
            : this(frameworkType, string.Empty) { }

        public RegisterSystemAttribute(FrameworkType frameworkType, string sceneKey)
        {
            FrameworkType = frameworkType;
            SceneKey = sceneKey ?? string.Empty;
        }

        public FrameworkType FrameworkType { get; }
        public string SceneKey { get; }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class RegisterModelAttribute : Attribute
    {
        public RegisterModelAttribute(FrameworkType frameworkType)
            : this(frameworkType, string.Empty) { }

        public RegisterModelAttribute(FrameworkType frameworkType, string sceneKey)
        {
            FrameworkType = frameworkType;
            SceneKey = sceneKey ?? string.Empty;
        }

        public FrameworkType FrameworkType { get; }
        public string SceneKey { get; }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
    public class RegisterCommandAttribute : Attribute
    {
        public RegisterCommandAttribute(params Type[] systemTypes)
        {
            SystemTypes = systemTypes ?? Array.Empty<Type>();
        }

        /// <summary>
        /// The host Systems for this Command. A separate Command instance is created for each host.
        /// </summary>
        public Type[] SystemTypes { get; }

        /// <summary>
        /// Backward-compatible access to the first host System.
        /// </summary>
        public Type SystemType => SystemTypes.Length > 0 ? SystemTypes[0] : null;
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class SystemAliasAttribute : PMR_AliasAttribute
    {
        public SystemAliasAttribute(string alias) : base(alias) { }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class SystemTagAttribute : PMR_TagAttribute
    {
        public SystemTagAttribute(params string[] tags) : base(tags) { }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class ModelAliasAttribute : PMR_AliasAttribute
    {
        public ModelAliasAttribute(string alias) : base(alias) { }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class ModelTagAttribute : PMR_TagAttribute
    {
        public ModelTagAttribute(params string[] tags) : base(tags) { }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class SlotAliasAttribute : PMR_AliasAttribute
    {
        public SlotAliasAttribute(string alias) : base(alias) { }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class SlotTagAttribute : PMR_TagAttribute
    {
        public SlotTagAttribute(params string[] tags) : base(tags) { }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class CommandAliasAttribute : PMR_AliasAttribute
    {
        public CommandAliasAttribute(string alias) : base(alias) { }
    }

    /// <summary>Hides a Command from the editor System Panel without changing runtime hosting.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class HideCommandInPanelAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = true)]
    public sealed class CommandTagAttribute : PMR_TagAttribute
    {
        public CommandTagAttribute(params string[] tags) : base(tags) { }
    }

    /// <summary>
    /// Exposes an instance field as an editable Command parameter in the System Panel.
    /// Values belong to the live Command instance; this does not persist them to a scene or asset.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
    public sealed class CommandParameterAttribute : Attribute
    {
        public CommandParameterAttribute(string label = null)
        {
            Label = label;
        }

        public string Label { get; }
    }

    /// <summary>Optional title and testing instructions for a Command in the editor System Panel.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class CommandInstructionAttribute : Attribute
    {
        public CommandInstructionAttribute(string instruction) : this(string.Empty, instruction) { }

        public CommandInstructionAttribute(string title, string instruction)
        {
            Title = title ?? string.Empty;
            Instruction = instruction ?? string.Empty;
        }

        public string Title { get; }
        public string Instruction { get; }
    }

    public enum PMR_ServiceLifetime
    {
        Singleton,
        Transient
    }

    public enum PMR_FlowStage
    {
        Bootstrap,
        ConfigureServices,
        RegisterSystems,
        InitializeSystems,
        AsyncInitializeSystems,
        Runtime,
        SceneEnter,
        SceneExit,
        Shutdown
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class PMR_ServiceAttribute : Attribute
    {
        public PMR_ServiceAttribute() { }

        public PMR_ServiceAttribute(Type serviceType)
        {
            ServiceType = serviceType;
        }

        public Type ServiceType { get; set; }
        public PMR_ServiceLifetime Lifetime { get; set; } = PMR_ServiceLifetime.Singleton;
        public PMR_RegistrationScope Scope { get; set; } = PMR_RegistrationScope.Global;
        public bool RegisterConcrete { get; set; } = true;
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true)]
    public sealed class PMR_InjectAttribute : Attribute
    {
        public PMR_InjectAttribute() { }

        public PMR_InjectAttribute(bool required)
        {
            Required = required;
        }

        public bool Required { get; set; }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class PMR_SystemScopeAttribute : Attribute
    {
        public PMR_SystemScopeAttribute(PMR_RegistrationScope scope)
        {
            Scope = scope;
        }

        public PMR_RegistrationScope Scope { get; }
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class PMR_SystemOrderAttribute : Attribute
    {
        public PMR_SystemOrderAttribute(int priority)
        {
            Priority = priority;
        }

        public int Priority { get; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    public sealed class PMR_FlowAttribute : Attribute
    {
        public PMR_FlowAttribute(PMR_FlowStage stage)
        {
            Stage = stage;
        }

        public PMR_FlowAttribute(PMR_FlowStage stage, int order)
        {
            Stage = stage;
            Order = order;
        }

        public PMR_FlowStage Stage { get; }
        public int Order { get; set; }
        public PMR_RegistrationScope Scope { get; set; } = PMR_RegistrationScope.Global;
        public bool BlocksNextStage { get; set; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    public sealed class PMR_FlowBeforeAttribute : Attribute
    {
        public PMR_FlowBeforeAttribute(Type targetType)
        {
            TargetType = targetType;
        }

        public Type TargetType { get; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    public sealed class PMR_FlowAfterAttribute : Attribute
    {
        public PMR_FlowAfterAttribute(Type targetType)
        {
            TargetType = targetType;
        }

        public Type TargetType { get; }
    }

    public static class PMR_FlowMetadata
    {
        public static PMR_FlowAttribute[] GetFlows(Type type)
        {
            return PMR_RuntimeRegistry.GetFlows(type);
        }

        public static PMR_FlowBeforeAttribute[] GetBefore(Type type)
        {
            return PMR_RuntimeRegistry.GetFlowBefore(type);
        }

        public static PMR_FlowAfterAttribute[] GetAfter(Type type)
        {
            return PMR_RuntimeRegistry.GetFlowAfter(type);
        }
    }

    public sealed class PMR_ServiceContainer
    {
        private readonly PMR_ServiceContainer parent;
        private readonly Dictionary<Type, object> instances = new Dictionary<Type, object>();
        private readonly Dictionary<Type, Func<object>> factories = new Dictionary<Type, Func<object>>();

        public PMR_ServiceContainer(PMR_ServiceContainer parent = null)
        {
            this.parent = parent;
        }

        public void RegisterInstance<T>(T instance)
        {
            RegisterInstance(typeof(T), instance);
        }

        public void RegisterInstance(Type serviceType, object instance)
        {
            if (serviceType == null) throw new ArgumentNullException(nameof(serviceType));
            if (instance == null) throw new ArgumentNullException(nameof(instance));

            instances[serviceType] = instance;
            factories.Remove(serviceType);
        }

        public bool TryResolve<T>(out T service)
        {
            if (TryResolve(typeof(T), out object value) && value is T typed)
            {
                service = typed;
                return true;
            }

            service = default;
            return false;
        }

        public bool TryResolve(Type serviceType, out object service)
        {
            if (serviceType == null)
            {
                service = null;
                return false;
            }

            if (instances.TryGetValue(serviceType, out service) && IsAlive(service))
                return true;

            if (factories.TryGetValue(serviceType, out Func<object> factory))
            {
                service = factory();
                return service != null;
            }

            return parent != null && parent.TryResolve(serviceType, out service);
        }

        public void RegisterSingleton<T>(Func<T> factory) where T : class
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            T instance = factory();
            if (instance == null) return;
            PMR_RuntimeRegistry.Inject(this, instance);
            RegisterInstance(instance);
        }

        public void RegisterTransient<T>(Func<T> factory) where T : class
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            factories[typeof(T)] = () =>
            {
                T instance = factory();
                PMR_RuntimeRegistry.Inject(this, instance);
                return instance;
            };
            instances.Remove(typeof(T));
        }

        public void Inject(object target)
        {
            PMR_RuntimeRegistry.Inject(this, target);
        }

        public void Clear()
        {
            instances.Clear();
            factories.Clear();
        }

        internal void Register(PMR_RuntimeRegistry.ServiceRegistration registration)
        {
            if (registration == null) return;

            if (registration.Lifetime == PMR_ServiceLifetime.Transient)
            {
                Func<object> factory = () => CreateService(registration.Factory);
                factories[registration.ServiceType] = factory;
                instances.Remove(registration.ServiceType);
                if (registration.RegisterConcrete && registration.ServiceType != registration.ImplementationType)
                    factories[registration.ImplementationType] = factory;
                return;
            }

            object instance = CreateService(registration.Factory);
            if (instance == null) return;

            RegisterInstance(registration.ServiceType, instance);
            if (registration.RegisterConcrete && registration.ServiceType != registration.ImplementationType)
                RegisterInstance(registration.ImplementationType, instance);
        }

        private object CreateService(Func<object> factory)
        {
            try
            {
                object instance = factory();
                PMR_RuntimeRegistry.Inject(this, instance);
                return instance;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[PMR_ServiceContainer] Service factory failed: {exception.Message}");
                return null;
            }
        }

        private static bool IsAlive(object value)
        {
            if (value == null) return false;
            return !(value is UnityEngine.Object unityObject) || unityObject != null;
        }
    }
}
