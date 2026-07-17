using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace PMR
{
    /// <summary>仿 JsonUtility 的二进制序列化器, [Serializable] 类型自动按字段序列化</summary>
    public static class PMR_NetSerializer
    {
        private static readonly Dictionary<Type, Action<object, PMR_BinaryWriter>> wCache
            = new Dictionary<Type, Action<object, PMR_BinaryWriter>>();
        private static readonly Dictionary<Type, Func<PMR_BinaryReader, object>> rCache
            = new Dictionary<Type, Func<PMR_BinaryReader, object>>();

        /// <summary>序列化对象到 Writer (自动判断类型)</summary>
        public static void Write(object obj, PMR_BinaryWriter writer)
        {
            if (obj == null)
            {
                writer.WriteByte(0); // null marker
                return;
            }
            writer.WriteByte(1); // not null

            var type = obj.GetType();
            var w = GetWriter(type);
            if (w != null)
                w(obj, writer);
            else
                WriteFallback(obj, writer);
        }

        /// <summary>从 Reader 反序列化对象</summary>
        public static object Read(Type type, PMR_BinaryReader reader)
        {
            byte notNull = reader.ReadByte();
            if (notNull == 0) return null;

            var r = GetReader(type);
            if (r != null)
                return r(reader);
            return ReadFallback(type, reader);
        }

        /// <summary>检查类型是否支持二进制自动序列化</summary>
        public static bool IsSupported(Type type)
        {
            var w = GetWriter(type);
            return w != null;
        }

        #region Cache

        private static Action<object, PMR_BinaryWriter> GetWriter(Type type)
        {
            if (wCache.TryGetValue(type, out var w)) return w;
            w = BuildWriter(type);
            wCache[type] = w; // null means unsupported
            return w;
        }

        private static Func<PMR_BinaryReader, object> GetReader(Type type)
        {
            if (rCache.TryGetValue(type, out var r)) return r;
            r = BuildReader(type);
            rCache[type] = r;
            return r;
        }

        #endregion

        #region Expression Tree 构建

        private static Action<object, PMR_BinaryWriter> BuildWriter(Type type)
        {
            if (type.GetCustomAttribute<SerializableAttribute>() == null)
                return null;

            var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
            if (fields.Length == 0) return (obj, w) => { };

            var objP = Expression.Parameter(typeof(object), "obj");
            var wP = Expression.Parameter(typeof(PMR_BinaryWriter), "w");
            var inst = Expression.Convert(objP, type);
            var body = new List<Expression>();

            foreach (var f in fields)
            {
                if (f.IsInitOnly) continue;
                if (f.GetCustomAttribute<NonSerializedAttribute>() != null) continue;

                var write = EmitWrite(Expression.Field(inst, f), f.FieldType, wP);
                if (write != null) body.Add(write);
            }

            if (body.Count == 0) return (obj, w) => { };
            var block = body.Count == 1 ? body[0] : Expression.Block(body);
            return Expression.Lambda<Action<object, PMR_BinaryWriter>>(block, objP, wP).Compile();
        }

        private static Func<PMR_BinaryReader, object> BuildReader(Type type)
        {
            if (type.GetCustomAttribute<SerializableAttribute>() == null)
                return null;

            var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
            var rP = Expression.Parameter(typeof(PMR_BinaryReader), "r");
            var inst = Expression.Variable(type, "inst");
            var body = new List<Expression>
            {
                Expression.Assign(inst, Expression.New(type))
            };

            foreach (var f in fields)
            {
                if (f.IsInitOnly) continue;
                if (f.GetCustomAttribute<NonSerializedAttribute>() != null) continue;

                var read = EmitRead(Expression.Field(inst, f), f.FieldType, rP);
                if (read != null) body.Add(read);
            }

            body.Add(Expression.Convert(inst, typeof(object)));
            var block = Expression.Block(new[] { inst }, body);
            return Expression.Lambda<Func<PMR_BinaryReader, object>>(block, rP).Compile();
        }

        private static Expression EmitWrite(Expression value, Type type, Expression wP)
        {
            if (type == typeof(int))    return ExprCall(wP, nameof(PMR_BinaryWriter.WriteInt), value);
            if (type == typeof(uint))   return ExprCall(wP, nameof(PMR_BinaryWriter.WriteUInt), value);
            if (type == typeof(short))  return ExprCall(wP, nameof(PMR_BinaryWriter.WriteShort), value);
            if (type == typeof(ushort)) return ExprCall(wP, nameof(PMR_BinaryWriter.WriteUShort), value);
            if (type == typeof(byte))   return ExprCall(wP, nameof(PMR_BinaryWriter.WriteByte), value);
            if (type == typeof(sbyte))  return ExprCall(wP, nameof(PMR_BinaryWriter.WriteSByte), value);
            if (type == typeof(long))   return ExprCall(wP, nameof(PMR_BinaryWriter.WriteLong), value);
            if (type == typeof(ulong))  return ExprCall(wP, nameof(PMR_BinaryWriter.WriteULong), value);
            if (type == typeof(float))  return ExprCall(wP, nameof(PMR_BinaryWriter.WriteFloat), value);
            if (type == typeof(double)) return ExprCall(wP, nameof(PMR_BinaryWriter.WriteDouble), value);
            if (type == typeof(bool))   return ExprCall(wP, nameof(PMR_BinaryWriter.WriteBool), value);
            if (type == typeof(string)) return ExprCall(wP, nameof(PMR_BinaryWriter.WriteString), value);
            if (type.IsEnum)
            {
                var uv = Expression.Convert(value, type.GetEnumUnderlyingType());
                return EmitWrite(uv, type.GetEnumUnderlyingType(), wP);
            }
            if (type.IsArray)
            {
                var mi = typeof(PMR_NetSerializer).GetMethod(nameof(WriteArray), BindingFlags.NonPublic | BindingFlags.Static)
                    .MakeGenericMethod(type.GetElementType());
                return Expression.Call(mi, value, wP);
            }
            if (type.GetCustomAttribute<SerializableAttribute>() != null)
                return Expression.Call(typeof(PMR_NetSerializer), nameof(WriteNested),
                    null, Expression.Convert(value, typeof(object)), wP);

            return null;
        }

        private static Expression EmitRead(Expression field, Type type, Expression rP)
        {
            if (type == typeof(int))    return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadInt)));
            if (type == typeof(uint))   return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadUInt)));
            if (type == typeof(short))  return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadShort)));
            if (type == typeof(ushort)) return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadUShort)));
            if (type == typeof(byte))   return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadByte)));
            if (type == typeof(sbyte))  return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadSByte)));
            if (type == typeof(long))   return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadLong)));
            if (type == typeof(ulong))  return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadULong)));
            if (type == typeof(float))  return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadFloat)));
            if (type == typeof(double)) return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadDouble)));
            if (type == typeof(bool))   return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadBool)));
            if (type == typeof(string)) return ExprAssign(field, ExprCallReturn(rP, nameof(PMR_BinaryReader.ReadString)));
            if (type.IsEnum)
            {
                var ut = type.GetEnumUnderlyingType();
                var mi = typeof(PMR_BinaryReader).GetMethod(ReadMethodName(ut));
                return Expression.Assign(field, Expression.Convert(Expression.Call(rP, mi), type));
            }
            if (type.IsArray)
            {
                var mi = typeof(PMR_NetSerializer).GetMethod(nameof(ReadArray), BindingFlags.NonPublic | BindingFlags.Static)
                    .MakeGenericMethod(type.GetElementType());
                return Expression.Assign(field, Expression.Call(mi, rP));
            }
            if (type.GetCustomAttribute<SerializableAttribute>() != null)
            {
                var readObj = Expression.Call(typeof(PMR_NetSerializer), nameof(ReadNested),
                    null, Expression.Constant(type), rP);
                return Expression.Assign(field, Expression.Convert(readObj, type));
            }

            return null;
        }

        private static Expression ExprCall(Expression instance, string method, params Expression[] args)
        {
            var mi = typeof(PMR_BinaryWriter).GetMethod(method);
            return Expression.Call(instance, mi, args);
        }

        private static Expression ExprCallReturn(Expression instance, string method)
        {
            var mi = typeof(PMR_BinaryReader).GetMethod(method);
            return Expression.Call(instance, mi);
        }

        private static Expression ExprAssign(Expression left, Expression right)
        {
            return Expression.Assign(left, right);
        }

        private static string ReadMethodName(Type t)
        {
            if (t == typeof(int))    return nameof(PMR_BinaryReader.ReadInt);
            if (t == typeof(uint))   return nameof(PMR_BinaryReader.ReadUInt);
            if (t == typeof(short))  return nameof(PMR_BinaryReader.ReadShort);
            if (t == typeof(ushort)) return nameof(PMR_BinaryReader.ReadUShort);
            if (t == typeof(byte))   return nameof(PMR_BinaryReader.ReadByte);
            if (t == typeof(sbyte))  return nameof(PMR_BinaryReader.ReadSByte);
            if (t == typeof(long))   return nameof(PMR_BinaryReader.ReadLong);
            if (t == typeof(ulong))  return nameof(PMR_BinaryReader.ReadULong);
            return nameof(PMR_BinaryReader.ReadInt);
        }

        #endregion

        #region Array / Nested helpers

        private static void WriteArray<T>(T[] array, PMR_BinaryWriter writer)
        {
            if (array == null) { writer.WriteUShort(0); return; }
            writer.WriteUShort((ushort)array.Length);

            var w = GetWriter(typeof(T));
            if (w != null)
            {
                for (int i = 0; i < array.Length; i++)
                    w(array[i], writer);
            }
            else
            {
                for (int i = 0; i < array.Length; i++)
                    WriteFallback(array[i], writer);
            }
        }

        private static T[] ReadArray<T>(PMR_BinaryReader reader)
        {
            int count = reader.ReadUShort();
            if (count == 0) return Array.Empty<T>();

            var result = new T[count];
            var r = GetReader(typeof(T));
            if (r != null)
            {
                for (int i = 0; i < count; i++)
                    result[i] = (T)r(reader);
            }
            else
            {
                for (int i = 0; i < count; i++)
                    result[i] = (T)ReadFallback(typeof(T), reader);
            }
            return result;
        }

        private static void WriteNested(object obj, PMR_BinaryWriter writer)
        {
            if (obj == null) { writer.WriteByte(0); return; }
            writer.WriteByte(1);
            var w = GetWriter(obj.GetType());
            w?.Invoke(obj, writer);
        }

        private static object ReadNested(Type type, PMR_BinaryReader reader)
        {
            byte notNull = reader.ReadByte();
            if (notNull == 0) return null;
            return GetReader(type)?.Invoke(reader);
        }

        #endregion

        #region JsonUtility 回退

        private static void WriteFallback(object obj, PMR_BinaryWriter writer)
        {
            var type = obj.GetType();
            writer.WriteByte(0); // marker: JSON fallback
            var json = JsonUtility.ToJson(obj);
            var bytes = Encoding.UTF8.GetBytes(json);
            writer.WriteUShort((ushort)bytes.Length);
            writer.WriteRaw(bytes);
        }

        private static object ReadFallback(Type type, PMR_BinaryReader reader)
        {
            byte marker = reader.ReadByte();
            if (marker == 0)
            {
                int len = reader.ReadUShort();
                var json = Encoding.UTF8.GetString(reader.ReadRaw(len));
                return JsonUtility.FromJson(json, type);
            }
            return null;
        }

        #endregion
    }
}
