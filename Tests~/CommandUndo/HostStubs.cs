// Production PMR_BaseSystem, Commands and CLI are compiled; only Unity/framework services are stubbed.
using System;

namespace UnityEngine
{
    public class Object
    {
        public string name => "test-host";
        public int GetInstanceID() => 1;
        protected static void DontDestroyOnLoad(Object value) { }
    }
    public class MonoBehaviour : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class => null;
    }
    public class GameObject : Object
    {
        public StubScene scene = new StubScene();
        public T AddComponent<T>() where T : new() => new T();
    }
    public class Transform { public Transform parent; }
    public class StubScene { public string name = "test-scene"; }
    public class SerializeField : Attribute { }
    public class RequireComponent : Attribute { public RequireComponent(Type type) { } }
    public static class Debug
    {
        public static void LogError(object message, object context = null) => Console.Error.WriteLine(message);
        public static void LogWarning(object message, object context = null) { }
        public static void LogException(Exception error, object context = null) { }
    }
}
namespace UnityEngine.Scripting
{
    public sealed class PreserveAttribute : Attribute { }
}
namespace PMR
{
    public class PMR_SystemLifecycleBridge { public void Track(PMR_BaseSystem host) { } }
    public enum FrameworkType { Main, Scene }
    public enum PMR_RegistrationScope { Global, Scene }
    public class PMR_SystemRegistrationInfo
    {
        public PMR_RegistrationScope Scope;
        public string SceneKey;
        public string SceneName => SceneKey;
    }
    public static class PMR_RuntimeRegistry
    {
        public static void RegisterCommand(Type host, Type command, Func<PMR_Command.ICommand> factory) { }
        public static int ResolveSystemPriority(PMR_BaseSystem host, int priority) => priority;
        public static bool IsCreatingSystem => false;
        public static bool TryGetSystemRegistration(Type type, out PMR_SystemRegistrationInfo info) { info = null; return false; }
        public static void CreateRegisteredCommands(PMR_BaseSystem host) { }
    }
    public static class PMR_SceneRuntime
    {
        public static StubSceneFramework FindSceneFramework(UnityEngine.StubScene scene) => null;
    }
    public class StubSceneFramework { public string FrameworkKey; }
    public static class PMR_FrameworkEventCenter
    {
        public static StubEvent RegisterSystem = new StubEvent();
        public static StubEvent UnregisterSystem = new StubEvent();
    }
    public class StubEvent { public void Invoke(PMR_BaseSystem host) { } }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class RegisterCommandAttribute : Attribute
    {
        public RegisterCommandAttribute(params Type[] types) { SystemTypes = types; }
        public Type[] SystemTypes { get; }
    }
    public class CommandInstructionAttribute : Attribute
    {
        public CommandInstructionAttribute(string instruction) { }
        public string Title => "";
        public string Instruction => "";
    }
    public class CommandParameterAttribute : Attribute { }
    public partial class PMR_Framework
    {
        public static PMR_Framework Instance = new PMR_Framework();
        public bool IsInitialized = true;
        public PMR_SystemMgr SystemMgr = new PMR_SystemMgr();
        public StubModelMgr ModelMgr = new StubModelMgr();
        public void CancelPendingSystemRegistration(PMR_BaseSystem host) { }
        public static void RegisterSystem(FrameworkType type, PMR_BaseSystem host) { }
        public static void RegisterSystem(FrameworkType type, string key, PMR_BaseSystem host) { }
    }
    public class PMR_SystemMgr
    {
        public bool IsRegistered(PMR_BaseSystem host) => true;
        public PMR_SystemRegistrationInfo GetRegistration(PMR_BaseSystem host) => new PMR_SystemRegistrationInfo();
        public void UnRegisterSystem(PMR_BaseSystem host) => ((PMR_System.IPMR_SystemLifecycle)host).DisposeSystem();
        public T GetSystem<T>(PMR_RegistrationScope scope, string scene) where T : class, PMR_System.ISystem => null;
    }
    public class StubModelMgr
    {
        public T GetModel<T>(PMR_RegistrationScope scope, string scene) where T : class => null;
    }
}
