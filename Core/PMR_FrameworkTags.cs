using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace PMR
{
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
        public static PMR_FlowAttribute[] GetFlows(MemberInfo member)
        {
            if (member == null) return new PMR_FlowAttribute[0];

            object[] attributes = member.GetCustomAttributes(typeof(PMR_FlowAttribute), true);
            var result = new PMR_FlowAttribute[attributes.Length];
            for (int i = 0; i < attributes.Length; i++)
                result[i] = (PMR_FlowAttribute)attributes[i];
            return result;
        }

        public static PMR_FlowBeforeAttribute[] GetBefore(MemberInfo member)
        {
            if (member == null) return new PMR_FlowBeforeAttribute[0];

            object[] attributes = member.GetCustomAttributes(typeof(PMR_FlowBeforeAttribute), true);
            var result = new PMR_FlowBeforeAttribute[attributes.Length];
            for (int i = 0; i < attributes.Length; i++)
                result[i] = (PMR_FlowBeforeAttribute)attributes[i];
            return result;
        }

        public static PMR_FlowAfterAttribute[] GetAfter(MemberInfo member)
        {
            if (member == null) return new PMR_FlowAfterAttribute[0];

            object[] attributes = member.GetCustomAttributes(typeof(PMR_FlowAfterAttribute), true);
            var result = new PMR_FlowAfterAttribute[attributes.Length];
            for (int i = 0; i < attributes.Length; i++)
                result[i] = (PMR_FlowAfterAttribute)attributes[i];
            return result;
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
            if (!serviceType.IsInstanceOfType(instance))
                throw new ArgumentException($"Instance type '{instance.GetType().FullName}' is not assignable to '{serviceType.FullName}'.", nameof(instance));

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

            foreach (KeyValuePair<Type, object> entry in instances)
            {
                if (serviceType.IsAssignableFrom(entry.Key) && IsAlive(entry.Value))
                {
                    service = entry.Value;
                    return true;
                }
            }

            return parent != null && parent.TryResolve(serviceType, out service);
        }

        public void RegisterAttributedServices(PMR_RegistrationScope scope, string sceneName = null)
        {
            foreach (Type type in GetLoadableTypes())
            {
                if (type == null || type.IsAbstract || type.IsInterface || type.IsGenericTypeDefinition)
                    continue;

                object[] attributes = type.GetCustomAttributes(typeof(PMR_ServiceAttribute), false);
                if (attributes.Length == 0 || PMR_FrameworkTagUtility.IsUnityObjectType(type))
                    continue;

                for (int i = 0; i < attributes.Length; i++)
                {
                    var attribute = (PMR_ServiceAttribute)attributes[i];
                    if (!PMR_FrameworkTagUtility.MatchesScope(attribute, scope)) continue;

                    Type serviceType = attribute.ServiceType ?? type;
                    if (!serviceType.IsAssignableFrom(type))
                    {
                        Debug.LogWarning($"[PMR_ServiceContainer] Service '{type.FullName}' is not assignable to '{serviceType.FullName}'.");
                        continue;
                    }

                    RegisterAttributedType(type, serviceType, attribute);
                }
            }
        }

        public void RegisterAttributedInstance(object instance, PMR_RegistrationScope scope, string sceneName = null)
        {
            if (instance == null) return;

            Type type = instance.GetType();
            object[] attributes = type.GetCustomAttributes(typeof(PMR_ServiceAttribute), false);
            for (int i = 0; i < attributes.Length; i++)
            {
                var attribute = (PMR_ServiceAttribute)attributes[i];
                if (!PMR_FrameworkTagUtility.MatchesScope(attribute, scope)) continue;

                Type serviceType = attribute.ServiceType ?? type;
                if (!serviceType.IsAssignableFrom(type)) continue;

                RegisterInstance(serviceType, instance);
                if (attribute.RegisterConcrete && serviceType != type)
                    RegisterInstance(type, instance);
            }
        }

        public void Inject(object target)
        {
            if (target == null) return;

            Type type = target.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            foreach (FieldInfo field in type.GetFields(flags))
            {
                PMR_InjectAttribute attribute = field.GetCustomAttribute<PMR_InjectAttribute>(true);
                if (attribute == null) continue;

                if (TryResolve(field.FieldType, out object value))
                    field.SetValue(target, value);
                else if (attribute.Required)
                    WarnMissingDependency(type, field.Name, field.FieldType);
            }

            foreach (PropertyInfo property in type.GetProperties(flags))
            {
                PMR_InjectAttribute attribute = property.GetCustomAttribute<PMR_InjectAttribute>(true);
                if (attribute == null || !property.CanWrite || property.GetIndexParameters().Length != 0) continue;

                if (TryResolve(property.PropertyType, out object value))
                    property.SetValue(target, value, null);
                else if (attribute.Required)
                    WarnMissingDependency(type, property.Name, property.PropertyType);
            }
        }

        public void Clear()
        {
            instances.Clear();
            factories.Clear();
        }

        private void RegisterAttributedType(Type implementationType, Type serviceType, PMR_ServiceAttribute attribute)
        {
            if (attribute.Lifetime == PMR_ServiceLifetime.Transient)
            {
                Func<object> factory = () => CreateService(implementationType);
                factories[serviceType] = factory;
                instances.Remove(serviceType);
                if (attribute.RegisterConcrete && serviceType != implementationType)
                    factories[implementationType] = factory;
                return;
            }

            object instance = CreateService(implementationType);
            if (instance == null) return;

            RegisterInstance(serviceType, instance);
            if (attribute.RegisterConcrete && serviceType != implementationType)
                RegisterInstance(implementationType, instance);
        }

        private object CreateService(Type implementationType)
        {
            try
            {
                object instance = Activator.CreateInstance(implementationType, true);
                Inject(instance);
                return instance;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[PMR_ServiceContainer] Failed to create '{implementationType.FullName}': {exception.Message}");
                return null;
            }
        }

        private static IEnumerable<Type> GetLoadableTypes()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    types = exception.Types;
                }

                if (types == null) continue;
                for (int j = 0; j < types.Length; j++)
                    if (types[j] != null) yield return types[j];
            }
        }

        private static bool IsAlive(object value)
        {
            if (value == null) return false;
            return !(value is UnityEngine.Object unityObject) || unityObject != null;
        }

        private static void WarnMissingDependency(Type targetType, string memberName, Type dependencyType)
        {
            Debug.LogWarning($"[PMR_ServiceContainer] Required service '{dependencyType.FullName}' was not found for '{targetType.FullName}.{memberName}'.");
        }
    }

    internal static class PMR_FrameworkTagUtility
    {
        public static bool MatchesScope(PMR_ServiceAttribute attribute, PMR_RegistrationScope scope)
        {
            return attribute != null && attribute.Scope == scope;
        }

        public static bool TryGetSystemScope(Type type, out PMR_RegistrationScope scope)
        {
            PMR_SystemScopeAttribute attribute = type?.GetCustomAttribute<PMR_SystemScopeAttribute>(true);
            if (attribute == null)
            {
                scope = PMR_RegistrationScope.Global;
                return false;
            }

            scope = attribute.Scope;
            return true;
        }

        public static int ResolveSystemPriority(Type type, int serializedPriority)
        {
            PMR_SystemOrderAttribute attribute = type?.GetCustomAttribute<PMR_SystemOrderAttribute>(true);
            return attribute != null ? attribute.Priority : serializedPriority;
        }

        public static bool IsUnityObjectType(Type type)
        {
            return type != null && typeof(UnityEngine.Object).IsAssignableFrom(type);
        }
    }
}
