using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// Reflection-free network serializer. Register binary codecs explicitly; unregistered DTOs use JsonUtility.
    /// </summary>
    public static class PMR_NetSerializer
    {
        private static readonly Dictionary<Type, Action<object, PMR_BinaryWriter>> writers =
            new Dictionary<Type, Action<object, PMR_BinaryWriter>>();
        private static readonly Dictionary<Type, Func<PMR_BinaryReader, object>> readers =
            new Dictionary<Type, Func<PMR_BinaryReader, object>>();

        static PMR_NetSerializer()
        {
            RegisterBuiltInCodecs();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            writers.Clear();
            readers.Clear();
            RegisterBuiltInCodecs();
        }

        private static void RegisterBuiltInCodecs()
        {
            Register<int>((value, writer) => writer.WriteInt(value), reader => reader.ReadInt());
            Register<uint>((value, writer) => writer.WriteUInt(value), reader => reader.ReadUInt());
            Register<short>((value, writer) => writer.WriteShort(value), reader => reader.ReadShort());
            Register<ushort>((value, writer) => writer.WriteUShort(value), reader => reader.ReadUShort());
            Register<byte>((value, writer) => writer.WriteByte(value), reader => reader.ReadByte());
            Register<sbyte>((value, writer) => writer.WriteSByte(value), reader => reader.ReadSByte());
            Register<long>((value, writer) => writer.WriteLong(value), reader => reader.ReadLong());
            Register<ulong>((value, writer) => writer.WriteULong(value), reader => reader.ReadULong());
            Register<float>((value, writer) => writer.WriteFloat(value), reader => reader.ReadFloat());
            Register<double>((value, writer) => writer.WriteDouble(value), reader => reader.ReadDouble());
            Register<bool>((value, writer) => writer.WriteBool(value), reader => reader.ReadBool());
            Register<string>((value, writer) => writer.WriteString(value), reader => reader.ReadString());
            Register<byte[]>((value, writer) => writer.WriteBytes(value), reader => reader.ReadBytes());
        }

        public static void Register<T>(Action<T, PMR_BinaryWriter> writer, Func<PMR_BinaryReader, T> reader)
        {
            if (writer == null) throw new ArgumentNullException(nameof(writer));
            if (reader == null) throw new ArgumentNullException(nameof(reader));

            writers[typeof(T)] = (value, output) =>
            {
                if (value is T typedValue)
                    writer(typedValue, output);
            };
            readers[typeof(T)] = input => reader(input);
        }

        public static void RegisterArray<T>()
        {
            Register<T[]>(WriteArray, ReadArray<T>);
        }

        public static void RegisterEnum<T>(Func<T, int> toInt32, Func<int, T> fromInt32)
            where T : struct
        {
            if (toInt32 == null) throw new ArgumentNullException(nameof(toInt32));
            if (fromInt32 == null) throw new ArgumentNullException(nameof(fromInt32));
            Register<T>((value, writer) => writer.WriteInt(toInt32(value)),
                reader => fromInt32(reader.ReadInt()));
        }

        public static void Write(object value, PMR_BinaryWriter writer)
        {
            if (writer == null) throw new ArgumentNullException(nameof(writer));

            if (value == null)
            {
                writer.WriteByte(0);
                return;
            }

            writer.WriteByte(1);
            if (writers.TryGetValue(value.GetType(), out Action<object, PMR_BinaryWriter> registeredWriter))
            {
                registeredWriter(value, writer);
                return;
            }

            WriteFallback(value, writer);
        }

        public static object Read(Type type, PMR_BinaryReader reader)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));
            if (reader == null) throw new ArgumentNullException(nameof(reader));
            if (reader.ReadByte() == 0) return null;

            return readers.TryGetValue(type, out Func<PMR_BinaryReader, object> registeredReader)
                ? registeredReader(reader)
                : ReadFallback(type, reader);
        }

        public static T Read<T>(PMR_BinaryReader reader)
        {
            object value = Read(typeof(T), reader);
            return value is T typedValue ? typedValue : default;
        }

        public static bool IsSupported(Type type)
        {
            return type != null && writers.ContainsKey(type) && readers.ContainsKey(type);
        }

        public static bool IsSupported<T>()
        {
            return IsSupported(typeof(T));
        }

        private static void WriteArray<T>(T[] values, PMR_BinaryWriter writer)
        {
            writer.WriteUShort((ushort)values.Length);
            for (int i = 0; i < values.Length; i++)
                Write(values[i], writer);
        }

        private static T[] ReadArray<T>(PMR_BinaryReader reader)
        {
            int count = reader.ReadUShort();
            if (count == 0) return Array.Empty<T>();

            var values = new T[count];
            for (int i = 0; i < count; i++)
                values[i] = Read<T>(reader);
            return values;
        }

        private static void WriteFallback(object value, PMR_BinaryWriter writer)
        {
            writer.WriteByte(0);
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(value));
            if (bytes.Length > ushort.MaxValue)
                throw new InvalidOperationException("PMR network payload exceeds 65535 bytes.");
            writer.WriteUShort((ushort)bytes.Length);
            writer.WriteRaw(bytes);
        }

        private static object ReadFallback(Type type, PMR_BinaryReader reader)
        {
            byte marker = reader.ReadByte();
            if (marker != 0)
                throw new InvalidOperationException("Unknown PMR network payload marker.");

            int length = reader.ReadUShort();
            string json = Encoding.UTF8.GetString(reader.ReadRaw(length));
            return JsonUtility.FromJson(json, type);
        }
    }
}
