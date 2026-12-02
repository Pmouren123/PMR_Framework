using System;
using System.Linq;
using UnityEditor;

namespace PMR.Editor
{
    [EditorCommandAttribute("SelectionInfo", "", "查看 Editor 当前选中对象的名称、类型、ID 和资源路径")]
    public sealed class SelectionInfoCommand : EditorCommand
    {
        public override bool IsReadOnly => true;

        public override void Execute(CliContext context)
        {
            if (!string.IsNullOrWhiteSpace(context.Arguments)) throw new ArgumentException("SelectionInfo 不接受参数。");
            var selected = Selection.objects.Where(item => item != null).ToArray();
            context.Reply(selected.Length == 0 ? "当前没有选中对象。" : "当前选中 " + selected.Length + " 个对象：\n" +
                string.Join("\n", selected.Select(item => item.name + " | " + item.GetType().FullName +
                    " | id=" + PMR_DebugPanelUtility.GetObjectId(item) + " | " + AssetDatabase.GetAssetPath(item))));
        }
    }
}
