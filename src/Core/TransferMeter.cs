using System;
using System.Collections.Generic;

namespace OneClickUnpack
{
    internal sealed class TransferMeter
    {
        public const string Sampling = "正在估算本阶段速度和剩余时间…";
        private readonly Queue<(double Time, long Bytes)> samples = new Queue<(double, long)>();
        private long done, total;

        public void Report(long bytes, long size, double seconds)
        {
            if (bytes < done || total != size) samples.Clear();
            done = bytes;
            total = size;
            samples.Enqueue((seconds, bytes));
        }

        public string Describe(double seconds)
        {
            // Include idle time even when the engine stops sending samples.
            while (samples.Count > 1 && seconds - samples.Peek().Time > 3) samples.Dequeue();
            var first = samples.Peek();
            double elapsed = seconds - first.Time;
            if (elapsed < 0.4) return Sampling;
            double rate = (done - first.Bytes) / elapsed;
            if (rate <= 0)
                return done == 0 && elapsed < 2 ? Sampling : "0 MB/s  ·  本阶段剩余时间待估算";

            string speed = rate < 100000 ? "<0.1" : (rate / 1e6).ToString("F1");
            if (total <= 0) return speed + " MB/s  ·  本阶段大小未知";
            double remaining = Math.Ceiling((total - done) / rate);
            string time = remaining >= 86400 ? "1 天以上" : remaining >= 3600 ? $"{(int)remaining / 3600} 小时 {(int)remaining / 60 % 60} 分" :
                          remaining >= 60 ? $"{(int)remaining / 60} 分 {(int)remaining % 60} 秒" : $"{remaining} 秒";
            return $"{speed} MB/s  ·  本阶段预计还需 {time}";
        }
    }
}
