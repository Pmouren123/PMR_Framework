using System;
using System.Collections.Generic;
using System.Text;

namespace PMR
{
    /// <summary>二进制写入器, 支持常见类型的序列化, 内部自动扩容</summary>
    public class PMR_BinaryWriter
    {
        private static readonly Stack<PMR_BinaryWriter> pool = new Stack<PMR_BinaryWriter>();

        /// <summary>从对象池获取 Writer(线程不安全, 仅限主线程使用)</summary>
        public static PMR_BinaryWriter Get()
        {
            if (pool.Count > 0)
            {
                var w = pool.Pop();
                w.Clear();
                return w;
            }
            return new PMR_BinaryWriter();
        }

        /// <summary>归还 Writer 到对象池</summary>
        public static void Return(PMR_BinaryWriter writer)
        {
            writer.Clear();
            pool.Push(writer);
        }

        private byte[] buffer;
        private int position;

        public int Length => position;
        public byte[] GetBuffer() => buffer;

        public PMR_BinaryWriter(int capacity = 256)
        {
            buffer = new byte[capacity];
        }

        /// <summary>获取写入的数据并截断为实际长度</summary>
        public byte[] ToArray()
        {
            var result = new byte[position];
            Array.Copy(buffer, 0, result, 0, position);
            return result;
        }

        /// <summary>重置写入位置(复用缓冲区)</summary>
        public PMR_BinaryWriter Clear()
        {
            position = 0;
            return this;
        }

        private void EnsureCapacity(int additional)
        {
            int need = position + additional;
            if (need <= buffer.Length) return;

            int newSize = buffer.Length * 2;
            while (newSize < need) newSize *= 2;
            Array.Resize(ref buffer, newSize);
        }

        public PMR_BinaryWriter WriteByte(byte v)    { EnsureCapacity(1); buffer[position++] = v; return this; }
        public PMR_BinaryWriter WriteBool(bool v)    { return WriteByte((byte)(v ? 1 : 0)); }
        public PMR_BinaryWriter WriteSByte(sbyte v)  { return WriteByte((byte)v); }

        public PMR_BinaryWriter WriteShort(short v)  { EnsureCapacity(2); buffer[position++] = (byte)(v >> 8); buffer[position++] = (byte)v; return this; }
        public PMR_BinaryWriter WriteUShort(ushort v){ EnsureCapacity(2); buffer[position++] = (byte)(v >> 8); buffer[position++] = (byte)v; return this; }

        public PMR_BinaryWriter WriteInt(int v)      { EnsureCapacity(4); buffer[position++] = (byte)(v >> 24); buffer[position++] = (byte)(v >> 16); buffer[position++] = (byte)(v >> 8); buffer[position++] = (byte)v; return this; }
        public PMR_BinaryWriter WriteUInt(uint v)    { EnsureCapacity(4); buffer[position++] = (byte)(v >> 24); buffer[position++] = (byte)(v >> 16); buffer[position++] = (byte)(v >> 8); buffer[position++] = (byte)v; return this; }

        public PMR_BinaryWriter WriteLong(long v)    { EnsureCapacity(8); WriteInt((int)(v >> 32)); WriteInt((int)v); return this; }
        public PMR_BinaryWriter WriteULong(ulong v)  { EnsureCapacity(8); WriteUInt((uint)(v >> 32)); WriteUInt((uint)v); return this; }

        public PMR_BinaryWriter WriteFloat(float v)
        {
            var bytes = BitConverter.GetBytes(v);
            if (!BitConverter.IsLittleEndian) Array.Reverse(bytes);
            EnsureCapacity(4); Buffer.BlockCopy(bytes, 0, buffer, position, 4); position += 4;
            return this;
        }

        public PMR_BinaryWriter WriteDouble(double v)
        {
            var bytes = BitConverter.GetBytes(v);
            if (!BitConverter.IsLittleEndian) Array.Reverse(bytes);
            EnsureCapacity(8); Buffer.BlockCopy(bytes, 0, buffer, position, 8); position += 8;
            return this;
        }

        /// <summary>写字符串(长度前缀 UTF-8)</summary>
        public PMR_BinaryWriter WriteString(string v)
        {
            if (v == null) { WriteUShort(0); return this; }
            var bytes = Encoding.UTF8.GetBytes(v);
            WriteUShort((ushort)bytes.Length);
            EnsureCapacity(bytes.Length);
            Buffer.BlockCopy(bytes, 0, buffer, position, bytes.Length);
            position += bytes.Length;
            return this;
        }

        /// <summary>写字节数组(长度前缀)</summary>
        public PMR_BinaryWriter WriteBytes(byte[] v)
        {
            if (v == null) { WriteUShort(0); return this; }
            WriteUShort((ushort)v.Length);
            EnsureCapacity(v.Length);
            Buffer.BlockCopy(v, 0, buffer, position, v.Length);
            position += v.Length;
            return this;
        }

        /// <summary>写原始字节(无长度前缀)</summary>
        public PMR_BinaryWriter WriteRaw(byte[] v)
        {
            if (v == null) return this;
            EnsureCapacity(v.Length);
            Buffer.BlockCopy(v, 0, buffer, position, v.Length);
            position += v.Length;
            return this;
        }
    }

    /// <summary>二进制读取器, 从字节数组反序列化常见类型</summary>
    public class PMR_BinaryReader
    {
        private readonly byte[] buffer;
        private int position;

        public int Position => position;
        public int Remaining => buffer.Length - position;
        public bool HasRemaining => position < buffer.Length;

        public PMR_BinaryReader(byte[] data, int offset = 0)
        {
            buffer = data;
            position = offset;
        }

        public PMR_BinaryReader Reset(int offset = 0)
        {
            position = offset;
            return this;
        }

        public byte ReadByte()   => buffer[position++];
        public bool ReadBool()   => ReadByte() != 0;
        public sbyte ReadSByte() => (sbyte)ReadByte();

        public short ReadShort()     { position += 2; return (short)((buffer[position - 2] << 8) | buffer[position - 1]); }
        public ushort ReadUShort()   { position += 2; return (ushort)((buffer[position - 2] << 8) | buffer[position - 1]); }

        public int ReadInt()
        {
            position += 4;
            return (buffer[position - 4] << 24) | (buffer[position - 3] << 16) |
                   (buffer[position - 2] << 8)  | buffer[position - 1];
        }

        public uint ReadUInt()
        {
            position += 4;
            return (uint)((buffer[position - 4] << 24) | (buffer[position - 3] << 16) |
                         (buffer[position - 2] << 8)  | buffer[position - 1]);
        }

        public long ReadLong()   { return ((long)ReadInt() << 32) | (uint)ReadInt(); }
        public ulong ReadULong() { return ((ulong)ReadUInt() << 32) | ReadUInt(); }

        public float ReadFloat()
        {
            if (!BitConverter.IsLittleEndian)
            {
                var temp = new byte[4]; Array.Copy(buffer, position, temp, 0, 4); Array.Reverse(temp);
                position += 4; return BitConverter.ToSingle(temp, 0);
            }
            position += 4; return BitConverter.ToSingle(buffer, position - 4);
        }

        public double ReadDouble()
        {
            if (!BitConverter.IsLittleEndian)
            {
                var temp = new byte[8]; Array.Copy(buffer, position, temp, 0, 8); Array.Reverse(temp);
                position += 8; return BitConverter.ToDouble(temp, 0);
            }
            position += 8; return BitConverter.ToDouble(buffer, position - 8);
        }

        public string ReadString()
        {
            int len = ReadUShort();
            if (len == 0) return "";
            position += len;
            return Encoding.UTF8.GetString(buffer, position - len, len);
        }

        public byte[] ReadBytes()
        {
            int len = ReadUShort();
            if (len == 0) return Array.Empty<byte>();
            position += len;
            var result = new byte[len];
            Buffer.BlockCopy(buffer, position - len, result, 0, len);
            return result;
        }

        public byte[] ReadRaw(int count)
        {
            position += count;
            var result = new byte[count];
            Buffer.BlockCopy(buffer, position - count, result, 0, count);
            return result;
        }
    }
}
