using System;
using System.Reflection;
using PMR_Command;
using PMR_Model;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// Applies [RegisterModel] / [RegisterSystem] / [RegisterCommand] into PMR_RuntimeRegistry before MainFrameWork.Awake.
    /// Keeps attribute discovery separate from runtime registry management.
    /// </summary>
    internal static class PMR_AttributeBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Bootstrap()
        {
            PMR_RuntimeRegistry.Resetting -= Apply;
            PMR_RuntimeRegistry.Resetting += Apply;
            Apply();
        }

        private static void Apply()
        {
            CliCommandCatalog.Clear();
#if UNITY_EDITOR || !ENABLE_IL2CPP
            ApplyReflection();
#endif
            PMR_AotProcessor.Apply();
        }

        // Editor/Mono retain compatibility with old precompiled assemblies. IL2CPP uses only
        // generated or explicit registrations, so discovery cannot silently depend on stripped metadata.
#if UNITY_EDITOR || !ENABLE_IL2CPP
        private static void ApplyReflection()
        {
#if UNITY_6000_6_OR_NEWER
            var assemblies = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies();
#else
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
#endif
            foreach (Assembly assembly in assemblies)
            {
                if (!ShouldScan(assembly))
                    continue;

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    types = exception.Types;
                }
                catch (Exception)
                {
                    continue;
                }

                if (types == null)
                    continue;

                for (int t = 0; t < types.Length; t++)
                {
                    Type type = types[t];
                    if (type == null || type.IsAbstract || type.IsGenericTypeDefinition)
                        continue;

                    var eventAttribute = type.GetCustomAttribute<RegisterEventCenterAttribute>(false);
                    if (eventAttribute != null && typeof(PMR_EventCenter).IsAssignableFrom(type))
                    {
                        if (type.GetConstructor(Type.EmptyTypes) == null)
                            Debug.LogWarning("[PMR] [RegisterEventCenter] requires a public parameterless constructor: " + type.FullName);
                        else
                            PMR_RuntimeRegistry.RegisterEventCenter(type, ToScope(eventAttribute.FrameworkType),
                                eventAttribute.SceneKey, () => (PMR_EventCenter)Activator.CreateInstance(type));
                    }

                    object[] modelAttributes = type.GetCustomAttributes(typeof(RegisterModelAttribute), false);
                    if (modelAttributes != null && modelAttributes.Length > 0)
                        RegisterModel(type, (RegisterModelAttribute)modelAttributes[0]);

                    object[] systemAttributes = type.GetCustomAttributes(typeof(RegisterSystemAttribute), false);
                    if (systemAttributes != null && systemAttributes.Length > 0)
                        RegisterSystem(type, (RegisterSystemAttribute)systemAttributes[0]);

                    object[] commandAttributes = type.GetCustomAttributes(typeof(RegisterCommandAttribute), false);
                    if (commandAttributes != null)
                    {
                        for (int a = 0; a < commandAttributes.Length; a++)
                            RegisterCommand(type, (RegisterCommandAttribute)commandAttributes[a]);
                    }
                }
            }
        }

        private static void RegisterModel(Type type, RegisterModelAttribute attribute)
        {
            if (attribute == null || !typeof(PMR_BaseModel).IsAssignableFrom(type))
                return;
            if (type.GetConstructor(Type.EmptyTypes) == null)
            {
                Debug.LogWarning(
                    "[PMR] [RegisterModel] requires a public parameterless constructor: " + type.FullName);
                return;
            }

            PMR_RegistrationScope scope = ToScope(attribute.FrameworkType);
            string sceneKey = scope == PMR_RegistrationScope.Scene ? attribute.SceneKey : string.Empty;
            PMR_RuntimeRegistry.RegisterModel(type, scope, sceneKey, () => CreateModel(type));
        }

        private static void RegisterSystem(Type type, RegisterSystemAttribute attribute)
        {
            if (attribute == null || !typeof(PMR_BaseSystem).IsAssignableFrom(type))
                return;

            PMR_RegistrationScope scope = ToScope(attribute.FrameworkType);
            string sceneKey = scope == PMR_RegistrationScope.Scene ? attribute.SceneKey : string.Empty;
            PMR_RuntimeRegistry.RegisterSystem(
                type,
                scope,
                PMR_RuntimeRegistry.UseSerializedPriority,
                sceneKey);
        }

        private static void RegisterCommand(Type type, RegisterCommandAttribute attribute)
        {
            if (attribute == null || !typeof(BaseCommand).IsAssignableFrom(type))
                return;
            if (type.GetConstructor(Type.EmptyTypes) == null)
            {
                Debug.LogWarning(
                    "[PMR] [RegisterCommand] requires a public parameterless constructor: " + type.FullName);
                return;
            }

            Type commandType = type;
            Type[] systemTypes = attribute.SystemTypes;
            if (systemTypes == null || systemTypes.Length == 0)
            {
                Debug.LogWarning(
                    "[PMR] [RegisterCommand] requires at least one PMR_BaseSystem host type: " + type.FullName);
                return;
            }

            for (int i = 0; i < systemTypes.Length; i++)
            {
                Type systemType = systemTypes[i];
                if (systemType == null || !typeof(PMR_BaseSystem).IsAssignableFrom(systemType))
                {
                    Debug.LogWarning(
                        "[PMR] [RegisterCommand] requires PMR_BaseSystem host types: " + type.FullName);
                    continue;
                }

                PMR_RuntimeRegistry.RegisterCommand(systemType, commandType, () => CreateCommand(commandType));
                if (attribute is RegisterCLICommandAttribute)
                    CliCommandCatalog.Declare(commandType);
            }
        }

        private static PMR_BaseModel CreateModel(Type type)
        {
            try
            {
                return Activator.CreateInstance(type) as PMR_BaseModel;
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[PMR] Failed to create attributed Model '" + type.FullName + "': " + exception.Message);
                return null;
            }
        }

        private static ICommand CreateCommand(Type type)
        {
            try
            {
                return Activator.CreateInstance(type) as ICommand;
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[PMR] Failed to create attributed Command '" + type.FullName + "': " + exception.Message);
                return null;
            }
        }

        private static PMR_RegistrationScope ToScope(FrameworkType frameworkType)
        {
            return frameworkType == FrameworkType.Scene
                ? PMR_RegistrationScope.Scene
                : PMR_RegistrationScope.Global;
        }

        private static bool ShouldScan(Assembly assembly)
        {
            if (assembly == null || assembly.IsDynamic)
                return false;

            string name = assembly.GetName().Name;
            if (string.IsNullOrEmpty(name))
                return false;

            return !name.StartsWith("Unity", StringComparison.Ordinal) &&
                   !name.StartsWith("System", StringComparison.Ordinal) &&
                   !name.StartsWith("Mono.", StringComparison.Ordinal) &&
                   !name.StartsWith("mscorlib", StringComparison.Ordinal) &&
                   !name.StartsWith("netstandard", StringComparison.Ordinal) &&
                   !name.StartsWith("Bee.", StringComparison.Ordinal) &&
                   !name.StartsWith("nunit", StringComparison.OrdinalIgnoreCase);
        }
#endif
    }
}
