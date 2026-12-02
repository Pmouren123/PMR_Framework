using System;
using PMR_Command;
using UnityEditor;

namespace PMR.Editor
{
    [EditorCommandAttribute("AssetPing", "<Assets/... 或 Packages/...>", "在 Project 中定位并高亮资源，支持带空格的完整资源路径")]
    [EditorCommandPathMapping]
    public sealed class AssetPingCommand : EditorCommand, ICommandStatus
    {
        public override bool IsReadOnly => true;
        public bool LastSucceeded { get; private set; }

        public override void Execute(CliContext context)
        {
            LastSucceeded = false;
            string path = EditorCommandPath.Required(context.Arguments);
            if (path != "Assets" && !path.StartsWith("Assets/", StringComparison.Ordinal) && !path.StartsWith("Packages/", StringComparison.Ordinal))
                throw new ArgumentException("资源路径须以 Assets/ 或 Packages/ 开头。");
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset == null)
            {
                context.Reply("找不到资源：" + path, CliLogLevel.Error);
                return;
            }
            EditorGUIUtility.PingObject(asset);
            LastSucceeded = true;
            context.Reply("已定位资源：" + path);
        }
    }
}
