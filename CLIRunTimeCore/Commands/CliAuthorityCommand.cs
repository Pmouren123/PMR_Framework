using PMR_Command;

namespace PMR
{
    public sealed class CliAuthorityCommand : CliInputCommand, ICommandStatus
    {
        public bool LastSucceeded { get; private set; }
        private PMR_CliSession session;

        public override void Execute(CliContext context)
        {
            LastSucceeded = false;
            if (!context.Session.IsAuthority) { context.Reply("当前接入端没有调试权限。", CliLogLevel.Warning); return; }
            if (context.Arguments != "-1" && context.Arguments != "0") { context.Reply("用法：/gm -1 开启，/gm 0 关闭", CliLogLevel.Warning); return; }
            session = context.Session;
            bool enabled = context.Arguments == "-1";
            bool previous = session.AuthorityEnabled;
            var owner = session;
            RegisterUndo(() => { if (!owner.IsAuthority) return false; owner.SetAuthorityEnabled(previous); return true; });
            session.SetAuthorityEnabled(enabled);
            LastSucceeded = true;
            context.Reply(enabled ? "调试权限已开启。输入 /help 查看命令，Tab 补全。" : "调试权限已关闭。");
        }

    }
}
