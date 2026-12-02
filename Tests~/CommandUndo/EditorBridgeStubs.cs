using System;
using System.Text.Json;

namespace UnityEngine
{
    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
    }
    public sealed class InspectorNameAttribute : Attribute { public InspectorNameAttribute(string name) { } }
    public sealed class HideInInspector : Attribute { }
    public static class Application { public static bool isPlaying; }
    public static class Mathf { public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max); }
    public static class JsonUtility
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions { IncludeFields = true };
        public static string ToJson(object value) => JsonSerializer.Serialize(value, Options);
        public static T FromJson<T>(string value) => JsonSerializer.Deserialize<T>(value, Options);
    }
}
namespace UnityEngine.Serialization
{
    public sealed class FormerlySerializedAsAttribute : Attribute { public FormerlySerializedAsAttribute(string name) { } }
}
namespace UnityEngine.SceneManagement
{
    public static class SceneManager { public static StubScene GetActiveScene() => new StubScene(); }
}
namespace UnityEditor
{
    public static class EditorApplication
    {
        public static Func<string, bool> MenuHandler = _ => false;
        public static bool ExecuteMenuItem(string path) => MenuHandler(path);
    }
    public static class AssetDatabase
    {
        public static readonly System.Collections.Generic.Dictionary<string, UnityEngine.Object> Assets = new();
        public static readonly System.Collections.Generic.HashSet<string> Folders = new() { "Assets" };
        public static T LoadAssetAtPath<T>(string path) where T : UnityEngine.Object => LoadMainAssetAtPath(path) as T;
        public static void CreateAsset(UnityEngine.Object asset, string path) => Assets.Add(path, asset);
        public static bool IsValidFolder(string path) => Folders.Contains(path);
        public static string CreateFolder(string parent, string name) => Folders.Add(parent + "/" + name) ? parent + "/" + name : "";
        public static void SaveAssets() { }
        public static int SaveCount;
        public static void SaveAssetIfDirty(UnityEngine.Object asset) => SaveCount++;
        public static UnityEngine.Object LoadMainAssetAtPath(string path) => Assets.TryGetValue(path, out var asset) ? asset : null;
        public static string GetAssetPath(UnityEngine.Object asset) =>
            System.Linq.Enumerable.FirstOrDefault(Assets, pair => ReferenceEquals(pair.Value, asset)).Key ?? "";
    }
    public static class Selection { public static UnityEngine.Object[] objects = Array.Empty<UnityEngine.Object>(); }
    public static class Undo
    {
        public static int RecordCount, CreatedCount;
        public static void RecordObject(UnityEngine.Object value, string name) => RecordCount++;
        public static void RegisterCreatedObjectUndo(UnityEngine.Object value, string name) => CreatedCount++;
    }
    public static class EditorUtility { public static void SetDirty(UnityEngine.Object value) { } }
    public static class EditorGUIUtility
    {
        public static UnityEngine.Object LastPing;
        public static void PingObject(UnityEngine.Object asset) => LastPing = asset;
    }
    public static class TypeCache
    {
        public static System.Collections.Generic.IEnumerable<Type> GetTypesDerivedFrom<T>() =>
            System.Linq.Enumerable.Where(typeof(TypeCache).Assembly.GetTypes(), type => type != typeof(T) && typeof(T).IsAssignableFrom(type));
    }
    public sealed class InitializeOnLoadAttribute : Attribute { }
    public static class AssemblyReloadEvents { public static event Action beforeAssemblyReload; }
}
namespace UnityEditorInternal
{
    public static class InternalEditorUtility { public static void RepaintAllViews() { } }
}
namespace PMR
{
    public partial class PMR_Framework { public CLIRunTimeCore CLI; }
    public sealed class CLIRunTimeCore
    {
        public bool IsDisposed { get; set; }
        public PMR_CliSession CreateSession(Func<bool> isAuthority) => new PMR_CliSession(
            () => Array.Empty<PMR_BaseSystem>(), isAuthority, _ => false, new CliCommandInvoker());
    }
}
namespace PMR.Editor
{
    public sealed class PMR_RegistrationMetadata
    {
        public string Alias = "";
        public string[] Tags = Array.Empty<string>();
        public static PMR_RegistrationMetadata Get(Type type) => new PMR_RegistrationMetadata();
    }
    public static class PMR_DebugPanelUtility
    {
        public static string GetObjectId(UnityEngine.Object value) => value.GetInstanceID().ToString();
    }
}
