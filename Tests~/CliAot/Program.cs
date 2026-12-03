using System;
using System.Reflection;
using PMR;
using PMR_Command;

[RegisterCLICommand(typeof(PMR_BaseSystem), "typed", "amount", "Test", Aliases = new[] { "t" })]
internal sealed class TypedCommand : BaseCommand, ICommand<int>
{
    public int Value;
    public void Execute(int value) => Value = value;
}

[RegisterCLICommand(typeof(PMR_BaseSystem), "custom", "text")]
internal sealed class CustomCommand : BaseCommand, ICliArgumentCommand
{
    public string Value;
    public void ExecuteCli(string arguments) => Value = arguments;
}

[RegisterCLICommand(typeof(PMR_BaseSystem), "field", "amount")]
internal sealed class FieldCommand : BaseCommand
{
    [CommandParameter] internal int Value;
    public bool Executed;
    public override void Execute() => Executed = true;
}

internal sealed class UndeclaredCommand : BaseCommand, ICommand<int>
{
    public int Value;
    public void Execute(int value) => Value = value;
}

internal static class Program
{
    private static int checks;
    private static readonly CliCommandInvoker invoker = new CliCommandInvoker();
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }
    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { checks++; return error; }
        throw new Exception("Expected " + typeof(T).Name);
    }
    private static CliCommandInfo Bind(Type type, ICommand command) =>
        new CliCommandInfo(type, new PMR_BaseSystem(), command);

    private static void CheckDeclarationsOnly()
    {
        foreach (var declaration in CliCommandCatalog.Declarations)
            Check(declaration.Host == null && declaration.Command == null,
                "Declaration table retained a live business instance: " + declaration.CommandType.Name);
    }

    public static void Main()
    {
        // .NET does not invoke Unity startup callbacks. Invoke the actual generated entry explicitly.
        var assembly = typeof(Program).Assembly;
        assembly.GetType("PMR.Generated.__PMRRegistrations", true)
            .GetMethod("Install", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        Check(BaseCommand.ConstructionCount == 0 && PMR_BaseSystem.ConstructionCount == 0,
            "Installing generated declarations constructed a business instance");
        CheckDeclarationsOnly();
        Check(assembly.IsDefined(typeof(UnityEngine.Scripting.AlwaysLinkAssemblyAttribute)), "Generated assembly root missing");
        Check(assembly.GetCustomAttribute<PMR_GeneratedAssemblyAttribute>()?.Version == PMR_GeneratedRegistry.ProtocolVersion,
            "Generated registration protocol missing");

        var typed = (TypedCommand)PMR_RuntimeRegistry.Factories[typeof(TypedCommand)]();
        Check(BaseCommand.ConstructionCount == 1 && PMR_BaseSystem.ConstructionCount == 0,
            "The first explicit factory call must create exactly one Command and no host");
        var info = Bind(typeof(TypedCommand), typed);
        Check(info.Name == "typed" && info.Tag == "Test" && info.Aliases[0] == "t" && info.TypedInvoker != null,
            "Generated CLI declaration missing");
        invoker.Execute(info, "42");
        Check(typed.Value == 42, "Generated factory/typed invocation failed");
        Throws<FormatException>(() => invoker.Execute(info, "invalid"));

        var field = (FieldCommand)PMR_RuntimeRegistry.Factories[typeof(FieldCommand)]();
        invoker.Execute(Bind(typeof(FieldCommand), field), "7");
        Check(field.Value == 7 && field.Executed, "Generated field binding failed");

        var custom = (CustomCommand)PMR_RuntimeRegistry.Factories[typeof(CustomCommand)]();
        PMR_AotProcessor.DeclareCli(typeof(CustomCommand), new[] { typeof(PMR_BaseSystem) }, "custom", "", "",
            Array.Empty<string>(), "", "", (_, __) => throw new Exception("Custom parser lost precedence"));
        invoker.Execute(Bind(typeof(CustomCommand), custom), "custom text");
        Check(custom.Value == "custom text", "Custom parser failed");

        // The old generated protocol remains compatible with the dedicated CLI processor.
        PMR_GeneratedRegistry.DeclareCli(typeof(UndeclaredCommand), new[] { typeof(PMR_BaseSystem) }, "legacy", "", "",
            Array.Empty<string>(), "", "", (command, _) => ((UndeclaredCommand)command).Execute(19));
        var unregistered = new UndeclaredCommand();
        invoker.Execute(Bind(typeof(UndeclaredCommand), unregistered), "");
        Check(unregistered.Value == 19, "Legacy generated declarations stopped working");

        var original = new InvalidOperationException("business failure");
        var wrapper = new TargetInvocationException(original);
        PMR_AotProcessor.DeclareCli(typeof(UndeclaredCommand), new[] { typeof(PMR_BaseSystem) }, "throws", "", "",
            Array.Empty<string>(), "", "", (_, __) => throw wrapper);
        Check(ReferenceEquals(Throws<TargetInvocationException>(() => invoker.Execute(Bind(typeof(UndeclaredCommand), unregistered), "")), wrapper),
            "Direct business exception was unwrapped");

        int commandsBeforeReplay = BaseCommand.ConstructionCount;
        int hostsBeforeReplay = PMR_BaseSystem.ConstructionCount;
        CliCommandCatalog.Clear();
        PMR_RuntimeRegistry.Factories.Clear();
        PMR_AotProcessor.Apply();
        Check(BaseCommand.ConstructionCount == commandsBeforeReplay && PMR_BaseSystem.ConstructionCount == hostsBeforeReplay,
            "Reset replay constructed business instances");
        CheckDeclarationsOnly();
        Check(CliCommandCatalog.TryGet(typeof(TypedCommand), out _) && PMR_RuntimeRegistry.Factories.ContainsKey(typeof(TypedCommand)),
            "Registry reset replay lost generated CLI declarations/factories");
        int replay = 0;
        PMR_GeneratedRegistry.Install("compatibility-check", () => replay += 1);
        PMR_AotProcessor.Install("compatibility-check", () => replay += 10);
        PMR_AotProcessor.Apply();
        Check(replay == 21, "Old and new entry points did not share one replaceable provider registry");
        Throws<ArgumentException>(() => PMR_AotProcessor.RegisterCli(Array.Empty<Type>(), () => new TypedCommand(),
            "bad", "", "", Array.Empty<string>(), "", "", (_, __) => { }));

        // A hosted callback needs metadata only; arbitrary text dispatch requires a static invoker on IL2CPP.
        var hosted = new CliCommandInfo(new PMR_BaseSystem(), unregistered);
        Check(hosted.Name == nameof(UndeclaredCommand), "Explicit hosted callback metadata failed");
#if ENABLE_IL2CPP && !UNITY_EDITOR
        Check(Throws<InvalidOperationException>(() => new CliCommandInfo(typeof(UndeclaredCommand)))
            .Message.Contains(nameof(PMR_AotProcessor)), "Missing declaration diagnostic is not actionable");
        Throws<InvalidOperationException>(() => invoker.Execute(hosted, "3"));
        Check(typeof(CliCommandInvoker).GetMethod("ExecuteCore", BindingFlags.Static | BindingFlags.NonPublic) == null,
            "Reflection fallback compiled into IL2CPP variant");
#else
        invoker.Execute(hosted, "3");
        Check(unregistered.Value == 3, "Mono reflection compatibility failed");
#endif
        Console.WriteLine("CLI AOT boundary checks passed: " + checks);
    }
}
