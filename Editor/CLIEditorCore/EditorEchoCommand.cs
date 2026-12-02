namespace PMR.Editor
{
    [EditorCommandAttribute("editor.echo", "[text]", "回显文本，测试 PMR CLI Editor 通道和 AI 桥")]
    public sealed class EditorEchoCommand : EditorCommand
    {
        public override bool IsReadOnly => true;

        public override void Execute(CliContext context)
            => context.Reply(string.IsNullOrEmpty(context.Arguments) ? "PMR CLI EditorCommand ready." : context.Arguments);
    }
}
