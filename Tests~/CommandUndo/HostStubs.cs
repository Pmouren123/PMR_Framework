// Only Unity/host services are replaced. Checks compile the production Command and CLI sources.
using System;
using System.Collections.Generic;
using PMR_Command;

public class PMR_BaseSystem
{
    public bool IsInitialized = true;
    public readonly List<ICommand> Commands = new List<ICommand>();
    public string name => "test-host";
    public int GetInstanceID() => 1;
    public StubGameObject gameObject = new StubGameObject();
    public void RegisterCommand(BaseCommand command) { Commands.Add(command); command.NotifyRegistered(this); }
    public void UnRegisterCommand(BaseCommand command) { Commands.Remove(command); command.NotifyUnRegistered(); }
    public bool HasCommand(ICommand command) => Commands.Contains(command);
}
public class StubGameObject { public StubScene scene = new StubScene(); }
public class StubScene { public string name = "test-scene"; }

namespace UnityEngine
{
    public static class Debug
    {
        public static void LogError(object message) => Console.Error.WriteLine(message);
        public static void LogWarning(object message, object context = null) { }
        public static void LogException(Exception error, object context = null) { }
    }
}
namespace PMR
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class RegisterCommandAttribute : Attribute
    {
        public RegisterCommandAttribute(params Type[] types) { SystemTypes = types; }
        public Type[] SystemTypes { get; }
    }
    public class CommandInstructionAttribute : Attribute
    {
        public string Title => "";
        public string Instruction => "";
    }
    public class CommandParameterAttribute : Attribute { }
    public class PMR_Framework
    {
        public static PMR_Framework Instance = new PMR_Framework();
        public bool IsInitialized = true;
        public StubSystemManager SystemMgr = new StubSystemManager();
    }
    public class StubSystemManager { public bool IsRegistered(PMR_BaseSystem host) => true; }
}
