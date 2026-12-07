#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace PMR.Editor
{
    /// <summary>Reads compiled code only. Never constructs centers or invokes business code.</summary>
    internal sealed class PMR_EventCodeIndex
    {
        internal sealed class Site
        {
            internal string EventId;
            internal MethodBase Caller;
            internal MethodBase Callback;
            internal bool Subscription;
            internal int Offset;
        }

        internal sealed class Definition
        {
            internal Type Center;
            internal string Name;
            internal Type EventType;
        }

        private readonly Dictionary<string, List<Site>> sites = new Dictionary<string, List<Site>>();
        private readonly Dictionary<FieldInfo, Value> fieldValues = new Dictionary<FieldInfo, Value>();
        private readonly Dictionary<MethodBase, Value> returns = new Dictionary<MethodBase, Value>();
        private readonly Dictionary<string, Definition> definitions = new Dictionary<string, Definition>();
        private static readonly Dictionary<short, OpCode> opCodes = MakeOpCodes();
        internal int UnreadableMethods { get; private set; }

        internal IEnumerable<Definition> GetDefinitions(Type type)
        {
            var names = new HashSet<string>();
            for (Type cursor = type; cursor != null && cursor != typeof(PMR_EventCenter); cursor = cursor.BaseType)
                foreach (var definition in definitions.Values)
                    if (definition.Center == cursor && names.Add(definition.Name)) yield return definition;
        }

        internal IReadOnlyList<Site> GetSites(Type type, string member)
        {
            var result = new List<Site>();
            for (Type cursor = type; cursor != null; cursor = cursor.BaseType)
            {
                string id = MemberId(cursor, member);
                if (sites.TryGetValue(id, out var found)) result.AddRange(found);
            }
            return result;
        }

        internal static string MemberId(Type type, string member)
            => type.AssemblyQualifiedName + ":" + NormalizeMember(member);

        private static string NormalizeMember(string name)
            => name.StartsWith("<", StringComparison.Ordinal) && name.EndsWith(">k__BackingField", StringComparison.Ordinal)
                ? name.Substring(1, name.IndexOf('>') - 1) : name;

        internal static PMR_EventCodeIndex Build(IEnumerable<Assembly> assemblies)
        {
            var index = new PMR_EventCodeIndex();
            var methods = new List<MethodBase>();
            foreach (var assembly in assemblies)
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException error) { types = error.Types; }
                foreach (var type in types)
                {
                    if (type == null) continue;
                    var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
                    foreach (var method in type.GetMethods(flags)) if (UsesEvents(method)) methods.Add(method);
                    foreach (var method in type.GetConstructors(flags)) if (UsesEvents(method)) methods.Add(method);
                }
            }
            // Propagate simple event/delegate aliases and event-returning helper methods.
            // Bounded passes keep refresh predictable; unresolved dynamic receivers are not guessed.
            for (int pass = 0; pass < 3; pass++)
                foreach (var method in methods) index.Analyze(method, false);
            foreach (var method in methods) index.Analyze(method, true);
            foreach (var list in index.sites.Values)
                list.Sort((a, b) => StringComparer.Ordinal.Compare(a.Caller.DeclaringType?.FullName + a.Caller.Name,
                    b.Caller.DeclaringType?.FullName + b.Caller.Name));
            return index;
        }

        private static bool UsesEvents(MethodBase method)
        {
            try
            {
                var body = method.GetMethodBody();
                if (body == null) return false;
                if (method is MethodInfo info && typeof(Delegate).IsAssignableFrom(info.ReturnType)) return true;
                var typeArgs = method.DeclaringType?.GetGenericArguments();
                var methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;
                foreach (var instruction in Decode(body.GetILAsByteArray()).Values)
                {
                    if (instruction.Op.OperandType == OperandType.InlineField)
                    {
                        var field = method.Module.ResolveField(instruction.Operand, typeArgs, methodArgs);
                        if (typeof(IPMR_Event).IsAssignableFrom(field.FieldType) || typeof(PMR_EventCenter).IsAssignableFrom(field.FieldType)) return true;
                    }
                    else if (instruction.Op.OperandType == OperandType.InlineMethod)
                    {
                        var called = method.Module.ResolveMethod(instruction.Operand, typeArgs, methodArgs);
                        if (called.DeclaringType != null && typeof(IPMR_Event).IsAssignableFrom(called.DeclaringType) ||
                            called.DeclaringType == typeof(PMR_EventCenter) || called is MethodInfo result &&
                            (typeof(IPMR_Event).IsAssignableFrom(result.ReturnType) || typeof(PMR_EventCenter).IsAssignableFrom(result.ReturnType))) return true;
                    }
                }
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException || error is NotSupportedException || error is BadImageFormatException) { }
            return false;
        }

        private sealed class Value
        {
            internal readonly HashSet<string> Events = new HashSet<string>();
            internal readonly HashSet<MethodBase> Callbacks = new HashSet<MethodBase>();
            internal readonly HashSet<Type> Centers = new HashSet<Type>();
            internal readonly HashSet<string> Strings = new HashSet<string>();
            internal static readonly Value Unknown = new Value();
            internal static Value Event(Type type, string name)
            { var value = new Value(); value.Events.Add(MemberId(type, name)); return value; }
            internal static Value Callback(MethodBase method)
            { var value = new Value(); value.Callbacks.Add(method); return value; }
            internal static Value Typed(Type type)
            { var value = new Value(); if (typeof(PMR_EventCenter).IsAssignableFrom(type)) value.Centers.Add(type); return value; }
            internal static Value Text(string text)
            { var value = new Value(); value.Strings.Add(text); return value; }
            internal static Value Union(Value a, Value b)
            {
                var result = new Value();
                result.Events.UnionWith(a.Events); result.Events.UnionWith(b.Events);
                result.Callbacks.UnionWith(a.Callbacks); result.Callbacks.UnionWith(b.Callbacks);
                result.Centers.UnionWith(a.Centers); result.Centers.UnionWith(b.Centers);
                result.Strings.UnionWith(a.Strings); result.Strings.UnionWith(b.Strings);
                return result;
            }
            internal bool Same(Value other) => Events.SetEquals(other.Events) && Callbacks.SetEquals(other.Callbacks) && Centers.SetEquals(other.Centers) && Strings.SetEquals(other.Strings);
            internal bool Known => Events.Count > 0 || Callbacks.Count > 0 || Centers.Count > 0 || Strings.Count > 0;
        }

        private sealed class State
        {
            internal readonly List<Value> Stack = new List<Value>();
            internal Value[] Locals;
            internal State(int count) { Locals = new Value[count]; for (int i = 0; i < count; i++) Locals[i] = Value.Unknown; }
            internal State Copy() { var copy = new State(Locals.Length); Locals.CopyTo(copy.Locals, 0); copy.Stack.AddRange(Stack); return copy; }
            internal Value Pop() { if (Stack.Count == 0) return Value.Unknown; int i = Stack.Count - 1; var value = Stack[i]; Stack.RemoveAt(i); return value; }
            internal bool Merge(State other)
            {
                bool changed = false;
                for (int i = 0; i < Locals.Length; i++)
                { var merged = Value.Union(Locals[i], other.Locals[i]); if (!merged.Same(Locals[i])) { Locals[i] = merged; changed = true; } }
                if (Stack.Count != other.Stack.Count) return changed;
                for (int i = 0; i < Stack.Count; i++)
                { var merged = Value.Union(Stack[i], other.Stack[i]); if (!merged.Same(Stack[i])) { Stack[i] = merged; changed = true; } }
                return changed;
            }
        }

        private sealed class Instruction
        {
            internal int Offset, Next;
            internal OpCode Op;
            internal int Operand;
            internal int[] Targets;
        }

        private void Analyze(MethodBase method, bool collect)
        {
            try
            {
                var body = method.GetMethodBody();
                if (body == null) return;
                var code = Decode(body.GetILAsByteArray());
                if (code.Count == 0) return;
                var states = new Dictionary<int, State>();
                var work = new Queue<int>();
                Action<int, State> enqueue = (offset, state) =>
                {
                    if (!code.ContainsKey(offset)) return;
                    if (!states.TryGetValue(offset, out var existing)) { states.Add(offset, state.Copy()); work.Enqueue(offset); }
                    else if (existing.Merge(state)) work.Enqueue(offset);
                };
                enqueue(0, new State(body.LocalVariables.Count));
                foreach (var clause in body.ExceptionHandlingClauses)
                {
                    var handler = new State(body.LocalVariables.Count);
                    if (clause.Flags == ExceptionHandlingClauseOptions.Clause || clause.Flags == ExceptionHandlingClauseOptions.Filter)
                        handler.Stack.Add(Value.Unknown);
                    enqueue(clause.HandlerOffset, handler);
                    if (clause.Flags == ExceptionHandlingClauseOptions.Filter) enqueue(clause.FilterOffset, handler);
                }
                int remainingSteps = Math.Max(1024, code.Count * 32);
                while (work.Count > 0)
                {
                    if (--remainingSteps == 0) { if (collect) UnreadableMethods++; break; }
                    var instruction = code[work.Dequeue()];
                    var state = states[instruction.Offset].Copy();
                    Transfer(method, instruction, state, collect);
                    if (instruction.Op.FlowControl == FlowControl.Return || instruction.Op.FlowControl == FlowControl.Throw) continue;
                    if (instruction.Targets != null)
                        foreach (int target in instruction.Targets) enqueue(target, state);
                    if (instruction.Op.FlowControl != FlowControl.Branch) enqueue(instruction.Next, state);
                }
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException || error is NotSupportedException || error is BadImageFormatException)
            { if (collect) UnreadableMethods++; }
        }

        private void Transfer(MethodBase owner, Instruction instruction, State state, bool collect)
        {
            var op = instruction.Op;
            int operand = instruction.Operand;
            var typeArgs = owner.DeclaringType?.GetGenericArguments();
            var methodArgs = owner.IsGenericMethod ? owner.GetGenericArguments() : null;
            if (op == OpCodes.Ldstr) { state.Stack.Add(Value.Text(owner.Module.ResolveString(operand))); return; }
            if (op == OpCodes.Ldarg || op == OpCodes.Ldarg_S || op == OpCodes.Ldarg_0 || op == OpCodes.Ldarg_1 || op == OpCodes.Ldarg_2 || op == OpCodes.Ldarg_3)
            {
                int argument = op == OpCodes.Ldarg_0 ? 0 : op == OpCodes.Ldarg_1 ? 1 : op == OpCodes.Ldarg_2 ? 2 : op == OpCodes.Ldarg_3 ? 3 : operand;
                if (!owner.IsStatic && argument == 0) state.Stack.Add(Value.Typed(owner.DeclaringType));
                else state.Stack.Add(Value.Typed(owner.GetParameters()[argument - (owner.IsStatic ? 0 : 1)].ParameterType));
                return;
            }
            if (op == OpCodes.Ldloc || op == OpCodes.Ldloc_S || op == OpCodes.Ldloc_0 || op == OpCodes.Ldloc_1 || op == OpCodes.Ldloc_2 || op == OpCodes.Ldloc_3)
            { state.Stack.Add(state.Locals[LocalIndex(op, operand)]); return; }
            if (op == OpCodes.Stloc || op == OpCodes.Stloc_S || op == OpCodes.Stloc_0 || op == OpCodes.Stloc_1 || op == OpCodes.Stloc_2 || op == OpCodes.Stloc_3)
            { state.Locals[LocalIndex(op, operand)] = state.Pop(); return; }
            if (op == OpCodes.Dup) { var value = state.Pop(); state.Stack.Add(value); state.Stack.Add(value); return; }
            if (op == OpCodes.Castclass || op == OpCodes.Isinst)
            { state.Stack.Add(Value.Union(state.Pop(), Value.Typed(owner.Module.ResolveType(operand, typeArgs, methodArgs)))); return; }
            if (op == OpCodes.Ldfld || op == OpCodes.Ldsfld || op == OpCodes.Stfld || op == OpCodes.Stsfld)
            {
                var field = owner.Module.ResolveField(operand, typeArgs, methodArgs);
                bool store = op == OpCodes.Stfld || op == OpCodes.Stsfld;
                Value value = store ? state.Pop() : Value.Unknown;
                if (op == OpCodes.Ldfld || op == OpCodes.Stfld) state.Pop();
                if (store)
                {
                    if (!collect && value.Known)
                        fieldValues[field] = fieldValues.TryGetValue(field, out var old) ? Value.Union(old, value) : value;
                }
                else if (fieldValues.TryGetValue(field, out var stored)) state.Stack.Add(stored);
                else state.Stack.Add(typeof(IPMR_Event).IsAssignableFrom(field.FieldType) ? Value.Event(field.DeclaringType, field.Name) : Value.Typed(field.FieldType));
                return;
            }
            if (op == OpCodes.Ldftn || op == OpCodes.Ldvirtftn)
            {
                if (op == OpCodes.Ldvirtftn) state.Pop();
                state.Stack.Add(Value.Callback(owner.Module.ResolveMethod(operand, typeArgs, methodArgs))); return;
            }
            if (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Newobj)
            {
                var called = owner.Module.ResolveMethod(operand, typeArgs, methodArgs);
                var parameters = called.GetParameters();
                var arguments = new Value[parameters.Length];
                for (int i = parameters.Length - 1; i >= 0; i--) arguments[i] = state.Pop();
                Value receiver = op != OpCodes.Newobj && !called.IsStatic ? state.Pop() : Value.Unknown;
                bool eventOperation = called.DeclaringType != null && typeof(IPMR_Event).IsAssignableFrom(called.DeclaringType);
                bool centerOperation = called.DeclaringType == typeof(PMR_EventCenter) && (called.Name == "Invoke" || called.Name == "Register");
                if (collect && centerOperation && arguments.Length > 0)
                    foreach (var center in receiver.Centers)
                        foreach (var name in arguments[0].Strings)
                        {
                            string id = MemberId(center, name);
                            if (!sites.TryGetValue(id, out var list)) sites.Add(id, list = new List<Site>());
                            if (called.Name == "Register" && arguments.Length > 1 && arguments[1].Callbacks.Count > 0)
                                foreach (var callback in arguments[1].Callbacks) AddSite(list, id, owner, callback, instruction.Offset, true);
                            else AddSite(list, id, owner, null, instruction.Offset, called.Name == "Register");
                        }
                if (collect && eventOperation && (called.Name == "Invoke" || called.Name == "Register"))
                {
                    foreach (string id in receiver.Events)
                    {
                        if (!sites.TryGetValue(id, out var list)) sites.Add(id, list = new List<Site>());
                        var callbacks = arguments.Length > 0 ? arguments[0].Callbacks : null;
                        if (called.Name == "Register" && callbacks != null && callbacks.Count > 0)
                            foreach (var callback in callbacks) AddSite(list, id, owner, callback, instruction.Offset, true);
                        else AddSite(list, id, owner, null, instruction.Offset, called.Name == "Register");
                    }
                }
                if (op == OpCodes.Newobj)
                {
                    Value value = Value.Typed(called.DeclaringType);
                    if (typeof(Delegate).IsAssignableFrom(called.DeclaringType))
                        foreach (var argument in arguments) value = Value.Union(value, argument);
                    state.Stack.Add(value);
                }
                else if (called is MethodInfo info && info.ReturnType != typeof(void))
                {
                    if (called.DeclaringType == typeof(PMR_EventCenter) && (called.Name == "CreateEvent" || called.Name == "OwnEvent") && arguments.Length > 0)
                    {
                        Value value = Value.Unknown;
                        foreach (var center in receiver.Centers)
                            foreach (var name in arguments[0].Strings)
                            {
                                value = Value.Union(value, Value.Event(center, name));
                                if (collect) definitions[MemberId(center, name)] = new Definition { Center = center, Name = name, EventType = info.ReturnType };
                            }
                        state.Stack.Add(value);
                    }
                    else if (returns.TryGetValue(called, out var returned)) state.Stack.Add(returned);
                    else if (typeof(IPMR_Event).IsAssignableFrom(info.ReturnType) && called.IsSpecialName && called.Name.StartsWith("get_", StringComparison.Ordinal))
                        state.Stack.Add(Value.Event(called.DeclaringType, called.Name.Substring(4)));
                    else state.Stack.Add(Value.Typed(info.ReturnType));
                }
                return;
            }
            if (op == OpCodes.Ret)
            {
                if (!collect && owner is MethodInfo info && info.ReturnType != typeof(void))
                {
                    var returned = state.Pop();
                    if (returned.Known)
                        returns[owner] = returns.TryGetValue(owner, out var old) ? Value.Union(old, returned) : returned;
                }
                return;
            }
            if (op == OpCodes.Leave || op == OpCodes.Leave_S) { state.Stack.Clear(); return; }
            for (int i = 0; i < PopCount(op.StackBehaviourPop); i++) state.Pop();
            for (int i = 0; i < PushCount(op.StackBehaviourPush); i++) state.Stack.Add(Value.Unknown);
        }

        private static void AddSite(List<Site> list, string id, MethodBase caller, MethodBase callback, int offset, bool subscription)
        {
            foreach (var site in list)
                if (site.Caller == caller && site.Callback == callback && site.Offset == offset && site.Subscription == subscription) return;
            list.Add(new Site { EventId = id, Caller = caller, Callback = callback, Offset = offset, Subscription = subscription });
        }

        private static int LocalIndex(OpCode op, int operand)
        {
            if (op == OpCodes.Ldloc_0 || op == OpCodes.Stloc_0) return 0;
            if (op == OpCodes.Ldloc_1 || op == OpCodes.Stloc_1) return 1;
            if (op == OpCodes.Ldloc_2 || op == OpCodes.Stloc_2) return 2;
            if (op == OpCodes.Ldloc_3 || op == OpCodes.Stloc_3) return 3;
            return operand;
        }

        private static int PopCount(StackBehaviour value)
        {
            if (value == StackBehaviour.Pop0 || value == StackBehaviour.Varpop) return 0;
            if (value == StackBehaviour.Pop1 || value == StackBehaviour.Popi || value == StackBehaviour.Popref) return 1;
            if (value == StackBehaviour.Pop1_pop1 || value == StackBehaviour.Popi_pop1 || value == StackBehaviour.Popi_popi ||
                value == StackBehaviour.Popi_popi8 || value == StackBehaviour.Popi_popr4 || value == StackBehaviour.Popi_popr8 || value == StackBehaviour.Popref_pop1 || value == StackBehaviour.Popref_popi) return 2;
            return 3;
        }

        private static int PushCount(StackBehaviour value) => value == StackBehaviour.Push0 || value == StackBehaviour.Varpush ? 0 : value == StackBehaviour.Push1_push1 ? 2 : 1;

        private static Dictionary<short, OpCode> MakeOpCodes()
        {
            var result = new Dictionary<short, OpCode>();
            foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Static | BindingFlags.Public))
                if (field.GetValue(null) is OpCode op) result[op.Value] = op;
            return result;
        }

        private static Dictionary<int, Instruction> Decode(byte[] bytes)
        {
            var result = new Dictionary<int, Instruction>();
            int cursor = 0;
            while (cursor < bytes.Length)
            {
                int offset = cursor;
                short value = bytes[cursor++];
                if (value == 0xfe) value = (short)(0xfe00 | bytes[cursor++]);
                var op = opCodes[value];
                var instruction = new Instruction { Offset = offset, Op = op };
                switch (op.OperandType)
                {
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineBrTarget:
                        instruction.Operand = (sbyte)bytes[cursor++]; instruction.Targets = new[] { cursor + instruction.Operand }; break;
                    case OperandType.InlineBrTarget:
                        instruction.Operand = BitConverter.ToInt32(bytes, cursor); cursor += 4; instruction.Targets = new[] { cursor + instruction.Operand }; break;
                    case OperandType.InlineSwitch:
                        int count = BitConverter.ToInt32(bytes, cursor); cursor += 4;
                        instruction.Targets = new int[count]; int end = cursor + count * 4;
                        for (int i = 0; i < count; i++, cursor += 4) instruction.Targets[i] = end + BitConverter.ToInt32(bytes, cursor);
                        break;
                    case OperandType.ShortInlineI: case OperandType.ShortInlineVar: instruction.Operand = bytes[cursor++]; break;
                    case OperandType.InlineVar: instruction.Operand = BitConverter.ToUInt16(bytes, cursor); cursor += 2; break;
                    case OperandType.InlineI8: case OperandType.InlineR: cursor += 8; break;
                    default: instruction.Operand = BitConverter.ToInt32(bytes, cursor); cursor += 4; break;
                }
                instruction.Next = cursor;
                result.Add(offset, instruction);
            }
            return result;
        }
    }
}

#endif
