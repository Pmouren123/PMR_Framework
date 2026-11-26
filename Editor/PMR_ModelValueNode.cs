using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using PMR_Model;
using UnityEngine;

namespace PMR.Editor
{
    /// <summary>A lazy editor value: collection/object getters run only when their row is expanded.</summary>
    internal sealed class PMR_ModelValueNode
    {
        public readonly string Name;
        public readonly Type ValueType;
        private readonly Func<object> reader;
        private readonly Action<object> writer;
        private readonly Func<List<PMR_ModelValueNode>> childrenFactory;
        private object value;
        private bool loaded;
        private List<PMR_ModelValueNode> children;
        public string Error { get; private set; }

        public PMR_ModelValueNode(string name, Type type, Func<object> read, Action<object> write = null,
            Func<List<PMR_ModelValueNode>> getChildren = null)
        {
            Name = name;
            ValueType = type;
            reader = read;
            writer = write;
            childrenFactory = getChildren;
        }

        public bool IsExpandable => childrenFactory != null || !IsSimple(ValueType);
        public bool IsEditable => writer != null && IsEditableType(ValueType);

        public object GetValue()
        {
            if (!loaded)
            {
                loaded = true;
                try { value = reader(); }
                catch (Exception e) { Error = (e.InnerException ?? e).Message; }
            }
            return value;
        }

        public bool SetValue(object next)
        {
            // Class/collection identities are never replaced by the debugger.
            if (!IsEditable) return false;
            try
            {
                writer(next);
                value = next;
                loaded = true;
                children = null;
                Error = null;
                return true;
            }
            catch (Exception e)
            {
                Error = (e.InnerException ?? e).Message;
                return false;
            }
        }

        public List<PMR_ModelValueNode> GetChildren()
        {
            if (children != null) return children;
            children = new List<PMR_ModelValueNode>();
            try
            {
                if (childrenFactory != null)
                    children = childrenFactory();
                else
                {
                    object target = GetValue();
                    if (target is IDictionary dictionary) AddDictionary(dictionary, children);
                    else if (target is IList list) AddList(list, children);
                    else if (target is IEnumerable enumerable) AddEnumerable(enumerable, children);
                    else if (target != null) children = CreateMembers(target, writer);
                }
            }
            catch (Exception e) { Error = (e.InnerException ?? e).Message; }
            return children;
        }

        public static List<PMR_ModelValueNode> CreateModelRows(PMR_BaseModel model)
        {
            var result = CreateMembers(model, null);
            if (model.DataCount > 0)
                result.Add(new PMR_ModelValueNode("Data", typeof(Dictionary<string, object>), () => model,
                    getChildren: () => CreateDataRows(model)));
            return result;
        }

        private static List<PMR_ModelValueNode> CreateMembers(object target, Action<object> writeBack)
        {
            var result = new List<PMR_ModelValueNode>();
            bool canWrite = !target.GetType().IsValueType || writeBack != null;
            for (Type type = target.GetType(); type != null && type != typeof(PMR_BaseModel) && type != typeof(object); type = type.BaseType)
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                foreach (FieldInfo field in type.GetFields(flags))
                {
                    if (field.IsStatic || field.Name.Contains("<") ||
                        (!field.IsPublic && field.GetCustomAttribute<SerializeField>() == null)) continue;
                    Action<object> set = null;
                    if (canWrite && !field.IsInitOnly && !field.IsLiteral)
                        set = next => { field.SetValue(target, next); writeBack?.Invoke(target); };
                    result.Add(new PMR_ModelValueNode(field.Name, field.FieldType, () => field.GetValue(target), set));
                }
                foreach (PropertyInfo property in type.GetProperties(flags))
                {
                    if (property.GetGetMethod() == null || property.GetIndexParameters().Length != 0) continue;
                    Action<object> set = null;
                    if (canWrite && property.GetSetMethod(true) != null)
                        set = next => { property.SetValue(target, next); writeBack?.Invoke(target); };
                    result.Add(new PMR_ModelValueNode(property.Name, property.PropertyType, () => property.GetValue(target), set));
                }
            }
            return result;
        }

        private static void AddDictionary(IDictionary dictionary, List<PMR_ModelValueNode> result)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                object key = entry.Key;
                object current = entry.Value;
                result.Add(new PMR_ModelValueNode(FormatSimple(key), current?.GetType() ?? typeof(object),
                    () => dictionary[key], dictionary.IsReadOnly ? null : (Action<object>)(next => dictionary[key] = next)));
            }
        }

        private static void AddList(IList list, List<PMR_ModelValueNode> result)
        {
            for (int i = 0; i < list.Count; i++)
            {
                int index = i;
                object current = list[index];
                result.Add(new PMR_ModelValueNode("[" + index + "]", current?.GetType() ?? typeof(object),
                    () => list[index], list.IsReadOnly ? null : (Action<object>)(next => list[index] = next)));
            }
        }

        private static void AddEnumerable(IEnumerable enumerable, List<PMR_ModelValueNode> result)
        {
            foreach (object current in enumerable)
            {
                object item = current;
                result.Add(new PMR_ModelValueNode("[" + result.Count + "]", item?.GetType() ?? typeof(object), () => item));
            }
        }

        private static List<PMR_ModelValueNode> CreateDataRows(PMR_BaseModel model)
        {
            var result = new List<PMR_ModelValueNode>();
            foreach (string key in model.DataKeys)
            {
                model.TryGet(key, out object current);
                string dataKey = key;
                result.Add(new PMR_ModelValueNode(key, current?.GetType() ?? typeof(object),
                    () => { model.TryGet(dataKey, out object value); return value; }, next => model.Set(dataKey, next)));
            }
            return result;
        }

        public static bool IsSimple(Type type)
        {
            return IsEditableType(type) || typeof(UnityEngine.Object).IsAssignableFrom(type) ||
                   type == typeof(DateTime) || type == typeof(TimeSpan) || type == typeof(Guid);
        }

        private static bool IsEditableType(Type type)
        {
            return (type.IsPrimitive && type != typeof(IntPtr) && type != typeof(UIntPtr)) ||
                   type.IsEnum || type == typeof(string) || type == typeof(decimal) ||
                   type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4) ||
                   type == typeof(Vector2Int) || type == typeof(Vector3Int) || type == typeof(Color);
        }

        public static string TypeLabel(Type type)
        {
            if (type == typeof(int)) return "int";
            if (type == typeof(float)) return "float";
            if (type == typeof(double)) return "double";
            if (type == typeof(bool)) return "bool";
            if (type == typeof(string)) return "string";
            if (type.IsArray) return TypeLabel(type.GetElementType()) + "[]";
            if (!type.IsGenericType) return type.Name;
            string name = type.Name.Split('`')[0];
            var args = new List<string>();
            foreach (Type argument in type.GetGenericArguments()) args.Add(TypeLabel(argument));
            return name + "<" + string.Join(", ", args) + ">";
        }

        public static string FormatSimple(object current)
        {
            if (current == null) return "null";
            if (current is UnityEngine.Object unityObject) return unityObject != null ? unityObject.name : "null";
            if (current is float number) return number.ToString("0.###", CultureInfo.InvariantCulture);
            if (current is double precision) return precision.ToString("0.###", CultureInfo.InvariantCulture);
            return Convert.ToString(current, CultureInfo.InvariantCulture) ?? string.Empty;
        }
    }
}
