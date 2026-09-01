using System.Buffers;

namespace PMR
{
    /// <summary>ArrayPool&lt;byte&gt;封装, 复用缓冲区减少GC</summary>
    public static class PMR_BytePool
    {
        private static readonly ArrayPool<byte> _pool = ArrayPool<byte>.Shared;

        public static byte[] Rent(int minSize)
        {
            return _pool.Rent(minSize);
        }

        public static void Return(byte[] buffer)
        {
            if (buffer != null)
                _pool.Return(buffer);
        }
    }
}
