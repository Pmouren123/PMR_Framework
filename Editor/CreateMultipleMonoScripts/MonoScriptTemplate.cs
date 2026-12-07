using System.Collections.Generic;
using System.Text;

namespace Tools.Editor
{
    public static class MonoScriptTemplate
    {
        private static readonly Dictionary<string, string> KnownUsings =
            new Dictionary<string, string>
            {
                { "MonoBehaviour", "UnityEngine" },
                { "ScriptableObject", "UnityEngine" },
                { "Component", "UnityEngine" },
                { "Behaviour", "UnityEngine" },
                { "StateMachineBehaviour", "UnityEngine" },
                { "EditorWindow", "UnityEditor" },
                { "Editor", "UnityEditor" },
                { "PropertyDrawer", "UnityEditor" },
                { "DecoratorDrawer", "UnityEditor" },
                { "ScriptableWizard", "UnityEditor" },
                { "AssetPostprocessor", "UnityEditor" },
                { "PMR_BaseSystem", string.Empty },
                { "PMR_BasePanel", "PMR" },
                { "PMR_BaseModel", "PMR_Model" },
                { "BaseSlot", "PMR_Model" },
                { "PMR_BaseCommand", "PMR_Command" },
                { "BaseCommand", "PMR_Command" },
                { "CliCommand", "PMR" },
                { "AsyncCliCommand", "PMR" },
                { "PMR_Singleton", "PMR_Base" },
                { "PMR_MonoSingleton", "PMR_Base" },
                { "PMR_BaseView", "PMR" }
            };

        public static string BuildMonoBehaviour(string className, string ns)
        {
            return Build(className, ns, MonoScriptNameUtility.DefaultBaseClass);
        }

        public static string Build(string className, string ns, string baseClass)
        {
            return Build(className, ns, baseClass, MonoScriptKind.Class);
        }

        public static string Build(string className, string ns, string baseClass, MonoScriptKind kind)
        {
            baseClass = MonoScriptNameUtility.ResolveBaseClass(baseClass, string.Empty, kind);
            baseClass = MonoScriptNameUtility.ExpandClassName(baseClass, className, kind);
            if (!MonoScriptNameUtility.TryValidateBaseClass(baseClass, kind, out string error))
                throw new System.ArgumentException(error, nameof(baseClass));

            var sb = new StringBuilder();
            foreach (string usingName in CollectUsings(baseClass, ns))
            {
                sb.Append("using ");
                sb.Append(usingName);
                sb.AppendLine(";");
            }

            if (sb.Length > 0)
                sb.AppendLine();

            string keyword = MonoScriptNameUtility.GetDeclarationKeyword(kind);
            string declaration = string.IsNullOrEmpty(baseClass)
                ? $"public {keyword} {className}"
                : $"public {keyword} {className} : {baseClass}";

            if (string.IsNullOrEmpty(ns))
            {
                sb.AppendLine(declaration);
                sb.AppendLine("{");
                AppendBody(sb, baseClass, kind, "    ");
                sb.AppendLine("}");
            }
            else
            {
                sb.AppendLine($"namespace {ns}");
                sb.AppendLine("{");
                sb.AppendLine($"    {declaration}");
                sb.AppendLine("    {");
                AppendBody(sb, baseClass, kind, "        ");
                sb.AppendLine("    }");
                sb.AppendLine("}");
            }

            return sb.ToString();
        }

        private static void AppendBody(StringBuilder sb, string baseClass, MonoScriptKind kind, string indent)
        {
            if (kind != MonoScriptKind.Class)
                return;

            int genericIndex = baseClass.IndexOf('<');
            string commandType = (genericIndex < 0 ? baseClass : baseClass.Substring(0, genericIndex)).Trim();
            List<string> arguments = GetGenericArguments(baseClass);
            string signature;
            switch (commandType)
            {
                case "BaseSlot":
                case "PMR_Model.BaseSlot":
                    if (arguments.Count != 0) return;
                    sb.AppendLine(indent + "public override System.Type DataType => throw new System.NotImplementedException();");
                    sb.AppendLine();
                    sb.AppendLine(indent + "public override object ReadData() => throw new System.NotImplementedException();");
                    sb.AppendLine();
                    sb.AppendLine(indent + "public override void ModifyData(object data) => throw new System.NotImplementedException();");
                    sb.AppendLine();
                    sb.AppendLine(indent + "protected override void OnFill() => throw new System.NotImplementedException();");
                    return;
                case "BaseCommand":
                case "PMR_BaseCommand":
                case "PMR_Command.BaseCommand":
                case "PMR_Command.PMR_BaseCommand":
                    if (arguments.Count > 1) return;
                    signature = arguments.Count == 0
                        ? "public override void Execute()"
                        : $"public override void Execute({arguments[0]} parameter)";
                    break;
                case "CliCommand":
                case "PMR.CliCommand":
                    if (arguments.Count != 2) return;
                    signature = $"protected override bool OnExecute({arguments[0]} system, {arguments[1]} parameter)";
                    break;
                case "AsyncCliCommand":
                case "PMR.AsyncCliCommand":
                    if (arguments.Count != 2) return;
                    signature = $"protected override System.Threading.Tasks.Task<bool> OnExecuteAsync({arguments[0]} system, {arguments[1]} parameter)";
                    break;
                default:
                    return;
            }

            // Emit an unfinished operation without falsely advertising a working reversal.
            sb.AppendLine(indent + signature);
            sb.AppendLine(indent + "{");
            sb.AppendLine(indent + "    // 修改成功后用 RegisterUndo 捕获本次局部状态；通过宿主执行并从原通道撤销。");
            sb.AppendLine(indent + "    // 只读命令可覆盖 IsReadOnly => true，不需要撤销回调。");
            sb.AppendLine(indent + "    throw new System.NotImplementedException();");
            sb.AppendLine(indent + "}");
        }

        private static List<string> GetGenericArguments(string typeName)
        {
            var arguments = new List<string>();
            int start = typeName.IndexOf('<');
            if (start < 0) return arguments;
            int depth = 0;
            int argumentStart = start + 1;
            for (int i = argumentStart; i < typeName.Length; i++)
            {
                char current = typeName[i];
                if (current == '<') depth++;
                else if (current == '>')
                {
                    if (depth == 0) { arguments.Add(typeName.Substring(argumentStart, i - argumentStart).Trim()); break; }
                    depth--;
                }
                else if (current == ',' && depth == 0)
                {
                    arguments.Add(typeName.Substring(argumentStart, i - argumentStart).Trim());
                    argumentStart = i + 1;
                }
            }
            return arguments;
        }

        private static List<string> CollectUsings(string baseClass, string ns)
        {
            var usings = new List<string>();
            if (string.IsNullOrEmpty(baseClass))
                return usings;

            string simpleName = MonoScriptNameUtility.GetOutermostSimpleName(baseClass);
            if (string.IsNullOrEmpty(simpleName))
                return usings;

            bool isQualified = IsQualified(baseClass);
            if (isQualified)
                return usings;

            if (KnownUsings.TryGetValue(simpleName, out string usingName))
            {
                if (!string.IsNullOrEmpty(usingName)
                    && !string.Equals(usingName, ns, System.StringComparison.Ordinal))
                    usings.Add(usingName);
            }
            else if (simpleName.StartsWith("PMR_", System.StringComparison.Ordinal)
                     && !string.Equals("PMR", ns, System.StringComparison.Ordinal))
            {
                usings.Add("PMR");
            }

            return usings;
        }

        private static bool IsQualified(string typeName)
        {
            int genericIndex = typeName.IndexOf('<');
            string head = genericIndex >= 0 ? typeName.Substring(0, genericIndex) : typeName;
            return head.IndexOf('.') >= 0;
        }
    }
}
