using System;
using System.Collections.Generic;
using System.Linq;
using PMR;
using PMR.Editor;
using PMR_Model;
using UnityEngine;

// Only runtime Model discovery is stubbed; the production commands, Model, Slots and CLI execute unchanged.
namespace PMR.Editor
{
    internal sealed class PMR_DebugModelItem
    {
        public string id, typeName, fullName, alias;
    }
    internal static class PMR_DebugInspector
    {
        public const int MaxLimit = 1000;
        internal static readonly Dictionary<string, PMR_BaseModel> Models = new();
        public static List<PMR_DebugModelItem> CollectModels(string scope, string scene, string query,
            bool includeState, bool registeredOnly, int limit) => Models.Select(pair => new PMR_DebugModelItem
            {
                id = pair.Key, typeName = pair.Value.GetType().Name,
                fullName = pair.Value.GetType().FullName, alias = "测试背包"
            }).ToList();
        public static PMR_BaseModel FindLiveModel(string id) => Models.TryGetValue(id, out var model) ? model : null;
    }
}

internal static class SlotCommandChecks
{
    public sealed class PlayerModel : PMR_BaseModel { }
    public sealed class BackpackSlot : BaseSlot<int>
    {
        public static bool FailRestore;
        private int value;
        public override int Read() => value;
        public override void Modify(int data) => value = data;
        public override object CaptureUndoState() => value;
        public override void RestoreUndoState(object state)
        {
            if (FailRestore) { value = 999; throw new InvalidOperationException("restore failed"); }
            base.RestoreUndoState(state);
        }
        protected override void OnFill() => value = 0;
    }
    public sealed class UnsupportedSlot : BaseSlot<int>
    {
        public override int Read() => 1;
        public override void Modify(int data) { }
        protected override void OnFill() { }
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception("Slot EditorCommand: " + message);
    }

    internal static void Run()
    {
        var session = CLIEditorCore.Shared.Session;
        session.Reset();
        var model = new PlayerModel();
        ((IPMR_ModelLifecycle)model).InitModel();
        string id = typeof(PlayerModel).FullName + "@Global";
        PMR_DebugInspector.Models[id] = model;
        try
        {
            Application.isPlaying = false;
            Check(!session.Dispatch("/DigSlot PlayerModel,BackpackSlot").Succeeded, "offline digging is rejected");
            Application.isPlaying = true;
            Check(session.Dispatch("/DigSlot PlayerModel,BackpackSlot").Succeeded, "dig resolves Model and Slot names");
            var position = model.Positions.Single();
            model.GetSlot<BackpackSlot>(position).Modify(42);
            Check(session.UndoCount == 1, "dig registers Undo");
            Check(session.Dispatch("/FillSlot <PlayerModel,BackpackSlot>").Succeeded && !position.IsValid,
                "fill releases the selected occupancy");
            Check(session.UndoCount == 2, "fill registers Undo");
            Check(session.Undo().Succeeded && position.IsValid && model.GetSlot<BackpackSlot>(position).Read() == 42,
                "fill Undo restores data and the Model's original handle");
            Check(session.Undo().Succeeded && !position.IsValid && model.SlotCount == 0, "preceding dig Undo remains exact after fill Undo");

            Check(session.Dispatch("/DigSlot \"测试背包\" BackpackSlot").Succeeded, "quoted alias is supported");
            var first = model.Positions.Single();
            Check(session.Dispatch("/DigSlot PlayerModel BackpackSlot").Succeeded, "same type can have independent instances");
            int historyBefore = session.UndoCount;
            Check(!session.Dispatch("/FillSlot PlayerModel BackpackSlot").Succeeded && model.SlotCount == 2 &&
                session.UndoCount == historyBefore, "ambiguous fill changes neither state nor history");
            Check(session.Dispatch("/FillSlot PlayerModel,#" + first.Id).Succeeded && !first.IsValid, "Position ID selects an exact occupancy");
            Check(session.Undo().Succeeded && first.IsValid && model.SlotCount == 2, "exact occupancy restores beside same-type Slots");
            model.FillAllSlots(); session.Reset();

            Check(session.Dispatch("/DigSlot PlayerModel BackpackSlot").Succeeded, "dig before restoration failure");
            var retryPosition = model.Positions.Single();
            model.GetSlot<BackpackSlot>(retryPosition).Modify(31);
            Check(session.Dispatch("/FillSlot PlayerModel BackpackSlot").Succeeded, "fill before restoration failure");
            BackpackSlot.FailRestore = true;
            Check(!session.Undo().Succeeded && !retryPosition.IsValid && model.SlotCount == 0,
                "failed restore cleans partial data and leaves original Position invalid");
            BackpackSlot.FailRestore = false;
            Check(session.Undo().Succeeded && retryPosition.IsValid && model.GetSlot<BackpackSlot>(retryPosition).Read() == 31,
                "detached snapshot supports restoration retry");
            model.FillAllSlots(); session.Reset();

            var unsupported = model.DigSlot<UnsupportedSlot>();
            Check(!session.Dispatch("/FillSlot PlayerModel UnsupportedSlot").Succeeded && unsupported.IsValid && session.UndoCount == 0,
                "unsupported snapshot rejects before releasing resources");
            model.FillAllSlots();

            Check(session.Dispatch("/DigSlot PlayerModel BackpackSlot").Succeeded, "dig before lifecycle change");
            ((IPMR_ModelLifecycle)model).DisposeModel();
            ((IPMR_ModelLifecycle)model).InitModel();
            Check(!session.Undo().Succeeded && model.SlotCount == 0, "old lifecycle receipt cannot mutate reinitialized Model");
            session.Reset();
            BackpackSlot.FailRestore = false;

            PMR_DebugInspector.Models[id + "2"] = new PlayerModel();
            Check(!session.Dispatch("/DigSlot PlayerModel BackpackSlot").Succeeded && model.SlotCount == 0,
                "ambiguous Model names never select an arbitrary owner");
            PMR_DebugInspector.Models.Remove(id + "2");
        }
        finally
        {
            session.Reset();
            PMR_DebugInspector.Models.Clear();
            ((IPMR_ModelLifecycle)model).DisposeModel();
            Application.isPlaying = false;
        }
        Console.WriteLine("PASS: Slot EditorCommand parsing, ownership, exact selection, data Undo, handle restoration and lifecycle isolation");
    }
}
