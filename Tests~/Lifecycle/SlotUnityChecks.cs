// Copy temporarily to Editor/PMR_SlotVerification.cs; request/result files live in project Temp.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PMR_Model;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    [InitializeOnLoad]
    internal static class PMR_SlotVerification
    {
        public struct Data { public int Count; }
        public sealed class DataSlot : BaseSlot<Data>
        {
            public static int Reads;
            private Data value;
            public override Data Read() { Reads++; return value; }
            public override void Modify(Data data) => value = data;
            public override object CaptureUndoState() => value;
            protected override void OnFill() => value = default;
        }
        public sealed class ListSlot : BaseSlot<List<int>>
        {
            private readonly List<int> values = Enumerable.Range(0, 300).ToList();
            public override List<int> Read() => values;
            public override void Modify(List<int> data) { values.Clear(); values.AddRange(data); }
            protected override void OnFill() => values.Clear();
        }
        private sealed class State : PMR_BaseModel { }

        static PMR_SlotVerification() => EditorApplication.delayCall += Run;

        private static void Run()
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp"));
            string request = Path.Combine(directory, "PMRSlotVerification.request");
            if (!File.Exists(request)) return;
            File.Delete(request);
            string result = Path.Combine(directory, "PMRSlotVerification.result");
            var model = new State();
            try
            {
                int checks = 0;
                void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
                ((IPMR_ModelLifecycle)model).InitModel();
                var position = model.DigSlot<DataSlot>();
                var slot = model.GetSlot<DataSlot>(position);
                slot.Modify(new Data { Count = 7 });
                DataSlot.Reads = 0;
                var rows = PMR_ModelValueNode.CreateSlotRows(slot);
                Check(DataSlot.Reads == 0, "constructing Slot rows must not read data");
                Check(((Data)rows[0].GetValue()).Count == 7 && DataSlot.Reads == 1, "selected Slot reads real typed data");
                Check(rows[0].GetChildren().Single().Name == "Count", "fixed data fields render");
                slot.Modify(new Data { Count = 11 });
                rows = PMR_ModelValueNode.CreateSlotRows(slot);
                Check(((Data)rows[0].GetValue()).Count == 11, "fresh selected snapshot observes runtime changes");
                object snapshot = slot.CaptureUndoState();
                Check(model.FillSlot(position) && !position.IsValid, "fill invalidates Position");
                model.RestoreSlot<DataSlot>(position, snapshot);
                Check(position.IsValid && model.GetSlot<DataSlot>(position).Read().Count == 11, "undo restores Model's original handle and data");
                model.FillSlot(position);
                var next = model.DigSlot<DataSlot>();
                Check(!position.IsValid && !ReferenceEquals(next, position), "ordinary digging never revives old Position");
                var listPosition = model.DigSlot<ListSlot>();
                var listRows = PMR_ModelValueNode.CreateSlotRows(model.GetSlot(listPosition));
                Check(listRows[0].GetChildren().Count == 257, "large collections are bounded and show truncation");
                var commands = EditorCommandCatalog.Discover();
                Check(commands.Count(command => command.Name == "DigSlot") == 1, "DigSlot is discoverable in real Unity TypeCache");
                Check(commands.Count(command => command.Name == "FillSlot") == 1, "FillSlot is discoverable in real Unity TypeCache");
                ((IPMR_ModelLifecycle)model).DisposeModel();
                Check(!next.IsValid && !listPosition.IsValid && model.SlotCount == 0, "real Model cleanup releases every Slot");
                File.WriteAllText(result, "PASS: " + checks + " Unity Slot/editor checks");
                Debug.Log(File.ReadAllText(result));
            }
            catch (Exception error)
            {
                File.WriteAllText(result, "FAIL: " + error);
                Debug.LogException(error);
            }
            finally { ((IPMR_ModelLifecycle)model).DisposeModel(); }
        }
    }
}
