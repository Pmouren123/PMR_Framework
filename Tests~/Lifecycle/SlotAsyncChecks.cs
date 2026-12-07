using System;
using System.Threading;
using System.Threading.Tasks;
using PMR_Model;

internal static class SlotAsyncChecks
{
    public sealed class Lease : IDisposable
    {
        public int Disposals;
        public bool ThrowOnDispose;
        public void Dispose()
        {
            Disposals++;
            if (ThrowOnDispose) throw new InvalidOperationException("lease release failed");
        }
    }

    public sealed class PropertySlot : PMR_BaseSlot
    {
        public int a { get; set; }
        public string b { get; set; }
        internal readonly TaskCompletionSource<object> Gate = new TaskCompletionSource<object>();
        internal readonly Lease Early = new Lease(), Late = new Lease();
        internal int Loads, Fills;
        internal bool FailLoad, FailFill;
        internal CancellationToken Token;

        protected override async Task OnLoadAsync(CancellationToken cancellationToken)
        {
            Loads++;
            Token = cancellationToken;
            Own(Early);
            // Deliberately ignore cancellation to exercise native operations that cannot be interrupted.
            await Gate.Task;
            Own(Late);
            a = 42;
            b = "loaded";
            if (FailLoad) throw new InvalidOperationException("load failed");
        }

        protected override void OnFill()
        {
            Fills++;
            a = 0;
            b = null;
            if (FailFill) throw new InvalidOperationException("fill failed");
        }

        public override object CaptureUndoState() => a;
        public override void RestoreUndoState(object state) => a = (int)state;
    }

    public sealed class PlainSlot : PMR_BaseSlot
    {
        public int a { get; set; }
    }

    public sealed class State : PMR_BaseModel
    {
        public SlotPosition<PropertySlot> pos1;
        protected override void OnInitModel()
        {
            pos1 = DigSlot<PropertySlot>();
            _ = pos1.LoadAsync();
        }
    }

    private static Exception Failure(Action action)
    {
        try { action(); }
        catch (Exception error) { return error; }
        throw new Exception("Expected Slot failure");
    }

    internal static async Task<int> Run()
    {
        int checks = 0;
        void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        var model = new State();
        ((IPMR_ModelLifecycle)model).InitModel();
        var pos = model.pos1;
        var slot = pos.GetSlot();
        Check(model.IsInitialized && pos.IsLoading && !pos.IsLoaded,
            "Model readiness is independent of a Slot load started in OnInitModel");
        Check(slot.a == 0 && pos.TryGetSlot(out PropertySlot found) && ReferenceEquals(found, slot),
            "typed Position exposes ordinary properties before load");
        Task loading = pos.LoadAsync();
        Check(ReferenceEquals(loading, pos.LoadAsync()) && slot.Loads == 1, "concurrent load requests share one operation");
        slot.Gate.SetResult(null);
        await loading;
        Check(pos.IsLoaded && !pos.IsLoading && pos.GetSlot().a == 42 && pos.GetSlot().b == "loaded",
            "load publishes typed property data");
        Check(ReferenceEquals(loading, pos.LoadAsync()) && slot.Loads == 1, "loaded occupancy is not loaded twice");
        Check(pos.Release() && !pos.IsValid && !pos.Release(), "Position release invalidates once");
        await pos.ReleaseCompletion;
        Check(slot.Early.Disposals == 1 && slot.Late.Disposals == 1 && slot.Fills == 1 && model.IsInitialized,
            "Slot owns leases and releases automatically without changing Model readiness");
        Check(!pos.TryGetSlot(out PropertySlot _) && Failure(() => pos.GetSlot()) is InvalidOperationException &&
            Failure(() => pos.LoadAsync()) is InvalidOperationException, "stale Position cannot read or reload");

        var plain = model.DigSlot<PlainSlot>();
        plain.GetSlot().a = 7;
        var oldPlain = plain.GetSlot();
        await plain.LoadAsync();
        plain.Release();
        var nextPlain = model.DigSlot<PlainSlot>();
        Check(nextPlain.GetSlot().a == 0 && !ReferenceEquals(oldPlain, nextPlain.GetSlot()),
            "property Slots require no Read/Modify boilerplate and never leak values into a later occupancy");

        var pending = model.DigSlot<PropertySlot>();
        var pendingSlot = pending.GetSlot();
        Task canceled = pending.LoadAsync();
        pending.Release();
        Check(canceled.IsCanceled && !pending.ReleaseCompletion.IsCompleted && pendingSlot.Token.IsCancellationRequested,
            "release cancels caller immediately but waits for the actual loader to stop before cleanup");
        var replacement = model.DigSlot<PropertySlot>();
        Check(!ReferenceEquals(pendingSlot, replacement.GetSlot()), "draining Slot cannot be reused");
        pendingSlot.Gate.SetResult(null);
        await pending.ReleaseCompletion;
        Check(pendingSlot.Early.Disposals == 1 && pendingSlot.Late.Disposals == 1 && replacement.GetSlot().a == 0,
            "late load resources are released and cannot contaminate a new Position");

        var failed = model.DigSlot<PropertySlot>();
        var failedSlot = failed.GetSlot();
        failedSlot.FailLoad = true;
        Task failedLoad = failed.LoadAsync();
        failedSlot.Gate.SetResult(null);
        Exception failure = null;
        try { await failedLoad; }
        catch (Exception error) { failure = error; }
        Check(failure is InvalidOperationException && !failed.IsValid && model.IsInitialized,
            "load failure cleans its Slot and leaves Model readiness unchanged");
        Check(failedSlot.Early.Disposals == 1 && failedSlot.Late.Disposals == 1, "partial load rolls back all owned leases");

        var synchronousFailure = model.DigSlot<SynchronousFailureSlot>();
        try { await synchronousFailure.LoadAsync(); Check(false, "synchronous load should fail"); }
        catch (InvalidOperationException error)
        {
            Check(error.Message == "sync load failed" && !synchronousFailure.IsValid && model.IsInitialized,
                "synchronous loader failure retains its exception and leaves Model ready");
        }

        var badCancel = model.DigSlot<PropertySlot>();
        var badCancelSlot = badCancel.GetSlot();
        Task badCancelLoad = badCancel.LoadAsync();
        using (badCancelSlot.Token.Register(() => throw new InvalidOperationException("cancel callback failed")))
        {
            Check(Failure(() => badCancel.Release()) is AggregateException && badCancelLoad.IsCanceled,
                "throwing cancellation callbacks still invalidate the Position");
            badCancelSlot.Gate.SetResult(null);
            try { await badCancel.ReleaseCompletion; Check(false, "cancellation error should remain visible"); }
            catch (AggregateException)
            {
                Check(badCancelSlot.Early.Disposals == 1 && badCancelSlot.Late.Disposals == 1,
                    "deferred cleanup preserves cancellation errors while releasing every lease");
            }
        }

        var brokenFill = model.DigSlot<PropertySlot>();
        var brokenSlot = brokenFill.GetSlot();
        brokenSlot.Gate.SetResult(null);
        await brokenFill.LoadAsync();
        brokenSlot.FailFill = true;
        brokenSlot.Early.ThrowOnDispose = true;
        Check(Failure(() => brokenFill.Release()) is AggregateException && brokenFill.ReleaseCompletion.IsFaulted &&
            brokenSlot.Early.Disposals == 1 && brokenSlot.Late.Disposals == 1,
            "cleanup continues through hook and lease errors and reports release failure");

        var restoring = model.DigSlot<PropertySlot>();
        var restoringSlot = restoring.GetSlot();
        restoringSlot.a = 9;
        object snapshot = restoringSlot.CaptureUndoState();
        Task abandoned = restoring.LoadAsync();
        restoring.Release();
        Task oldRelease = restoring.ReleaseCompletion;
        model.RestoreSlot<PropertySlot>(restoring, snapshot);
        Check(restoring.IsValid && restoring.GetSlot().a == 9 && !restoring.IsLoaded,
            "Undo restores typed logical Position with an independent load state");
        restoringSlot.Gate.SetResult(null);
        await oldRelease;
        Check(abandoned.IsCanceled && !restoring.ReleaseCompletion.IsCompleted && restoring.GetSlot().a == 9,
            "old load completion cannot mark a restored occupancy loaded or released");

        var dying = model.DigSlot<PropertySlot>();
        var dyingSlot = dying.GetSlot();
        Task dyingLoad = dying.LoadAsync();
        ((IPMR_ModelLifecycle)model).DisposeModel();
        Check(!dying.IsValid && dyingLoad.IsCanceled && model.SlotCount == 0 && !model.IsInitialized,
            "Model disposal invalidates all Slot positions and cancels pending loads");
        dyingSlot.Gate.SetResult(null);
        await dying.ReleaseCompletion;
        Check(dyingSlot.Early.Disposals == 1 && dyingSlot.Late.Disposals == 1,
            "pending resources drain safely after Model disposal");
        return checks;
    }

    public sealed class SynchronousFailureSlot : PMR_BaseSlot
    {
        protected override Task OnLoadAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("sync load failed");
    }
}
