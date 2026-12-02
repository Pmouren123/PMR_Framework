using System;
using System.Threading.Tasks;
using PMR;
using PMR_Command;

sealed class Host : PMR_BaseSystem { public int Coins; public bool RejectUndo; }

[RegisterCLICommand(typeof(Host), "coins", "amount")]
class Coins : PMR_BaseCommand<int>
{
    public override void Execute(int value)
    {
        var host = (Host)Owner;
        host.Coins += value;
        RegisterUndo(() => { if (host.RejectUndo) throw new InvalidOperationException("retry"); host.Coins -= value; return true; });
    }
}
sealed class InheritedCoins : Coins { }
sealed class ThrowsOnExecute : PMR_BaseCommand<int>
{
    public override void Execute(int value) => throw new InvalidOperationException("execution failed");
}
sealed class StatusUndo : PMR_BaseCommand<int>, ICommandStatus
{
    public bool LastSucceeded { get; private set; }
    public override void Execute(int value)
    {
        var host = (Host)Owner;
        host.Coins += value;
        LastSucceeded = true;
        RegisterUndo(() => { if (host.RejectUndo) return false; host.Coins -= value; return true; });
    }
}
sealed class Rejected : PMR_BaseCommand<int>, ICommandStatus
{
    public bool LastSucceeded => false;
    public override void Execute(int value) { }
}
sealed class Untagged : PMR_BaseCommand<int>
{
    public override void Execute(int value) { }
}
sealed class Explicit : CliCommand<Host, int>
{
    protected override bool OnExecute(Host host, int amount)
    {
        host.Coins += amount;
        RegisterUndo(h => { h.Coins -= amount; return true; });
        return true;
    }
}
sealed class NoReceipt : CliCommand<Host, int>
{
    protected override bool OnExecute(Host host, int amount) { host.Coins += amount; return true; }
}
sealed class NoParameter : PMR_BaseCommand
{
    public override void Execute()
    {
        var host = (Host)Owner;
        host.Coins++;
        RegisterUndo(() => { host.Coins--; return true; });
    }
}
sealed class AsyncCoins : PMR_BaseCommand<int>, IAsyncCommand
{
    public readonly TaskCompletionSource<bool> Done = new TaskCompletionSource<bool>();
    public Task Completion => Done.Task;
    public bool IsRunning => !Completion.IsCompleted;
    public override void Execute(int value)
    {
        var host = (Host)Owner;
        host.Coins += value;
        RegisterUndo(() => { host.Coins -= value; return true; });
    }
}

sealed class ReadOnly : PMR_BaseCommand
{
    public override bool IsReadOnly => true;
    public override void Execute() { }
}

sealed class TypedAsyncCoins : AsyncCliCommand<Host, int>
{
    public readonly TaskCompletionSource<bool> Done = new TaskCompletionSource<bool>();
    protected override async Task<bool> OnExecuteAsync(Host host, int value)
    {
        await Done.Task;
        host.Coins += value;
        RegisterUndo(h => { h.Coins -= value; return true; });
        return true;
    }
}
sealed class ReceiptThenThrow : PMR_BaseCommand
{
    public override void Execute()
    {
        RegisterUndo(() => throw new Exception("failed execution receipt must not enter history"));
        throw new InvalidOperationException("rejected after receipt registration");
    }
}
sealed class ReentrantUndo : PMR_BaseCommand
{
    public bool ReentryRejected;
    public override void Execute()
    {
        RegisterUndo(() =>
        {
            try { using var ignored = CommandExecutor.Execute(this); }
            catch (CommandBusyException) { ReentryRejected = true; }
            return true;
        });
    }
}
sealed class UndoCallback : PMR_BaseCommand
{
    public Action Callback;
    public override void Execute() => RegisterUndo(() => { Callback(); return true; });
}

static class Program
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        checks++;
    }
    private static PMR_CliSession Session(Host host)
    {
        var session = new PMR_CliSession(() => new[] { host }, () => true,
            h => h != null && h.IsInitialized, new CliCommandInvoker());
        session.SetAuthorityEnabled(true);
        return session;
    }
    private static CliExecutionResult Run(PMR_CliSession session, Host host, BaseCommand<int> command, int value)
        => session.DispatchHosted(host, command, () => command.Execute(value));

    private static void GenerateTemplates(string directory)
    {
        System.IO.Directory.CreateDirectory(directory);
        string[] bases = {
            "PMR_BaseCommand", "BaseCommand", "PMR_BaseCommand<int>", "BaseCommand<string>",
            "PMR_Command.PMR_BaseCommand<System.Collections.Generic.Dictionary<string, int>>",
            "CliCommand<TemplateHost, int>", "PMR.CliCommand<TemplateHost, string>",
            "AsyncCliCommand<TemplateHost, int>",
            "PMR.AsyncCliCommand<TemplateHost, System.Collections.Generic.Dictionary<string, int>>"
        };
        for (int i = 0; i < bases.Length; i++)
        {
            string generated = Tools.Editor.MonoScriptTemplate.Build("Generated" + i, "PMR_TemplateChecks", bases[i]);
            if (generated.Contains("void Undo(") || generated.Contains("RegisterCommandUndo")) throw new Exception("stale Undo template");
            System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "Generated" + i + ".cs"), generated);
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "TemplateHost.cs"),
            "namespace PMR_TemplateChecks { public sealed class TemplateHost : PMR_BaseSystem { } }");
        BrowserAuthoringChecks.GenerateTemplates(directory);
        Console.WriteLine("Generated " + bases.Length + " command template variants for compilation.");
    }

    public static async Task Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--templates")
        {
            GenerateTemplates(args[1]);
            return;
        }
        var host = new Host();
        ((PMR_System.IPMR_SystemLifecycle)host).InitSystem(false);
        var command = new Coins();
        host.RegisterCommand(command);
        CliCommandCatalog.Declare(typeof(Coins));
        using var first = Session(host);
        using var second = Session(host);
        host.ExecuteCommand<Coins, int>(3);
        host.ExecuteCommand<Coins, int>(7);
        Check(host.CommandUndoCount == 2, "System records each execution");
        Check(host.UndoCommand<Coins>() == CommandUndoResult.Succeeded && host.Coins == 3, "System latest receipt");
        Check(host.UndoCommand() == CommandUndoResult.Succeeded && host.Coins == 0, "System older receipt");
        Check(host.UndoCommand() == CommandUndoResult.Empty, "System does not reverse twice");
        host.ExecuteCommand<Coins, int>(4);
        Run(first, host, command, 6);
        Check(host.UndoCommand() == CommandUndoResult.Succeeded && host.Coins == 6, "System and CLI receipt isolation");
        Check(first.Undo().Succeeded && host.Coins == 0, "CLI remains independently undoable");
        Check(first.Dispatch("/coins 10").Succeeded, "CLI dispatch");
        Check(second.Dispatch("/coins 20").Succeeded, "second channel dispatch");
        Check(first.Undo().Succeeded && host.Coins == 20, "first channel retains its amount");
        Check(second.Undo().Succeeded && host.Coins == 0, "second channel retains its amount");

        Run(first, host, command, 3); Run(first, host, command, 7);
        Check(first.Undo().Succeeded && host.Coins == 3, "latest receipt");
        Check(first.Undo().Succeeded && host.Coins == 0, "older receipt");
        Check(first.Undo().Code == "UNDO_EMPTY", "no double reversal");
        Check(first.Dispatch("/coins nope").Code == "INVALID_ARGUMENT" && first.UndoCount == 0, "parse failure adds no history");
        var throwing = new ThrowsOnExecute(); host.RegisterCommand(throwing);
        Check(Run(first, host, throwing, 1).Code == "INVOCATION_FAILED" && first.UndoCount == 0, "throwing execution adds no history");
        var inherited = new InheritedCoins(); host.RegisterCommand(inherited);
        Run(first, host, inherited, 2);
        Check(first.Undo().Succeeded && host.Coins == 0, "inherited receipt API");
        var statusUndo = new StatusUndo(); host.RegisterCommand(statusUndo);
        Run(first, host, statusUndo, 2); host.RejectUndo = true;
        Check(first.Undo().Code == "UNDO_REJECTED" && first.UndoCount == 1 && host.Coins == 2, "business undo rejection retains receipt");
        host.RejectUndo = false;
        Check(first.Undo().Succeeded && host.Coins == 0, "business undo retry");

        var rejected = new Rejected(); host.RegisterCommand(rejected);
        Check(Run(first, host, rejected, 1).Code == "COMMAND_REJECTED" && first.UndoCount == 0, "business rejection adds no history");
        var untagged = new Untagged(); host.RegisterCommand(untagged);
        Run(first, host, untagged, 1);
        Check(first.UndoCount == 0 && first.Undo().Code == "UNDO_EMPTY", "command without receipt does not enter empty history");
        first.Reset(); first.SetAuthorityEnabled(true);

        Run(first, host, command, 4); host.RejectUndo = true;
        Check(first.Undo().Code == "UNDO_FAILED" && first.UndoCount == 1, "failed undo retains receipt");
        host.RejectUndo = false;
        Check(first.Undo().Succeeded && host.Coins == 0, "retry undo");
        Run(first, host, command, 5);
        host.UnRegisterCommand(command); host.RegisterCommand(command);
        Check(first.Undo().Code == "UNDO_REJECTED" && host.Coins == 5, "re-registration invalidates old receipt");
        first.Reset(); first.SetAuthorityEnabled(true); host.Coins = 0;

        var explicitCommand = new Explicit(); host.RegisterCommand(explicitCommand);
        Run(first, host, explicitCommand, 6); Run(first, host, explicitCommand, 9);
        Check(first.Undo().Succeeded && host.Coins == 6, "explicit receipt takes precedence");
        Check(first.Undo().Succeeded && host.Coins == 0, "older explicit receipt");
        var noReceipt = new NoReceipt(); host.RegisterCommand(noReceipt);
        Run(first, host, noReceipt, 1);
        Check(first.UndoCount == 0 && first.Undo().Code == "UNDO_EMPTY" && host.Coins == 1, "successful mutation without receipt does not enter history");
        Run(first, host, command, 4);
        Run(first, host, noReceipt, 2);
        Check(first.UndoCount == 1 && first.NextUndo == "coins", "missing receipt leaves previous Undo and count intact");
        Check(first.Undo().Succeeded && host.Coins == 3, "Undo reverses previous receipt while preserving untracked mutation");
        first.Reset(); first.SetAuthorityEnabled(true);
        host.Coins = 0;

        var noParameter = new NoParameter(); host.RegisterCommand(noParameter);
        Check(first.DispatchHosted(host, noParameter, noParameter.Execute).Succeeded && first.Undo().Succeeded && host.Coins == 0, "parameterless command");
        var asyncCommand = new AsyncCoins(); host.RegisterCommand(asyncCommand);
        var pending = Run(first, host, asyncCommand, 8);
        Check(!pending.Completed && first.Undo().Code == "BUSY", "wait for async completion");
        asyncCommand.Done.SetResult(true); await first.Pending;
        Check(pending.Succeeded && first.Undo().Succeeded && host.Coins == 0, "async undo after completion");
        host.UnRegisterCommand(asyncCommand);
        var stale = new AsyncCoins(); host.RegisterCommand(stale);
        var staleResult = Run(first, host, stale, 2);
        host.UnRegisterCommand(stale); host.RegisterCommand(stale);
        stale.Done.SetResult(true); await first.Pending;
        Check(staleResult.Code == "HOST_UNAVAILABLE" && first.UndoCount == 0, "async re-registration cannot create a stale receipt");
        host.Coins = 0;

        for (int i = 1; i <= 6; i++) Run(first, host, command, i);
        for (int i = 0; i < 8; i++) Run(first, host, noReceipt, 0);
        Check(first.UndoCount == 5, "commands without receipts do not evict bounded Undo history");
        for (int i = 0; i < 5; i++) Check(first.Undo().Succeeded, "bounded reversal " + i);
        Check(host.Coins == 1, "eviction does not reverse discarded operation");
        Run(first, host, command, 4); first.Reset();
        Check(first.UndoCount == 0 && host.Coins == 5, "reset releases without reversal");
        first.SetAuthorityEnabled(true);
        Run(first, host, command, 2);
        Check(first.Dispatch("/help").Succeeded && first.UndoCount == 1, "read-only help does not enter history");
        Check(first.Undo().Succeeded && host.Coins == 5, "undo survives read-only query");
        first.Reset(); first.SetAuthorityEnabled(true);
        var readOnly = new ReadOnly(); host.RegisterCommand(readOnly);
        host.ExecuteCommand<Coins, int>(2); host.ExecuteCommand<ReadOnly>();
        Check(host.CommandUndoCount == 1 && host.UndoCommand() == CommandUndoResult.Succeeded, "System read-only policy matches CLI");
        var untracked = new Untagged(); host.UnRegisterCommand<Untagged>(); host.RegisterCommand(untracked);
        host.ExecuteCommand<Coins, int>(3); host.ExecuteCommand<Untagged, int>(0);
        Check(host.CommandUndoCount == 1 && host.UndoCommand<Coins>() == CommandUndoResult.Succeeded, "System ignores missing receipts and undoes latest recorded command");
        Check(host.UndoCommand() == CommandUndoResult.Empty, "System has no unsupported entries");
        host.ExecuteCommand<Coins, int>(3); host.ExecuteCommand<NoParameter>();
        Check(host.UndoCommand<Coins>() == CommandUndoResult.Rejected, "typed System Undo cannot skip another recorded receipt");
        Check(host.UndoCommand<NoParameter>() == CommandUndoResult.Succeeded && host.UndoCommand<Coins>() == CommandUndoResult.Succeeded,
            "typed System Undo still follows receipt order");
        ((PMR_System.IPMR_SystemLifecycle)host).DisposeSystem(); ((PMR_System.IPMR_SystemLifecycle)host).InitSystem(false); host.RegisterCommand(command); host.Coins = 0;
        Check(host.CommandUndoCount == 0, "System disposal clears history");
        var systemAsync = new AsyncCoins(); host.RegisterCommand(systemAsync);
        var systemPending = host.ExecuteCommandAsync<AsyncCoins, int>(8);
        Check(host.IsCommandBusy && !systemPending.IsCompleted, "System awaits async command");
        try { host.UndoCommand(); Check(false, "busy System undo must throw"); } catch (CommandBusyException) { checks++; }
        Check(Run(first, host, systemAsync, 9).Code == "BUSY", "shared command rejects cross-channel concurrent execution");
        systemAsync.Done.SetResult(true); await systemPending;
        Check(host.UndoCommand() == CommandUndoResult.Succeeded && host.Coins == 0, "System async receipt after completion");
        host.UnRegisterCommand(systemAsync);
        var failedAsync = new AsyncCoins(); host.RegisterCommand(failedAsync);
        var failedPending = host.ExecuteCommandAsync<AsyncCoins, int>(2);
        failedAsync.Done.SetException(new InvalidOperationException("async failure"));
        try { await failedPending; Check(false, "failed async execution must throw"); } catch (InvalidOperationException) { checks++; }
        Check(!host.IsCommandBusy && host.CommandUndoCount == 0, "async failure releases receipt and busy state");
        ((PMR_System.IPMR_SystemLifecycle)host).DisposeSystem(); ((PMR_System.IPMR_SystemLifecycle)host).InitSystem(false); host.Coins = 0; host.RegisterCommand(command);
        for (int i = 1; i <= 6; i++) host.ExecuteCommand<Coins, int>(i);
        Check(host.CommandUndoCount == 5, "System history bound matches CLI");
        for (int i = 0; i < 5; i++) Check(host.UndoCommand() == CommandUndoResult.Succeeded, "System bounded reversal " + i);
        Check(host.Coins == 1, "System eviction releases without reversal");
        // The common execution result is consumed once, including when no Undo receipt exists.
        using (var detached = CommandExecutor.Execute(command, () => command.Execute(2)))
        using (var detachedHistory = new CommandHistory<string>())
        {
            detachedHistory.Record(detached, "operation");
            try { detachedHistory.Record(detached, "duplicate"); Check(false, "duplicate history transfer must throw"); }
            catch (InvalidOperationException) { checks++; }
            Check(detachedHistory.Count == 1 && detachedHistory.TryUndo() == CommandUndoResult.Succeeded, "single ownership of receipt");
        }
        using (var untrackedExecution = CommandExecutor.Execute(untracked, () => untracked.Execute(0)))
        using (var untrackedHistory = new CommandHistory<string>())
        {
            untrackedHistory.Record(untrackedExecution, "untracked");
            Check(untrackedHistory.Count == 0 && untrackedHistory.Latest == null, "common history drops missing receipt");
            try { untrackedHistory.Record(untrackedExecution, "duplicate"); Check(false, "untracked execution must still be consumed once"); }
            catch (InvalidOperationException) { checks++; }
        }
        var failing = new ReceiptThenThrow(); host.RegisterCommand(failing);
        try { host.ExecuteCommand<ReceiptThenThrow>(); Check(false, "execution failure must throw"); }
        catch (InvalidOperationException) { checks++; }
        Check(host.CommandUndoCount == 0, "receipt registered before throw is discarded");
        var reentrant = new ReentrantUndo(); host.RegisterCommand(reentrant);
        host.ExecuteCommand<ReentrantUndo>();
        Check(host.UndoCommand() == CommandUndoResult.Succeeded && reentrant.ReentryRejected, "Undo blocks reentrant command execution");
        var typedAsync = new TypedAsyncCoins(); host.RegisterCommand(typedAsync);
        int previousCoins = host.Coins;
        var typedPending = host.ExecuteCommandAsync<TypedAsyncCoins, int>(8);
        Check(!typedPending.IsCompleted && typedAsync.IsRunning, "typed async helper is tracked by System");
        typedAsync.Done.SetResult(true); await typedPending;
        Check(host.Coins == previousCoins + 8 && host.UndoCommand() == CommandUndoResult.Succeeded && host.Coins == previousCoins,
            "post-await typed receipt uses common history");
        host.UnRegisterCommand(typedAsync);
        var canceled = new TypedAsyncCoins(); host.RegisterCommand(canceled);
        var canceledPending = host.ExecuteCommandAsync<TypedAsyncCoins, int>(6);
        canceled.Done.SetCanceled();
        try { await canceledPending; Check(false, "canceled operation must propagate cancellation"); }
        catch (OperationCanceledException) { checks++; }
        Check(!host.IsCommandBusy && host.CommandUndoCount == 0 && host.Coins == previousCoins, "cancellation leaves no history");
        host.UnRegisterCommand(canceled);
        var syncRejected = new TypedAsyncCoins(); host.RegisterCommand(syncRejected);
        try { host.ExecuteCommand<TypedAsyncCoins, int>(3); Check(false, "synchronous API must reject async before execution"); }
        catch (InvalidOperationException) { checks++; }
        Check(!syncRejected.IsRunning && host.Coins == previousCoins, "synchronous API has no async side effects");
        first.Reset(); first.SetAuthorityEnabled(true);
        var callback = new UndoCallback(); host.RegisterCommand(callback);
        string resetDispatchCode = null;
        callback.Callback = () => { first.Reset(); first.SetAuthorityEnabled(true); resetDispatchCode = Run(first, host, command, 99).Code; };
        first.DispatchHosted(host, callback, callback.Execute);
        Check(first.Undo().Code == "SESSION_RESET" && resetDispatchCode == "BUSY" && host.Coins == previousCoins,
            "reset during Undo cannot admit reentrant dispatch");
        host.UnRegisterCommand(syncRejected);
        var resetAsync = new TypedAsyncCoins(); host.RegisterCommand(resetAsync);
        var resetResult = Run(first, host, resetAsync, 2);
        var resetPending = first.Pending;
        first.Reset(); first.SetAuthorityEnabled(true);
        Check(Run(first, host, resetAsync, 3).Code == "BUSY", "reset does not unlock a still-running shared command");
        resetAsync.Done.SetResult(true); await resetPending;
        Check(resetResult.Code == "SESSION_RESET" && first.UndoCount == 0, "old async completion cannot restore reset history");
        host.UnRegisterCommand(resetAsync);
        var staleSystemAsync = new AsyncCoins(); host.UnRegisterCommand<AsyncCoins>(); host.RegisterCommand(staleSystemAsync);
        var staleSystemPending = host.ExecuteCommandAsync<AsyncCoins, int>(1);
        ((PMR_System.IPMR_SystemLifecycle)host).DisposeSystem(); ((PMR_System.IPMR_SystemLifecycle)host).InitSystem(false); host.RegisterCommand(staleSystemAsync);
        staleSystemAsync.Done.SetResult(true);
        try { await staleSystemPending; Check(false, "stale System async completion must fail"); }
        catch (CommandHostUnavailableException) { checks++; }
        Check(host.CommandUndoCount == 0 && !host.IsCommandBusy, "disposed System rejects stale completion");
        await EditorCommandChecks.Run();
        BrowserAuthoringChecks.Run();
        Console.WriteLine("PASS: " + checks + " Command Undo checks plus EditorCommand bridge checks");
    }
}
