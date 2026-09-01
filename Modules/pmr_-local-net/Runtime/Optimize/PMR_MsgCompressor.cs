using System.IO;
using System.IO.Compression;

namespace PMR
{
    /// <summary>消息体压缩: >阈值字节时GZip压缩</summary>
    public static class PMR_MsgCompressor
    {
        private static int _threshold = 256;

        public static void SetThreshold(int threshold)
        {
            _threshold = threshold;
        }

        public static byte[] Compress(byte[] data)
        {
            if (data == null || data.Length <= _threshold) return data;

            using (var ms = new MemoryStream())
            {
                using (var gzip = new GZipStream(ms, CompressionMode.Compress))
                {
                    gzip.Write(data, 0, data.Length);
                }
                return ms.ToArray();
            }
        }

        public static byte[] Decompress(byte[] data)
        {
            if (data == null) return null;
            if (data.Length <= _threshold) return data;

            try
            {
                using (var input = new MemoryStream(data))
                using (var gzip = new GZipStream(input, CompressionMode.Decompress))
                using (var output = new MemoryStream())
                {
                    gzip.CopyTo(output);
                    return output.ToArray();
                }
            }
            catch
            {
                return data;
            }
        }
    }
}
