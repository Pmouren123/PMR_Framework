using System;
using System.Threading.Tasks;
using PMR;
using PMR_Command;

sealed class Host : PMR_BaseSystem { public int Coins; public bool RejectUndo; }

[RegisterCLICommand(typeof(Host), "coins", "amount")]
[RegisterCommandUndo]
class Coins : PMR_BaseCommand<int>
{
    private int amount;
    public override void Execute(int value) { amount = value; ((Host)Owner).Coins += value; }
    public override void Undo() { var host = (Host)Owner; if (host.RejectUndo) throw new InvalidOperationException("retry"); host.Coins -= amount; }
}
sealed class InheritedCoins : Coins { }
[RegisterCommandUndo]
sealed class ThrowsOnExecute : PMR_BaseCommand<int>
{
    public override void Execute(int value) => throw new InvalidOperationException("execution failed");
    public override void Undo() => throw new Exception("must not run");
}
[RegisterCommandUndo]
sealed class StatusUndo : PMR_BaseCommand<int>, ICliCommandStatus
{
    private int amount;
    public bool LastSucceeded { get; private set; }
    public override void Execute(int value) { amount = value; ((Host)Owner).Coins += value; LastSucceeded = true; }
    public override void Undo()
    {
        var host = (Host)Owner;
        LastSucceeded = !host.RejectUndo;
        if (LastSucceeded) host.Coins -= amount;
    }
}
[RegisterCommandUndo]
sealed class Rejected : PMR_BaseCommand<int>, ICliCommandStatus
{
    public bool LastSucceeded => false;
    public override void Execute(int value) { }
    public override void Undo() => throw new Exception("must not run");
}
sealed class Untagged : PMR_BaseCommand<int>
{
    public override void Execute(int value) { }
    public override void Undo() => throw new Exception("must not run");
}
[RegisterCommandUndo]
sealed class Explicit : CliCommand<Host, int>
{
    protected override bool OnExecute(Host host, int amount)
    {
        host.Coins += amount;
        RegisterUndo(h => { h.Coins -= amount; return true; });
        return true;
    }
}
[RegisterCommandUndo]
sealed class NoReceipt : CliCommand<Host, int>
{
    protected override bool OnExecute(Host host, int amount) => true;
}
[RegisterCommandUndo]
sealed class NoParameter : PMR_BaseCommand
{
    public override void Execute() => ((Host)Owner).Coins++;
    public override void Undo() => ((Host)Owner).Coins--;
}
[RegisterCommandUndo]
sealed class AsyncCoins : PMR_BaseCommand<int>, IAsyncCliCommand
{
    public readonly TaskCompletionSource<bool> Done = new TaskCompletionSource<bool>();
    private int amount;
    public Task Completion => Done.Task;
    public bool IsRunning => !Completion.IsCompleted;
    public override void Execute(int value) { amount = value; ((Host)Owner).Coins += value; }
    public override void Undo() => ((Host)Owner).Coins -= amount;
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

    public static async Task Main()
    {
        var host = new Host();
        var command = new Coins();
        host.RegisterCommand(command);
        CliCommandCatalog.Declare(typeof(Coins));
        using var first = Session(host);
        using var second = Session(host);
        Check(first.Dispatch("/coins 10").Succeeded, "CLI dispatch");
        Check(second.Dispatch("/coins 20").Succeeded, "second channel dispatch");
        Check(first.Undo().Succeeded && host.Coins == 20, "first channel retains its amount");
        Check(second.Undo().Succeeded && host.Coins == 0, "second channel retains its amount");

        Run(first, host, command, 3); Run(first, host, command, 7);
        Check(first.Undo().Succeeded && host.Coins == 3, "latest snapshot");
        Check(first.Undo().Succeeded && host.Coins == 0, "older snapshot");
        Check(first.Undo().Code == "UNDO_EMPTY", "no double reversal");
        Check(first.Dispatch("/coins nope").Code == "INVALID_ARGUMENT" && first.UndoCount == 0, "parse failure adds no history");
        var throwing = new ThrowsOnExecute(); host.RegisterCommand(throwing);
        Check(Run(first, host, throwing, 1).Code == "INVOCATION_FAILED" && first.UndoCount == 0, "throwing execution adds no history");
        var inherited = new InheritedCoins(); host.RegisterCommand(inherited);
        Run(first, host, inherited, 2);
        Check(first.Undo().Succeeded && host.Coins == 0, "inherited attribute");
        var statusUndo = new StatusUndo(); host.RegisterCommand(statusUndo);
        Run(first, host, statusUndo, 2); host.RejectUndo = true;
        Check(first.Undo().Code == "UNDO_REJECTED" && first.UndoCount == 1 && host.Coins == 2, "business undo rejection retains receipt");
        host.RejectUndo = false;
        Check(first.Undo().Succeeded && host.Coins == 0, "business undo retry");

        var rejected = new Rejected(); host.RegisterCommand(rejected);
        Check(Run(first, host, rejected, 1).Code == "COMMAND_REJECTED" && first.UndoCount == 0, "business rejection adds no history");
        var untagged = new Untagged(); host.RegisterCommand(untagged);
        Run(first, host, untagged, 1);
        Check(first.Undo().Code == "UNDO_UNSUPPORTED", "untagged command remains a barrier");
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
        Check(first.Undo().Code == "UNDO_UNSUPPORTED", "provider opting out is respected");
        first.Reset(); first.SetAuthorityEnabled(true);

        var noParameter = new NoParameter(); host.RegisterCommand(noParameter);
        Check(first.DispatchHosted(host, noParameter, noParameter.Execute).Succeeded && first.Undo().Succeeded && host.Coins == 0, "parameterless command");
        var asyncCommand = new AsyncCoins(); host.RegisterCommand(asyncCommand);
        var pending = Run(first, host, asyncCommand, 8);
        Check(!pending.Completed && first.Undo().Code == "BUSY", "wait for async completion");
        asyncCommand.Done.SetResult(true); await first.Pending;
        Check(pending.Succeeded && first.Undo().Succeeded && host.Coins == 0, "async undo after completion");
        var stale = new AsyncCoins(); host.RegisterCommand(stale);
        var staleResult = Run(first, host, stale, 2);
        host.UnRegisterCommand(stale); host.RegisterCommand(stale);
        stale.Done.SetResult(true); await first.Pending;
        Check(staleResult.Code == "HOST_UNAVAILABLE" && first.UndoCount == 0, "async re-registration cannot create a stale receipt");
        host.Coins = 0;

        for (int i = 1; i <= 6; i++) Run(first, host, command, i);
        Check(first.UndoCount == 5, "bounded history");
        for (int i = 0; i < 5; i++) Check(first.Undo().Succeeded, "bounded reversal " + i);
        Check(host.Coins == 1, "eviction does not reverse discarded operation");
        Run(first, host, command, 4); first.Reset();
        Check(first.UndoCount == 0 && host.Coins == 5, "reset releases without reversal");
        Console.WriteLine("PASS: " + checks + " Command Undo checks");
    }
}
