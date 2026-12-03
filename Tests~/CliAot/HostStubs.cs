using System;
using System.Collections.Generic;
using PMR_Command;

// Only host services are stubbed. The shipped analyzer and production CLI boundary are compiled.
public class PMR_BaseSystem
{
    internal static int ConstructionCount;
    public PMR_BaseSystem() { ConstructionCount++; }
}
namespace PMR_Command
{
    public abstract class BaseCommand : ICommand
    {
        internal static int ConstructionCount;
        protected BaseCommand() { ConstructionCount++; }
        public bool IsReadOnly => false;
        public virtual void Execute() { }
    }
}
namespace PMR
{
    public abstract class CliInputCommand : BaseCommand { }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class RegisterCommandAttribute : Attribute
    {
        public RegisterCommandAttribute(params Type[] hosts) { SystemTypes = hosts; }
        public Type[] SystemTypes { get; }
    }
    public sealed class CommandParameterAttribute : Attribute { }
    public sealed class CommandInstructionAttribute : Attribute
    {
        public string Title => "";
        public string Instruction => "";
    }
    public static class PMR_RuntimeRegistry
    {
        internal static readonly Dictionary<Type, Func<ICommand>> Factories = new Dictionary<Type, Func<ICommand>>();
        public static void RegisterCommand(Type host, Type command, Func<ICommand> factory) => Factories[command] = factory;
    }
}
namespace UnityEngine
{
    public enum RuntimeInitializeLoadType { AfterAssembliesLoaded }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType phase) { }
    }
    public static class Debug { public static void LogError(object value) => throw new Exception(value.ToString()); }
}
namespace UnityEngine.Scripting
{
    public sealed class PreserveAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class AlwaysLinkAssemblyAttribute : Attribute { }
}
