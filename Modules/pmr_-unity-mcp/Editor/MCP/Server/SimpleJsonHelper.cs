// Copyright (C) PMR. Licensed under MIT.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace PMR.UnityMCP.Editor.MCP.Server
{
    /// <summary>
    /// Module-owned JSON codec using only .NET. Objects parse to dictionaries,
    /// arrays to lists; integers retain 64-bit precision. Serializes public DTO
    /// fields/properties, anonymous responses, dictionaries and sequences.
    /// </summary>
    internal static class SimpleJsonHelper
    {
        private const int MaxDepth = 64;

        public static string Serialize(object value, bool ignoreNullMembers = false)
        {
            var output = new StringBuilder();
            WriteValue(output, value, ignoreNullMembers, 0);
            return output.ToString();
        }

        private static void WriteValue(StringBuilder output, object value, bool ignoreNull, int depth)
        {
            if (depth > MaxDepth) throw new InvalidOperationException("JSON nesting is too deep or contains a reference cycle.");
            if (value == null) { output.Append("null"); return; }
            if (value is string || value is char) { WriteString(output, value.ToString()); return; }
            if (value is bool flag) { output.Append(flag ? "true" : "false"); return; }
            if (value is DateTime date) { WriteString(output, date.ToString("o", CultureInfo.InvariantCulture)); return; }
            if (value is DateTimeOffset offset) { WriteString(output, offset.ToString("o", CultureInfo.InvariantCulture)); return; }
            if (value is Guid) { WriteString(output, value.ToString()); return; }
            if (value.GetType().IsEnum) value = Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType()), CultureInfo.InvariantCulture);
            if (value is float single && (float.IsNaN(single) || float.IsInfinity(single)) ||
                value is double number && (double.IsNaN(number) || double.IsInfinity(number)))
            {
                WriteString(output, Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }
            if (IsInteger(value) || value is float || value is double || value is decimal)
            {
                output.Append(value is float f ? f.ToString("R", CultureInfo.InvariantCulture) :
                    value is double d ? d.ToString("R", CultureInfo.InvariantCulture) :
                    Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }

            bool first = true;
            if (value is IDictionary dictionary)
            {
                output.Append('{');
                foreach (DictionaryEntry entry in dictionary)
                {
                    // JSON-RPC requires explicit null dictionary entries such as id.
                    if (!first) output.Append(',');
                    first = false;
                    WriteString(output, Convert.ToString(entry.Key, CultureInfo.InvariantCulture));
                    output.Append(':');
                    WriteValue(output, entry.Value, ignoreNull, depth + 1);
                }
                output.Append('}');
            }
            else if (value is IEnumerable sequence)
            {
                output.Append('[');
                foreach (var item in sequence)
                {
                    if (!first) output.Append(',');
                    first = false;
                    WriteValue(output, item, ignoreNull, depth + 1);
                }
                output.Append(']');
            }
            else
            {
                output.Append('{');
                foreach (var field in value.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                    if (!field.IsNotSerialized)
                        WriteMember(output, field.Name, field.GetValue(value), ignoreNull, depth, ref first);
                foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    if (property.GetGetMethod() != null && property.GetIndexParameters().Length == 0)
                        WriteMember(output, property.Name, property.GetValue(value), ignoreNull, depth, ref first);
                output.Append('}');
            }
        }

        private static void WriteMember(StringBuilder output, string name, object value, bool ignoreNull, int depth, ref bool first)
        {
            if (ignoreNull && value == null) return;
            if (!first) output.Append(',');
            first = false;
            WriteString(output, name);
            output.Append(':');
            WriteValue(output, value, ignoreNull, depth + 1);
        }

        private static void WriteString(StringBuilder output, string value)
        {
            output.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': output.Append("\\\""); break;
                    case '\\': output.Append("\\\\"); break;
                    case '\b': output.Append("\\b"); break;
                    case '\f': output.Append("\\f"); break;
                    case '\n': output.Append("\\n"); break;
                    case '\r': output.Append("\\r"); break;
                    case '\t': output.Append("\\t"); break;
                    default:
                        if (c < 32 || char.IsSurrogate(c))
                            output.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else output.Append(c);
                        break;
                }
            }
            output.Append('"');
        }

        public static bool IsInteger(object value)
        {
            return value is sbyte || value is byte || value is short || value is ushort ||
                   value is int || value is uint || value is long || value is ulong;
        }

        public static object Deserialize(string json)
        {
            if (json == null) return null;
            return new Parser(json).Parse();
        }

        public static Dictionary<string, object> DeserializeObject(string json)
        {
            return Deserialize(json) as Dictionary<string, object>
                ?? throw new FormatException("Expected a JSON object.");
        }

        private sealed class Parser
        {
            private readonly string source;
            private int position;

            public Parser(string source) { this.source = source; }

            public object Parse()
            {
                var value = ReadValue(0);
                SkipWhitespace();
                if (position != source.Length) throw Error("Unexpected trailing content");
                return value;
            }

            private object ReadValue(int depth)
            {
                if (depth > MaxDepth) throw Error("JSON nesting is too deep");
                SkipWhitespace();
                if (position >= source.Length) throw Error("Expected a value");
                switch (source[position])
                {
                    case '{':
                        position++;
                        var dictionary = new Dictionary<string, object>();
                        SkipWhitespace();
                        if (Take('}')) return dictionary;
                        do
                        {
                            SkipWhitespace();
                            var key = ReadString();
                            SkipWhitespace();
                            Require(':');
                            dictionary[key] = ReadValue(depth + 1);
                            SkipWhitespace();
                            if (Take('}')) return dictionary;
                            Require(',');
                        } while (true);
                    case '[':
                        position++;
                        var list = new List<object>();
                        SkipWhitespace();
                        if (Take(']')) return list;
                        do
                        {
                            list.Add(ReadValue(depth + 1));
                            SkipWhitespace();
                            if (Take(']')) return list;
                            Require(',');
                        } while (true);
                    case '"': return ReadString();
                    case 't': ReadLiteral("true"); return true;
                    case 'f': ReadLiteral("false"); return false;
                    case 'n': ReadLiteral("null"); return null;
                    default: return ReadNumber();
                }
            }

            private string ReadString()
            {
                Require('"');
                var text = new StringBuilder();
                while (position < source.Length)
                {
                    char c = source[position++];
                    if (c == '"') return text.ToString();
                    if (c < 32) throw Error("Unescaped control character");
                    if (c != '\\') { text.Append(c); continue; }
                    if (position == source.Length) throw Error("Incomplete string escape");
                    switch (source[position++])
                    {
                        case '"': text.Append('"'); break;
                        case '\\': text.Append('\\'); break;
                        case '/': text.Append('/'); break;
                        case 'b': text.Append('\b'); break;
                        case 'f': text.Append('\f'); break;
                        case 'n': text.Append('\n'); break;
                        case 'r': text.Append('\r'); break;
                        case 't': text.Append('\t'); break;
                        case 'u':
                            if (position + 4 > source.Length || !ushort.TryParse(source.Substring(position, 4),
                                NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                                throw Error("Invalid Unicode escape");
                            text.Append((char)code);
                            position += 4;
                            break;
                        default: throw Error("Invalid string escape");
                    }
                }
                throw Error("Unterminated string");
            }

            private object ReadNumber()
            {
                int start = position;
                Take('-');
                if (!Take('0')) ReadDigits();
                bool fractional = Take('.');
                if (fractional) ReadDigits();
                if (Take('e') || Take('E'))
                {
                    fractional = true;
                    if (!Take('+')) Take('-');
                    ReadDigits();
                }
                var raw = source.Substring(start, position - start);
                if (!fractional)
                {
                    if (long.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer)) return integer;
                    if (ulong.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var unsigned)) return unsigned;
                }
                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
                    !double.IsInfinity(number) && !double.IsNaN(number)) return number;
                throw Error("Invalid or out-of-range number");
            }

            private void ReadDigits()
            {
                int start = position;
                while (position < source.Length && source[position] >= '0' && source[position] <= '9') position++;
                if (position == start) throw Error("Expected a digit");
            }

            private void ReadLiteral(string literal)
            {
                foreach (char c in literal) Require(c);
            }

            private void SkipWhitespace()
            {
                while (position < source.Length && (source[position] == ' ' || source[position] == '\t' ||
                    source[position] == '\r' || source[position] == '\n')) position++;
            }

            private bool Take(char c)
            {
                if (position >= source.Length || source[position] != c) return false;
                position++;
                return true;
            }

            private void Require(char c)
            {
                if (!Take(c)) throw Error("Expected '" + c + "'");
            }

            private FormatException Error(string message)
            {
                return new FormatException(message + " at position " + position + ".");
            }
        }
    }
}
