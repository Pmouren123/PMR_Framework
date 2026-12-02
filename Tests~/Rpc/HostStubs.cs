using System.Text.Json;

namespace UnityEngine
{
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }
    public static class JsonUtility
    {
        private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };
        public static string ToJson(object value) => JsonSerializer.Serialize(value, value.GetType(), Options);
        public static object FromJson(string json, Type type) => JsonSerializer.Deserialize(json, type, Options);
    }
}

namespace PMR
{
    public static class PMR_RuntimeRegistry { public static event Action Resetting; public static void Reset() => Resetting?.Invoke(); }
    // RPC delegate factories are verified by PMR_RpcSelfTest in the actual Unity runtime.
    internal static class PMR_RpcBindingCache { internal static void Register<T>() { } }
}
