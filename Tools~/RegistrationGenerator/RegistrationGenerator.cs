using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace PMR.CodeGeneration
{
    [Generator]
    public sealed class RegistrationGenerator : ISourceGenerator
    {
        public void Initialize(GeneratorInitializationContext context) { }

        public void Execute(GeneratorExecutionContext context)
        {
            if (context.Compilation.GetTypeByMetadataName("PMR.PMR_GeneratedRegistry") == null) return;
            var statements = new List<string>();
            foreach (var type in Types(context.Compilation.Assembly.GlobalNamespace)
                .OrderBy(t => t.ToDisplayString(), StringComparer.Ordinal))
            {
                AddSlotInitializers(context, type, statements);
                if (type.IsAbstract || type.TypeKind != TypeKind.Class || IsGeneric(type)) continue;
                var attributes = type.GetAttributes();
                var model = attributes.FirstOrDefault(a => Is(a, "PMR.RegisterModelAttribute"));
                var eventCenter = attributes.FirstOrDefault(a => Is(a, "PMR.RegisterEventCenterAttribute"));
                var system = attributes.FirstOrDefault(a => Is(a, "PMR.RegisterSystemAttribute"));
                var commands = attributes.Where(a => Derives(a.AttributeClass, "PMR.RegisterCommandAttribute")).ToArray();
                if (model == null && eventCenter == null && system == null && commands.Length == 0) continue;
                if (!Accessible(context.Compilation, type))
                {
                    Problem(context, type, "Registration types must be accessible from their assembly. Use an internal/public type (and accessible containing types), or explicit registration.");
                    continue;
                }
                string name = Name(type);
                if (eventCenter != null && Derives(type, "PMR.PMR_EventCenter"))
                {
                    if (HasConstructor(type))
                        statements.Add("global::PMR.PMR_RuntimeRegistry.RegisterEventCenter(typeof(" + name + "), " + Scope(eventCenter) + ", " + Scene(eventCenter) + ", () => new " + name + "());");
                    else Problem(context, type, "Attributed EventCenters need a public parameterless constructor.");
                }
                if (model != null && Derives(type, "PMR_Model.PMR_BaseModel"))
                {
                    if (HasConstructor(type))
                        statements.Add("global::PMR.PMR_RuntimeRegistry.RegisterModel(typeof(" + name + "), " + Scope(model) + ", " + Scene(model) +
                            ", () => { try { return new " + name + "(); } catch (global::System.Exception error) { global::UnityEngine.Debug.LogWarning(" +
                            Literal("[PMR] Failed to create attributed Model '" + type.ToDisplayString() + "': ") + " + error.Message); return null; } });");
                    else Problem(context, type, "Attributed Models need a public parameterless constructor.");
                }
                if (system != null && Derives(type, "PMR_BaseSystem"))
                    statements.Add("global::PMR.PMR_RuntimeRegistry.RegisterSystem<" + name + ">(" + Scope(system) + ", global::PMR.PMR_RuntimeRegistry.UseSerializedPriority, " + Scene(system) + ");");
                if (!Derives(type, "PMR_Command.BaseCommand")) continue;
                if (commands.Length > 0 && !HasConstructor(type))
                {
                    Problem(context, type, "Attributed Commands need a public parameterless constructor.");
                    continue;
                }
                foreach (var command in commands)
                {
                    bool cli = Is(command, "PMR.RegisterCLICommandAttribute");
                    if (!cli && !Is(command, "PMR.RegisterCommandAttribute"))
                    {
                        Problem(context, type, "Custom RegisterCommand attribute subclasses need explicit registration; their constructor behavior cannot be inferred safely.");
                        continue;
                    }
                    var hosts = cli ? new[] { command.ConstructorArguments[0] } : command.ConstructorArguments[0].Values.ToArray();
                    bool validHosts = hosts.Length > 0;
                    if (!validHosts) Problem(context, type, "Commands need at least one host.");
                    foreach (var host in hosts)
                    {
                        if (!(host.Value is INamedTypeSymbol hostType) || !Derives(hostType, "PMR_BaseSystem") || !Accessible(context.Compilation, hostType))
                        {
                            Problem(context, type, "Command hosts must be accessible PMR_BaseSystem types.");
                            validHosts = false;
                            continue;
                        }
                        if (!cli)
                            statements.Add("global::PMR.PMR_RuntimeRegistry.RegisterCommand(typeof(" + Name(hostType) + "), typeof(" + name + "), () => new " + name + "());");
                    }
                    if (cli && validHosts) AddCli(context, type, command, hosts, statements);
                }
            }
            if (statements.Count == 0 && context.Compilation.AssemblyName != "PMRFramework") return;
            var source = new StringBuilder("// <auto-generated/>\n");
            if (!context.Compilation.Assembly.GetAttributes().Any(a => Is(a, "UnityEngine.Scripting.AlwaysLinkAssemblyAttribute")))
                source.AppendLine("[assembly: global::UnityEngine.Scripting.AlwaysLinkAssembly]");
            source.AppendLine("[assembly: global::PMR.PMR_GeneratedAssemblyAttribute(1)]");
            source.AppendLine("namespace PMR.Generated { internal static class __PMRRegistrations {");
            source.AppendLine("[global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]");
            source.AppendLine("private static void Install() { global::PMR.PMR_AotProcessor.Install(" + Literal(context.Compilation.AssemblyName) + ", Apply); }");
            source.AppendLine("private static void Apply() {");
            foreach (var statement in statements) source.AppendLine(statement);
            source.AppendLine("} } }");
            context.AddSource("PMR.Registrations.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));
        }

        private static void AddSlotInitializers(GeneratorExecutionContext context, INamedTypeSymbol type, List<string> statements)
        {
            foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
            {
                var attribute = field.GetAttributes().FirstOrDefault(a => Is(a, "PMR_Model.DigOnInitAttribute"));
                if (attribute == null) continue;
                var position = field.Type as INamedTypeSymbol;
                bool typed = position?.OriginalDefinition.ToDisplayString() == "PMR_Model.SlotPosition<TSlot>";
                INamedTypeSymbol inferred = typed ? position.TypeArguments[0] as INamedTypeSymbol : null;
                var slot = attribute.ConstructorArguments.Length == 0 ? inferred : attribute.ConstructorArguments[0].Value as INamedTypeSymbol;
                if (!Derives(type, "PMR_Model.PMR_BaseModel") || IsGeneric(type) || !Accessible(context.Compilation, type) ||
                    field.IsStatic || field.IsReadOnly ||
                    !(typed || position?.ToDisplayString() == "PMR_Model.SlotPosition") ||
                    slot == null || slot.IsAbstract || slot.IsUnboundGenericType || !Derives(slot, "PMR_Model.BaseSlot") ||
                    !HasConstructor(slot) || !Accessible(context.Compilation, slot) ||
                    typed && !SymbolEqualityComparer.Default.Equals(inferred, slot))
                {
                    Problem(context, type, "DigOnInit field '" + field.Name + "' requires a writable instance SlotPosition<TSlot>, " +
                        "or SlotPosition with typeof(TSlot), on an accessible non-generic Model. " +
                        "The Slot must be accessible, concrete, and have a public parameterless constructor; explicit and inferred types must match.");
                    continue;
                }
                statements.Add("global::PMR_Model.PMR_SlotInitialization.Register(typeof(" + Name(type) + ").GetField(" + Literal(field.Name) +
                    ", global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.Public | " +
                    "global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.DeclaredOnly), " +
                    "model => model.DigSlot<" + Name(slot) + ">());");
            }
        }

        private static void AddCli(GeneratorExecutionContext context, INamedTypeSymbol type, AttributeData attribute,
            TypedConstant[] hosts, List<string> statements)
        {
            string invoke = Invocation(context, type);
            if (invoke == null) return;
            var instruction = InheritedAttribute(type, "PMR.CommandInstructionAttribute");
            string title = "", details = "";
            if (instruction != null)
            {
                if (instruction.ConstructorArguments.Length == 2) title = instruction.ConstructorArguments[0].Value as string;
                details = instruction.ConstructorArguments.Last().Value as string;
            }
            string tag = attribute.ConstructorArguments.Length > 3 ? attribute.ConstructorArguments[3].Value as string : "";
            string aliases = "new string[0]";
            foreach (var pair in attribute.NamedArguments)
            {
                if (pair.Key == "Tag") tag = pair.Value.Value as string;
                if (pair.Key == "Aliases" && !pair.Value.IsNull)
                    aliases = "new string[] {" + string.Join(",", pair.Value.Values.Select(v => Literal(v.Value as string))) + "}";
            }
            statements.Add("global::PMR.PMR_AotProcessor.RegisterCli<" + Name(type) + ">(new global::System.Type[] {" +
                string.Join(",", hosts.Where(h => h.Value is INamedTypeSymbol).Select(h => "typeof(" + Name((ITypeSymbol)h.Value) + ")")) + "}, () => new " + Name(type) + "(), " +
                Literal(attribute.ConstructorArguments[1].Value as string) + ", " + Literal(attribute.ConstructorArguments[2].Value as string) + ", " +
                Literal(tag) + ", " + aliases + ", " + Literal(title) + ", " + Literal(details) + ", (command, arguments) => { " + invoke + " });");
        }

        private static string Invocation(GeneratorExecutionContext context, INamedTypeSymbol type)
        {
            if (type.AllInterfaces.Any(i => i.ToDisplayString() == "PMR.ICliArgumentCommand"))
                return "((global::PMR.ICliArgumentCommand)command).ExecuteCli(arguments);";
            var contracts = type.AllInterfaces.Where(i => i.OriginalDefinition.ToDisplayString() == "PMR_Command.ICommand<T>").ToArray();
            if (contracts.Length > 1)
            {
                Problem(context, type, "Multiple ICommand<T> contracts are ambiguous. Implement ICliArgumentCommand.");
                return null;
            }
            if (contracts.Length == 1)
            {
                var argument = contracts[0].TypeArguments[0];
                if (!Accessible(context.Compilation, argument))
                {
                    Problem(context, type, "CLI argument types must be accessible, or use ICliArgumentCommand.");
                    return null;
                }
                return "((" + Name(contracts[0]) + ")command).Execute(" + Parse(argument) + ");";
            }
            var fields = new List<IFieldSymbol>();
            for (var current = type; current != null; current = current.BaseType)
                fields.AddRange(current.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic && f.GetAttributes().Any(a => Is(a, "PMR.CommandParameterAttribute"))));
            if (fields.Count == 1 && !fields[0].IsReadOnly)
            {
                var field = fields[0];
                if (!context.Compilation.IsSymbolAccessibleWithin(field, context.Compilation.Assembly) || !Accessible(context.Compilation, field.Type))
                {
                    Problem(context, type, "Private/protected CommandParameter fields need ICliArgumentCommand for IL2CPP, or change the field to internal/public.");
                    return null;
                }
                return "((" + Name(field.ContainingType) + ")command).@" + field.Name + " = " + Parse(field.Type) + "; command.Execute();";
            }
            if (fields.Count > 0) return "throw new global::System.ArgumentException(\"参数不匹配。\");";
            return "if (arguments.Length > 0) throw new global::System.ArgumentException(\"参数不匹配。\"); command.Execute();";
        }

        private static string Parse(ITypeSymbol type)
        {
            if (type.SpecialType == SpecialType.System_String) return "arguments";
            string check = "global::PMR.CliArgumentParser.Require(arguments)";
            if (type.TypeKind == TypeKind.Enum)
                return "(" + Name(type) + ")global::System.Enum.Parse(typeof(" + Name(type) + "), " + check + ", true)";
            switch (type.SpecialType)
            {
                case SpecialType.System_Boolean: case SpecialType.System_Char:
                    return Name(type) + ".Parse(" + check + ")";
                case SpecialType.System_Byte: case SpecialType.System_SByte:
                case SpecialType.System_Int16: case SpecialType.System_UInt16:
                case SpecialType.System_Int32: case SpecialType.System_UInt32:
                case SpecialType.System_Int64: case SpecialType.System_UInt64:
                case SpecialType.System_Single: case SpecialType.System_Double: case SpecialType.System_Decimal:
                    return Name(type) + ".Parse(" + check + ", global::System.Globalization.CultureInfo.InvariantCulture)";
                default:
                    return "global::PMR.CliArgumentParser.Unsupported<" + Name(type) + ">()";
            }
        }

        private static bool HasConstructor(INamedTypeSymbol type) => type.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public);
        private static bool IsGeneric(INamedTypeSymbol type) => type.IsGenericType || (type.ContainingType != null && IsGeneric(type.ContainingType));
        private static bool Accessible(Compilation compilation, ITypeSymbol type) => compilation.IsSymbolAccessibleWithin(type, compilation.Assembly) && !type.IsAnonymousType;
        private static bool Is(AttributeData attribute, string name) => attribute.AttributeClass?.ToDisplayString() == name;
        private static bool Derives(INamedTypeSymbol type, string name)
        {
            for (; type != null; type = type.BaseType) if (type.ToDisplayString() == name) return true;
            return false;
        }
        private static string Name(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        private static string Literal(string value) => value == null ? "null" : SymbolDisplay.FormatLiteral(value, true);
        private static string Scope(AttributeData attribute) => "global::PMR.PMR_RegistrationScope." + (Convert.ToInt32(attribute.ConstructorArguments[0].Value) == 1 ? "Scene" : "Global");
        private static string Scene(AttributeData attribute) => attribute.ConstructorArguments.Length > 1 ? Literal(attribute.ConstructorArguments[1].Value as string) : "\"\"";
        private static AttributeData InheritedAttribute(INamedTypeSymbol type, string name)
        {
            for (; type != null; type = type.BaseType)
            {
                var attribute = type.GetAttributes().FirstOrDefault(a => Is(a, name));
                if (attribute != null) return attribute;
            }
            return null;
        }
        private static IEnumerable<INamedTypeSymbol> Types(INamespaceOrTypeSymbol parent)
        {
            foreach (var member in parent.GetMembers())
            {
                if (member is INamedTypeSymbol type) yield return type;
                if (member is INamespaceOrTypeSymbol nested)
                    foreach (var child in Types(nested)) yield return child;
            }
        }
        private static void Problem(GeneratorExecutionContext context, INamedTypeSymbol type, string message)
        {
            bool il2cpp = context.Compilation.SyntaxTrees.Any(t => ((CSharpParseOptions)t.Options).PreprocessorSymbolNames.Contains("ENABLE_IL2CPP")) &&
                !context.Compilation.SyntaxTrees.Any(t => ((CSharpParseOptions)t.Options).PreprocessorSymbolNames.Contains("UNITY_EDITOR"));
            context.ReportDiagnostic(Diagnostic.Create(new DiagnosticDescriptor("PMRAOT001", "PMR AOT registration",
                "{0}: {1}", "PMR", il2cpp ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning, true), type.Locations.FirstOrDefault(), type.ToDisplayString(), message));
        }
    }
}
