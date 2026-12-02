using PMR_Command;
using UnityEditor;

namespace PMR.Editor
{
    [EditorCommandAttribute("ToolBarUse", "<映射名称或菜单路径>",
        "按 CLI 中配置的 SO 映射名称或完整路径执行 Unity 顶部菜单，例如 ToolBarUse Console 或 ToolBarUse Window/General/Console。菜单操作不注册 CLI Undo，也不进入撤销栈；如操作支持 Unity Undo，请使用 Unity 的 Edit/Undo。")]
    [EditorCommandPathMapping("Console", "Window/General/Console", "CLI", "PMR_Framework/Debug/PMR CLI",
        "CLICommands", "PMR_Framework/Debug/PMR CLI 命令查询")]
    public sealed class ToolBarUseCommand : EditorCommand, ICommandStatus
    {
        public bool LastSucceeded { get; private set; }

        public override void Execute(CliContext context)
        {
            LastSucceeded = false;
            string path = EditorCommandPath.Required(context.Arguments);
            LastSucceeded = EditorApplication.ExecuteMenuItem(path);
            context.Reply(LastSucceeded ? "已执行菜单：" + path :
                "菜单不存在或当前不可执行：" + path + "。请检查完整菜单路径、大小写及菜单启用状态。",
                LastSucceeded ? CliLogLevel.Info : CliLogLevel.Error);
        }
    }
}
