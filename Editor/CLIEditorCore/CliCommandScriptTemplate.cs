using System;
using System.Linq;
using Tools.Editor;

namespace PMR.Editor
{
    internal static class CliCommandScriptTemplate
    {
        internal const string RuntimeTemplateGuid = "1a714a7cdc0592344a7fe8eb58df5541";
        internal const string EditorTemplateGuid = "5054c8a3a68c55e4a887107deb8c7f2e";

        internal static string Build(string template, bool editorCommand, string className, string ns,
            string commandName, string hint, string description, string hostType, bool pathMapping)
        {
            if (!MonoScriptNameUtility.TryValidateClassName(className, out string error)) throw new ArgumentException(error);
            if (!MonoScriptNameUtility.TryValidateNamespace(ns, out error)) throw new ArgumentException(error);
            if (string.IsNullOrWhiteSpace(commandName) || commandName.Any(char.IsWhiteSpace) || commandName.StartsWith("/"))
                throw new ArgumentException("命令名称不能为空、不能含空白，也不能以 / 开头。");
            if (!editorCommand && (string.IsNullOrWhiteSpace(hostType) ||
                !MonoScriptNameUtility.TryValidateBaseClass(hostType, MonoScriptKind.Class, out error)))
                throw new ArgumentException("请输入有效的宿主 System 类型名。");
            return template.Replace("{{CLASS_NAME}}", className)
                .Replace("{{NAMESPACE_OPEN}}", string.IsNullOrEmpty(ns) ? "" : "namespace " + ns + "\n{")
                .Replace("{{NAMESPACE_CLOSE}}", string.IsNullOrEmpty(ns) ? "" : "}")
                .Replace("{{COMMAND_NAME}}", Literal(commandName))
                .Replace("{{HINT}}", Literal(hint ?? ""))
                .Replace("{{DESCRIPTION}}", Literal(description ?? ""))
                .Replace("{{HOST_TYPE}}", editorCommand ? "" : hostType)
                .Replace("{{PATH_MAPPING}}", pathMapping && editorCommand ? "[global::PMR.Editor.EditorCommandPathMapping]" : "");
        }

        private static string Literal(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";
    }
}
