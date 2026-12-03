using PMR_Command;

namespace PMR.Editor
{
    [EditorCommandAttribute("FillSlot", "<Model,Slot>", "填坑并释放缓存；同类型有多个坑时 Slot 使用 #PositionId。需要 Slot 实现 CaptureUndoState，Undo 恢复原句柄和数据。")]
    public sealed class FillSlotCommand : EditorCommand, ICommandStatus
    {
        public bool LastSucceeded { get; private set; }

        public override void Execute(CliContext context)
        {
            LastSucceeded = false;
            SlotEditorCommandUtility.Resolve(context.Arguments, out string id, out var model, out string selector);
            var position = SlotEditorCommandUtility.ResolvePosition(model, selector);
            var slot = model.GetSlot(position);
            // Capture before releasing. Unsupported snapshots fail without changing live data.
            object state = slot.CaptureUndoState();
            int lifetime = model.SlotLifecycleVersion;
            if (!model.FillSlot(position)) return;
            RegisterUndo(() =>
            {
                if (!SlotEditorCommandUtility.IsCurrent(id, model, lifetime) || position.IsValid) return false;
                SlotEditorCommandUtility.Restore(model, position, state);
                return true;
            });
            LastSucceeded = true;
            context.Reply("已填坑：" + id + " / " + position);
        }
    }
}
