using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace PMR_Model
{
    /// <summary>Generated Slot declarations only; never retains live Models, Positions or Slots.</summary>
    public static class PMR_SlotInitialization
    {
        private sealed class Entry
        {
            internal FieldInfo Field;
            internal Func<PMR_BaseModel, SlotPosition> Dig;
        }

        private static readonly Dictionary<Type, List<Entry>> declarations = new Dictionary<Type, List<Entry>>();

        /// <summary>Compiler integration. The generated call uses typeof(Model).GetField with a literal name
        /// so UnityLinker can retain private fields, and a direct DigSlot&lt;T&gt; factory for AOT.</summary>
        public static void Register(FieldInfo field, Func<PMR_BaseModel, SlotPosition> dig)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));
            if (dig == null) throw new ArgumentNullException(nameof(dig));
            if (!typeof(PMR_BaseModel).IsAssignableFrom(field.DeclaringType) || field.IsStatic || field.IsInitOnly ||
                !(field.FieldType == typeof(SlotPosition) ||
                  field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(SlotPosition<>)))
                throw new ArgumentException("DigOnInit requires a writable instance SlotPosition field on a Model.", nameof(field));
            if (!declarations.TryGetValue(field.DeclaringType, out List<Entry> entries))
            {
                entries = new List<Entry>();
                declarations.Add(field.DeclaringType, entries);
            }
            var entry = new Entry { Field = field, Dig = dig };
            int existing = entries.FindIndex(value => value.Field.Name == field.Name);
            if (existing < 0) entries.Add(entry);
            else entries[existing] = entry; // Provider replay must not duplicate occupancies.
        }

        internal static void Initialize(PMR_BaseModel model) => InitializeType(model, model.GetType());

        private static void InitializeType(PMR_BaseModel model, Type type)
        {
            if (type == typeof(PMR_BaseModel)) return;
            InitializeType(model, type.BaseType);
#if !ENABLE_IL2CPP || UNITY_EDITOR
            Discover(type);
#endif
            if (!declarations.TryGetValue(type, out List<Entry> entries)) return;
            foreach (Entry entry in entries)
                entry.Field.SetValue(model, entry.Dig(model));
        }

#if !ENABLE_IL2CPP || UNITY_EDITOR
        private static readonly HashSet<Type> discovered = new HashSet<Type>();

        private static void Discover(Type type)
        {
            if (discovered.Contains(type)) return;
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Static |
                                                       BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var attribute = field.GetCustomAttribute<DigOnInitAttribute>();
                if (attribute == null) continue;
                if (declarations.TryGetValue(type, out List<Entry> entries) && entries.Exists(entry => entry.Field.Name == field.Name))
                    continue;
                Type inferred = field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(SlotPosition<>)
                    ? field.FieldType.GetGenericArguments()[0] : null;
                Type slotType = attribute.SlotType ?? inferred;
                if (slotType == null || !typeof(BaseSlot).IsAssignableFrom(slotType) || slotType.IsAbstract ||
                    slotType.ContainsGenericParameters || slotType.GetConstructor(Type.EmptyTypes) == null ||
                    inferred != null && inferred != slotType)
                    throw new InvalidOperationException(type.FullName + "." + field.Name +
                        ": DigOnInit needs a concrete Slot with a public parameterless constructor. " +
                        "Use SlotPosition<TSlot> or specify typeof(TSlot) on a non-generic Position.");
                MethodInfo dig = typeof(PMR_BaseModel).GetMethod(nameof(PMR_BaseModel.DigSlot)).MakeGenericMethod(slotType);
                Register(field, model =>
                {
                    try { return (SlotPosition)dig.Invoke(model, null); }
                    catch (TargetInvocationException error) when (error.InnerException != null)
                    {
                        ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                        throw;
                    }
                });
            }
            discovered.Add(type);
        }
#endif
    }
}
