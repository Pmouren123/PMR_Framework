using System;
using System.Collections.Generic;

namespace Tools.Editor
{
    public static class MonoScriptNameUtility
    {
        public const string DefaultBaseClass = "MonoBehaviour";

        private static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
            "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw",
            "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using",
            "virtual", "void", "volatile", "while", "var", "dynamic", "await", "async", "nameof",
            "when", "where", "yield", "partial", "record", "required", "init", "nint", "nuint",
            "file", "scoped", "allows"
        };

        private static readonly HashSet<string> BuiltinTypeNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "bool", "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong",
            "float", "double", "decimal", "char", "string", "object", "void", "dynamic"
        };

        public static bool IsKeyword(string name)
        {
            return !string.IsNullOrEmpty(name) && Keywords.Contains(name);
        }

        public static bool IsNoneBaseClassToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;

            string trimmed = value.Trim();
            return trimmed == "-"
                || trimmed == "无"
                || trimmed == "(无)"
                || trimmed.Equals("none", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("(none)", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsValidIdentifier(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;
            if (!char.IsLetter(name[0]) && name[0] != '_')
                return false;

            for (int i = 1; i < name.Length; i++)
            {
                if (!char.IsLetterOrDigit(name[i]) && name[i] != '_')
                    return false;
            }

            return true;
        }

        public static bool TryValidateClassName(string className, out string error)
        {
            if (!IsValidIdentifier(className))
            {
                error = $"脚本名 “{className}” 不是合法的 C# 标识符。";
                return false;
            }

            if (IsKeyword(className))
            {
                error = $"脚本名 “{className}” 是 C# 关键字。";
                return false;
            }

            error = null;
            return true;
        }

        public static bool TryValidateNamespace(string ns, out string error)
        {
            if (string.IsNullOrEmpty(ns))
            {
                error = null;
                return true;
            }

            string[] parts = ns.Split('.');
            if (parts.Length == 0)
            {
                error = $"Namespace “{ns}” 不合法。";
                return false;
            }

            foreach (string part in parts)
            {
                if (!IsValidIdentifier(part) || IsKeyword(part))
                {
                    error = $"Namespace “{ns}” 不合法。";
                    return false;
                }
            }

            error = null;
            return true;
        }

        public static bool TryValidateBaseClass(string baseClass, out string error)
        {
            if (string.IsNullOrEmpty(baseClass) || IsNoneBaseClassToken(baseClass))
            {
                error = null;
                return true;
            }

            if (!TryValidateTypeName(baseClass, out error))
                return false;

            string simpleName = GetOutermostSimpleName(baseClass);
            if (BuiltinTypeNames.Contains(simpleName) || IsKeyword(simpleName))
            {
                error = $"基类 “{baseClass}” 不能是内置类型或关键字。";
                return false;
            }

            error = null;
            return true;
        }

        public static bool TryValidateBaseClass(string baseClass, MonoScriptKind kind, out string error)
        {
            if (!Enum.IsDefined(typeof(MonoScriptKind), kind))
            {
                error = $"不支持的脚本类型：{kind}。";
                return false;
            }

            if (kind != MonoScriptKind.Enum)
                return TryValidateBaseClass(baseClass, out error);

            switch (baseClass)
            {
                case null:
                case "":
                case "byte":
                case "sbyte":
                case "short":
                case "ushort":
                case "int":
                case "uint":
                case "long":
                case "ulong":
                    error = null;
                    return true;
                default:
                    if (IsNoneBaseClassToken(baseClass))
                    {
                        error = null;
                        return true;
                    }

                    error = $"枚举底层类型 “{baseClass}” 必须是 byte、sbyte、short、ushort、int、uint、long 或 ulong。";
                    return false;
            }
        }

        public static string GetDeclarationKeyword(MonoScriptKind kind)
        {
            switch (kind)
            {
                case MonoScriptKind.Class: return "class";
                case MonoScriptKind.Interface: return "interface";
                case MonoScriptKind.Enum: return "enum";
                case MonoScriptKind.Struct: return "struct";
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "不支持的脚本类型。");
            }
        }

        public static bool TryValidateTypeName(string typeName, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(typeName))
                return true;

            int index = 0;
            if (!TryParseTypeName(typeName, ref index) || SkipSpaces(typeName, ref index) < typeName.Length)
            {
                error = $"基类 “{typeName}” 不是合法的类型名。";
                return false;
            }

            return true;
        }

        public static string ResolveNamespace(string specNamespace, string nameNamespace, string defaultNamespace)
        {
            if (!string.IsNullOrWhiteSpace(specNamespace))
                return specNamespace.Trim();
            if (!string.IsNullOrWhiteSpace(nameNamespace))
                return nameNamespace.Trim();
            return defaultNamespace == null ? string.Empty : defaultNamespace.Trim();
        }

        /// <summary>
        /// spec 为 null：使用默认基类。默认基类为 null 时回退到 MonoBehaviour。
        /// spec / 默认值为空或 none 令牌：不继承。
        /// </summary>
        public static string ResolveBaseClass(string specBaseClass, string defaultBaseClass)
        {
            if (specBaseClass != null)
            {
                if (IsNoneBaseClassToken(specBaseClass) || specBaseClass.Trim().Length == 0)
                    return string.Empty;
                return specBaseClass.Trim();
            }

            if (defaultBaseClass == null)
                return DefaultBaseClass;
            if (IsNoneBaseClassToken(defaultBaseClass) || defaultBaseClass.Trim().Length == 0)
                return string.Empty;
            return defaultBaseClass.Trim();
        }

        public static string ResolveBaseClass(string specBaseClass, string defaultBaseClass, MonoScriptKind kind)
        {
            return ResolveBaseClass(specBaseClass, kind == MonoScriptKind.Class ? defaultBaseClass : string.Empty);
        }

        public static string ExpandClassName(string baseClass, string className, MonoScriptKind kind)
        {
            return kind == MonoScriptKind.Class && baseClass != null
                ? baseClass.Replace("{ClassName}", className)
                : baseClass;
        }

        public static string GetOutermostSimpleName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
                return string.Empty;

            string withoutGenerics = typeName;
            int genericIndex = typeName.IndexOf('<');
            if (genericIndex >= 0)
                withoutGenerics = typeName.Substring(0, genericIndex);

            withoutGenerics = withoutGenerics.Trim();
            int dot = withoutGenerics.LastIndexOf('.');
            return dot >= 0 ? withoutGenerics.Substring(dot + 1) : withoutGenerics;
        }

        public static void SplitQualifiedName(string raw, out string ns, out string className)
        {
            raw = raw == null ? string.Empty : raw.Trim();
            int index = raw.LastIndexOf('.');
            if (index <= 0 || index == raw.Length - 1)
            {
                ns = string.Empty;
                className = raw;
                return;
            }

            ns = raw.Substring(0, index).Trim();
            className = raw.Substring(index + 1).Trim();
        }

        public static List<MonoScriptCreateSpec> ParseLines(string text)
        {
            var specs = new List<MonoScriptCreateSpec>();
            if (string.IsNullOrWhiteSpace(text))
                return specs;

            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                bool canSplitByComma = IndexOfTopLevelChar(line, ':') < 0
                    && IndexOfTopLevelChar(line, '<') < 0
                    && (line.IndexOf(',') >= 0 || line.IndexOf(';') >= 0);

                if (canSplitByComma)
                {
                    string[] parts = line.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string part in parts)
                        AddParsedName(specs, part);
                }
                else
                {
                    AddParsedName(specs, line);
                }
            }

            return specs;
        }

        private static void AddParsedName(List<MonoScriptCreateSpec> specs, string raw)
        {
            string line = raw == null ? string.Empty : raw.Trim().TrimEnd(',', ';');
            if (string.IsNullOrEmpty(line))
                return;

            string namePart = line;
            string basePart = null;
            int colon = IndexOfTopLevelChar(line, ':');
            if (colon >= 0)
            {
                namePart = line.Substring(0, colon).Trim();
                basePart = line.Substring(colon + 1).Trim();
            }

            if (string.IsNullOrEmpty(namePart))
                return;

            MonoScriptKind kind = MonoScriptKind.Class;
            int separator = 0;
            while (separator < namePart.Length && !char.IsWhiteSpace(namePart[separator]))
                separator++;
            if (separator < namePart.Length)
            {
                string keyword = namePart.Substring(0, separator);
                switch (keyword)
                {
                    case "class": kind = MonoScriptKind.Class; break;
                    case "interface": kind = MonoScriptKind.Interface; break;
                    case "enum": kind = MonoScriptKind.Enum; break;
                    case "struct": kind = MonoScriptKind.Struct; break;
                    default: keyword = null; break;
                }

                if (keyword != null)
                    namePart = namePart.Substring(separator).Trim();
            }

            SplitQualifiedName(namePart, out string ns, out string className);
            specs.Add(new MonoScriptCreateSpec(className, ns, basePart, kind));
        }

        private static int IndexOfTopLevelChar(string text, char value)
        {
            int depth = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<')
                    depth++;
                else if (c == '>' && depth > 0)
                    depth--;
                else if (c == value && depth == 0)
                    return i;
            }

            return -1;
        }

        private static bool TryParseTypeName(string text, ref int index)
        {
            SkipSpaces(text, ref index);
            if (!TryParseQualifiedName(text, ref index))
                return false;

            SkipSpaces(text, ref index);
            if (index >= text.Length || text[index] != '<')
                return true;

            index++;
            while (true)
            {
                if (!TryParseTypeName(text, ref index))
                    return false;

                SkipSpaces(text, ref index);
                if (index < text.Length && text[index] == ',')
                {
                    index++;
                    continue;
                }

                if (index < text.Length && text[index] == '>')
                {
                    index++;
                    return true;
                }

                return false;
            }
        }

        private static bool TryParseQualifiedName(string text, ref int index)
        {
            if (!TryParseIdentifier(text, ref index))
                return false;

            while (index < text.Length && text[index] == '.')
            {
                index++;
                if (!TryParseIdentifier(text, ref index))
                    return false;
            }

            return true;
        }

        private static bool TryParseIdentifier(string text, ref int index)
        {
            if (index >= text.Length)
                return false;

            char first = text[index];
            if (!char.IsLetter(first) && first != '_')
                return false;

            index++;
            while (index < text.Length)
            {
                char c = text[index];
                if (!char.IsLetterOrDigit(c) && c != '_')
                    break;
                index++;
            }

            return true;
        }

        private static int SkipSpaces(string text, ref int index)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
                index++;
            return index;
        }
    }
}
