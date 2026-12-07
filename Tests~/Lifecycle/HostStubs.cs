// Production bases, managers, scheduler and bridge run unchanged; only Unity and bootstrap metadata are stubbed.
using System;
using System.Collections.Generic;
using System.Linq;
using PMR_Model;
using PMR_System;

#if PMR_SLOT_GENERATED
namespace UnityEngine
{
    public enum RuntimeInitializeLoadType { AfterAssembliesLoaded }
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }
}
namespace UnityEngine.Scripting
{
    [AttributeUsage(AttributeTargets.Assembly)] public sealed class AlwaysLinkAssemblyAttribute : Attribute { }
}
namespace PMR
{
    public static class PMR_GeneratedRegistry { }
    public static class PMR_AotProcessor { public static void Install(string id, Action apply) => apply(); }
    [AttributeUsage(AttributeTargets.Assembly)] public sealed class PMR_GeneratedAssemblyAttribute : Attribute
    { public PMR_GeneratedAssemblyAttribute(int version) { } }
}
#endif

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public string name = "test";
        public int GetInstanceID() => GetHashCode();
        public static int PersistentCount;
        protected static void DontDestroyOnLoad(Object target) => PersistentCount++;
        public static bool operator ==(Object left, Object right)
            => (ReferenceEquals(left, null) || left.Destroyed) && (ReferenceEquals(right, null) || right.Destroyed)
                || ReferenceEquals(left, right);
        public static bool operator !=(Object left, Object right) => !(left == right);
        public override bool Equals(object value) => ReferenceEquals(this, value);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
    public class MonoBehaviour : Object
    {
        public GameObject gameObject;
        public Transform transform = new Transform();
        public bool enabled = true;
        public MonoBehaviour() { gameObject = new GameObject(); gameObject.Components.Add(this); }
        public T GetComponent<T>() where T : class => gameObject.Components.OfType<T>().FirstOrDefault();
        public T[] GetComponents<T>() => gameObject.Components.OfType<T>().ToArray();
    }
    public class GameObject : Object
    {
        public readonly List<object> Components = new List<object>();
        public StubScene scene = new StubScene();
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            T value = new T { gameObject = this };
            Components.Add(value);
            return value;
        }
    }
    public class Transform { public Transform parent; }
    public class StubScene { public string name = "Battle"; }
    public class SerializeField : Attribute { }
    public class RequireComponent : Attribute { public RequireComponent(Type type) { } }
    public class AddComponentMenu : Attribute { public AddComponentMenu(string menu) { } }
    public class DisallowMultipleComponent : Attribute { }
    public static class Mathf { public static float Clamp01(float value) => Math.Clamp(value, 0, 1); }
    public static class Debug
    {
        public static void LogError(object text, object context = null) { }
        public static void LogWarning(object text, object context = null) { }
        public static void LogException(Exception error, object context = null) { }
    }
}

namespace PMR
{
    public sealed class PMR_ServiceContainer { }
    public enum FrameworkType { Main, Scene }
    public enum PMR_RegistrationScope { Global, Scene }
    public readonly struct PMR_SystemRegistrationInfo
    {
        public PMR_SystemRegistrationInfo(PMR_RegistrationScope scope, string sceneName)
        { Scope = scope; SceneName = sceneName ?? ""; }
        public PMR_RegistrationScope Scope { get; }
        public string SceneName { get; }
    }
    public static class PMR_RuntimeRegistry
    {
        public static bool IsCreatingSystem;
        public static readonly Dictionary<Type, SystemRegistration> Systems = new Dictionary<Type, SystemRegistration>();
        public static readonly List<ModelRegistration> Models = new List<ModelRegistration>();
        public static int ResolveSystemPriority(PMR_BaseSystem system, int priority) => priority;
        public static bool TryGetSystemRegistration(Type type, out SystemRegistration registration)
            => Systems.TryGetValue(type, out registration);
        public static bool TryCreateModel<T>(out T model) where T : PMR_BaseModel, new() { model = null; return false; }
        public static void CreateRegisteredCommands(PMR_BaseSystem system) { }
        public sealed class SystemRegistration { public PMR_RegistrationScope Scope; public string SceneKey; }
        public sealed class ModelRegistration
        {
            public Type ModelType;
            public PMR_RegistrationScope Scope;
            public string SceneKey;
            public Func<PMR_BaseModel> Factory;
        }
    }
    public static class PMR_SceneRuntime
    {
        public static StubSceneFramework FindSceneFramework(UnityEngine.StubScene scene) => new StubSceneFramework();
    }
    public sealed class StubSceneFramework { public string FrameworkKey = "Battle"; }
    public static class PMR_FrameworkEventCenter
    {
        public static readonly StubEvent RegisterSystem = new StubEvent();
        public static readonly StubEvent UnregisterSystem = new StubEvent();
    }
    public sealed class StubEvent
    {
        private event Action<ISystem> listeners;
        public void Register(Action<ISystem> listener) => listeners += listener;
        public void UnRegister(Action<ISystem> listener) => listeners -= listener;
        public void Invoke(ISystem system) => listeners?.Invoke(system);
    }
    public sealed class PMR_Framework
    {
        public static PMR_Framework Instance;
        internal PMR_SystemMgr SystemMgr;
        internal PMR_ModelMgr ModelMgr;
        public int RegistrationCalls;
        public void CancelPendingSystemRegistration(PMR_BaseSystem system) { }
        public static void RegisterSystem(FrameworkType type, PMR_BaseSystem system) => RegisterSystem(type, "", system);
        public static void RegisterSystem(FrameworkType type, string key, PMR_BaseSystem system)
        {
            Instance.RegistrationCalls++;
            Instance.SystemMgr.RegisterSystem(system, type == FrameworkType.Main ? PMR_RegistrationScope.Global : PMR_RegistrationScope.Scene, key);
        }
    }
}
