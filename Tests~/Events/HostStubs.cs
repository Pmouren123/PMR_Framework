using System;

// Only unrelated host types and Unity primitives are substituted. Event and registration code is production source.
namespace UnityEngine
{
    public class Object { }
    public class GameObject { public object AddComponent(Type type) => Activator.CreateInstance(type); }
    public static class Debug
    {
        public static int Errors;
        public static void LogError(object text) { Errors++; }
        public static void LogWarning(object text) { }
    }
    public enum RuntimeInitializeLoadType { AfterAssembliesLoaded }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }
}
namespace UnityEngine.Events
{
    public delegate void UnityAction();
    public delegate void UnityAction<T>(T value);
}
namespace UnityEngine.Scripting
{
    [AttributeUsage(AttributeTargets.Assembly)] public sealed class AlwaysLinkAssemblyAttribute : Attribute { }
}
namespace PMR_Command
{
    public interface ICommand { }
    public abstract class BaseCommand : ICommand { }
}
namespace PMR_Model { public abstract class PMR_BaseModel { } }
namespace PMR_System { public interface ISystem { } }
public class PMR_BaseSystem : PMR_System.ISystem
{
    public void CreateRegisteredCommands() { }
    public bool ContainsCommandType(Type type) => false;
    public void RegisterCommand(PMR_Command.ICommand command) { }
}
namespace PMR
{
    public sealed class PMR_ServiceContainer { public void Register(object registration) { } }
    public enum PMR_ServiceLifetime { Singleton }
    public sealed class PMR_FlowAttribute : Attribute { }
    public sealed class PMR_FlowBeforeAttribute : Attribute { }
    public sealed class PMR_FlowAfterAttribute : Attribute { }
    public static class PMR_GeneratedRegistry { }
    public static class PMR_AotProcessor { public static void Install(string id, Action apply) => apply(); }
    [AttributeUsage(AttributeTargets.Assembly)] public sealed class PMR_GeneratedAssemblyAttribute : Attribute
    { public PMR_GeneratedAssemblyAttribute(int version) { } }
}
