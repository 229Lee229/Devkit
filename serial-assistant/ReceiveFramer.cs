using System;
using System.Diagnostics;
using System.IO;

namespace SerialAssistant
{
    internal sealed class ReceiveFramer : IDisposable
    {
        // Leave room for labels and the log view's 100,000-character trim reserve in HEX mode.
        private const int FrameRetentionBytes = 165000;

        private readonly Action<DateTime, byte[], long> emitFrame;
        private readonly MemoryStream frame = new MemoryStream();
        private DateTime firstReceivedAt;
        private long lastReceivedTicks;
        private long omittedBytes;

        public ReceiveFramer(Action<DateTime, byte[], long> emitFrame)
        {
            if (emitFrame == null)
                throw new ArgumentNullException("emitFrame");

            this.emitFrame = emitFrame;
        }

        public void Add(DateTime receivedAt, long ticks, byte[] bytes, int gapMilliseconds)
        {
            if (bytes == null)
                throw new ArgumentNullException("bytes");
            if (bytes.Length == 0)
                return;

            FlushIfIdle(ticks, gapMilliseconds);
            if (frame.Length == 0)
                firstReceivedAt = receivedAt;

            lastReceivedTicks = ticks;
            int retained = Math.Min(bytes.Length, FrameRetentionBytes - (int)frame.Length);
            frame.Write(bytes, 0, retained);
            omittedBytes += bytes.Length - retained;
        }

        public void FlushIfIdle(long nowTicks, int gapMilliseconds)
        {
            if (gapMilliseconds < 1)
                throw new ArgumentOutOfRangeException("gapMilliseconds");

            long gapTicks = (Stopwatch.Frequency * gapMilliseconds + 999L) / 1000L;
            if (frame.Length != 0 && nowTicks - lastReceivedTicks >= gapTicks)
                Flush();
        }

        public void Flush()
        {
            if (frame.Length == 0)
                return;

            DateTime timestamp = firstReceivedAt;
            long omitted = omittedBytes;
            byte[] data = frame.ToArray();
            Clear();
            emitFrame(timestamp, data, omitted);
        }

        public void Clear()
        {
            frame.SetLength(0);
            omittedBytes = 0;
        }

        public void Dispose()
        {
            frame.Dispose();
        }
    }
}
