using PMR_Command;

namespace PMR.Editor
{
    [EditorCommandAttribute("DigSlot", "<Model,Slot>", "为运行中的 Model 挖坑，Slot 使用类型名或类型全名；Undo 填掉本次挖出的坑。")]
    public sealed class DigSlotCommand : EditorCommand, ICommandStatus
    {
        public bool LastSucceeded { get; private set; }

        public override void Execute(CliContext context)
        {
            LastSucceeded = false;
            SlotEditorCommandUtility.Resolve(context.Arguments, out string id, out var model, out string selector);
            var type = SlotEditorCommandUtility.ResolveSlotType(selector);
            int lifetime = model.SlotLifecycleVersion;
            var position = SlotEditorCommandUtility.Dig(model, type);
            RegisterUndo(() => SlotEditorCommandUtility.IsCurrent(id, model, lifetime) && model.FillSlot(position));
            LastSucceeded = true;
            context.Reply("已挖坑：" + id + " / " + position);
        }
    }
}
