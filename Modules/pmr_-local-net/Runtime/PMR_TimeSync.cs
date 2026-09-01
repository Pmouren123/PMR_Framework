using System;
using System.Collections.Generic;

namespace PMR
{
    /// <summary>
    /// 网络时间同步: Host定时广播时间戳, Client用多采样中位数计算RTT偏移
    /// </summary>
    public static class PMR_TimeSync
    {
        private static long _offsetTicks;
        private static int _rttMs;
        private static readonly Queue<long> _samples = new Queue<long>();
        private const int MaxSamples = 10;

        /// <summary>当前网络时间(已校准)</summary>
        public static DateTime Now => DateTime.UtcNow.AddTicks(_offsetTicks);

        /// <summary>RTT (毫秒)</summary>
        public static int RTT => _rttMs;

        /// <summary>获取当前网络时间戳(毫秒)</summary>
        public static long GetTimestampMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        /// <summary>Client端收到Host时间戳后校准偏移</summary>
        public static long Calibrate(long sendTimeMs, long hostTimeMs)
        {
            long nowMs = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
            long rtt = nowMs - sendTimeMs;
            _rttMs = (int)rtt;

            long correctedHostTime = hostTimeMs + rtt / 2;
            long offset = correctedHostTime - nowMs;

            _samples.Enqueue(offset);
            if (_samples.Count > MaxSamples)
                _samples.Dequeue();

            // 排序取中位数
            long[] sorted = new long[_samples.Count];
            _samples.CopyTo(sorted, 0);
            Array.Sort(sorted);
            _offsetTicks = sorted[sorted.Length / 2] * TimeSpan.TicksPerMillisecond;

            return _offsetTicks;
        }
    }
}
