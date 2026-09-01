using System.Reflection;
using PMR;
using UnityEngine;

internal static class PMR_EditorReflectionInjector
{
    public static void Inject(PMR_ServiceContainer services, object target)
    {
        if (services == null || target == null) return;

        System.Type targetType = target.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        foreach (FieldInfo field in targetType.GetFields(flags))
        {
            PMR_InjectAttribute attribute = field.GetCustomAttribute<PMR_InjectAttribute>(true);
            if (attribute == null) continue;

            if (services.TryResolve(field.FieldType, out object value))
                field.SetValue(target, value);
            else if (attribute.Required)
                Warn(targetType, field.Name, field.FieldType);
        }

        foreach (PropertyInfo property in targetType.GetProperties(flags))
        {
            PMR_InjectAttribute attribute = property.GetCustomAttribute<PMR_InjectAttribute>(true);
            if (attribute == null || !property.CanWrite || property.GetIndexParameters().Length != 0) continue;

            if (services.TryResolve(property.PropertyType, out object value))
                property.SetValue(target, value, null);
            else if (attribute.Required)
                Warn(targetType, property.Name, property.PropertyType);
        }
    }

    private static void Warn(System.Type targetType, string memberName, System.Type dependencyType)
    {
        Debug.LogWarning(
            $"[PMR Editor] Required service '{dependencyType.FullName}' was not found for " +
            $"'{targetType.FullName}.{memberName}'.");
    }
}
