using System;

namespace Evaveo.MRKit.Net
{
    /// <summary>
    /// A clock every headset of a session reads the same, to start something « at the same moment » or to let a late
    /// headset catch up (a video started 12 s ago plays from 12 s). Base: each headset's UTC clock in milliseconds
    /// (<see cref="LocalMs"/>), already close between headsets synced to the network; the host sends its own with every
    /// snapshot and participants correct theirs by the measured offset (<see cref="HostClockEstimate"/>), so what is
    /// left is the network latency (a few ms on a local Wi-Fi). Read it through <c>XpContext.SharedNowMs</c>.
    /// A takeover host keeps the times already in the shared state: they stay close since both clocks are UTC.
    /// </summary>
    public static class SharedClock
    {
        /// <summary>This headset's UTC clock, in milliseconds.</summary>
        public static long LocalMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    /// <summary>
    /// Offset of the host's clock over ours, from samples <c>hostMs − ourMsAtReceipt</c>. A line always arrives late
    /// (network, a frame, or a whole pause: a headset taken off stops reading, the lines wait in the socket and are read
    /// all at once when it is put back on), so each sample is at most the true offset: the estimate is the largest
    /// sample of the last <see cref="WindowMs"/>. Samples age by our clock, not by count, so a burst of stale lines read
    /// after a pause cannot push the good ones out. Pure logic.
    /// </summary>
    public sealed class HostClockEstimate
    {
        /// <summary>How long a sample counts (ms of our clock).</summary>
        public const long WindowMs = 5 * 60 * 1000;

        const int k_Buckets = 30;
        const long k_BucketMs = WindowMs / k_Buckets;

        readonly long[] m_BucketId = new long[k_Buckets];
        readonly long[] m_Best = new long[k_Buckets];
        readonly bool[] m_Used = new bool[k_Buckets];
        long m_LastBucket;

        public bool HasSample { get; private set; }

        /// <summary>Host clock minus ours (ms); 0 without a sample.</summary>
        public long Offset { get; private set; }

        /// <param name="sample">Host clock minus ours when the line was read (ms).</param>
        /// <param name="localMs">Our clock when the line was read.</param>
        public void Add(long sample, long localMs)
        {
            var bucket = localMs / k_BucketMs;
            var i = (int)(((bucket % k_Buckets) + k_Buckets) % k_Buckets);
            if (!m_Used[i] || m_BucketId[i] != bucket)
            {
                m_Used[i] = true;
                m_BucketId[i] = bucket;
                m_Best[i] = sample;
            }
            else if (sample > m_Best[i])
                m_Best[i] = sample;
            m_LastBucket = bucket;
            HasSample = true;

            var best = long.MinValue;
            for (var b = 0; b < k_Buckets; b++)
                if (m_Used[b] && m_BucketId[b] > m_LastBucket - k_Buckets)
                    best = Math.Max(best, m_Best[b]);
            Offset = best;
        }

        /// <summary>Another host: its clock has another offset.</summary>
        public void Reset()
        {
            Array.Clear(m_Used, 0, k_Buckets);
            HasSample = false;
            Offset = 0;
        }
    }
}
