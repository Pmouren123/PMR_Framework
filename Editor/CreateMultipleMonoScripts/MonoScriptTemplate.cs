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
                { "PMR_BaseSystem", "PMR" },
                { "PMR_BasePanel", "PMR" },
                { "PMR_BaseModel", "PMR" },
                { "PMR_BaseCommand", "PMR_Command" },
                { "BaseCommand", "PMR_Command" },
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
                sb.AppendLine("}");
            }
            else
            {
                sb.AppendLine($"namespace {ns}");
                sb.AppendLine("{");
                sb.AppendLine($"    {declaration}");
                sb.AppendLine("    {");
                sb.AppendLine("    }");
                sb.AppendLine("}");
            }

            return sb.ToString();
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

            if (KnownUsings.TryGetValue(simpleName, out string usingName)
                && !string.Equals(usingName, ns, System.StringComparison.Ordinal))
            {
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
