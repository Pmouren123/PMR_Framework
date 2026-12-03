using System;

namespace PMR
{
    /// <summary>Compatibility entry points for previously generated providers. Managed by PMR_AotProcessor.</summary>
    public static class PMR_GeneratedRegistry
    {
        public const int ProtocolVersion = PMR_AotProcessor.ProtocolVersion;

        // Do not clear these callbacks during registry reset or domain-reload-disabled Play Mode.
        // Generated static methods are reinstalled idempotently after assemblies have loaded.
        public static void Install(string assemblyName, Action register)
        {
            PMR_AotProcessor.Install(assemblyName, register);
        }

        internal static void Apply()
        {
            PMR_AotProcessor.Apply();
        }

        public static void DeclareCli(Type commandType, Type[] hosts, string name, string hint,
            string tag, string[] aliases, string description, string details,
            Action<PMR_Command.ICommand, string> invoke)
        {
            PMR_AotProcessor.DeclareCli(commandType, hosts, name, hint, tag,
                aliases, description, details, invoke);
        }
    }

    /// <summary>Identifies an assembly compiled with the PMR registration generator.</summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class PMR_GeneratedAssemblyAttribute : Attribute
    {
        public PMR_GeneratedAssemblyAttribute(int version) { Version = version; }
        public int Version { get; }
    }
}
