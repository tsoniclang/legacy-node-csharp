namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

public static class perf_hooks_samples
{
    [ThreadStatic]
    private static long? start;
    [ThreadStatic]
    private static WeakReference<SynchronizationContext>? owner;
    [ThreadStatic]
    private static long initialIdle;
    public static NativeUsage sampleUsage()
    {
        var loop = ProgramDispatch.Current;
        if (owner is null || !owner.TryGetTarget(out var prior) || !ReferenceEquals(prior, loop))
        {
            owner = new WeakReference<SynchronizationContext>(loop);
            start = null;
        }

        var idle = (Func<long>)((IServiceProvider)loop).GetService(typeof(Func<long>))!;
        long now = Stopwatch.GetTimestamp();
        long idleNow = idle();
        if (!start.HasValue)
        {
            start = now;
            initialIdle = idleNow;
            return new NativeUsage(0, 0);
        }

        double elapsed = (now - start.Value) * 1000.0 / Stopwatch.Frequency;
        double idleMilliseconds = (idleNow - initialIdle) / 1000000.0;
        return new NativeUsage(Math.Max(0, elapsed - idleMilliseconds), idleMilliseconds);
    }

    public sealed class NativeUsage : IDisposable
    {
        private readonly double busy, blocked;
        internal NativeUsage(double busy, double blocked)
        {
            this.busy = busy;
            this.blocked = blocked;
        }

        public double active() => busy;
        public double idle() => blocked;
        public void Dispose()
        {
        }
    }

    public sealed class NativeDelay
    {
        private readonly uint resolution;
        private timers_handles.NativeTimer? timer;
        private readonly List<ulong> counts = new();
        private ulong count, smallest = long.MaxValue, largest;
        private double average, squares;
        private long last;
        public NativeDelay(uint resolution) => this.resolution = resolution;
        private static long Now() => checked((long)((decimal)Stopwatch.GetTimestamp() * 1000000000 / Stopwatch.Frequency));
        private static int Bucket(ulong nanos)
        {
            int offset = 0;
            while (nanos >= 2048)
            {
                nanos >>= 1;
                offset += 1024;
            }

            return offset + (int)nanos;
        }

        private static ulong Upper(int index)
        {
            int shift = Math.Max(0, index / 1024 - 1);
            return ((ulong)(index - shift * 1024) << shift) | ((1UL << shift) - 1);
        }

        private void Tick()
        {
            long current = Now();
            if (last != 0)
                Record((ulong)(current - last));
            last = current;
        }

        private void Record(ulong nanos)
        {
            smallest = Math.Min(smallest, nanos);
            largest = Math.Max(largest, nanos);
            count++;
            double delta = nanos - average;
            average += delta / count;
            squares += delta * (nanos - average);
            int at = Bucket(nanos);
            while (counts.Count <= at)
                counts.Add(0);
            counts[at]++;
        }

        public bool enable()
        {
            if (timer is not null)
                return false;
            last = 0;
            timer = new timers_handles.NativeTimer(Tick, resolution, true);
            return true;
        }

        public bool disable()
        {
            if (timer is null)
                return false;
            timer.Cancel();
            timer = null;
            return true;
        }

        public void reset()
        {
            counts.Clear();
            count = 0;
            smallest = long.MaxValue;
            largest = 0;
            average = squares = 0;
        }

        public double min() => smallest;
        public double max() => largest;
        public double mean() => count == 0 ? double.NaN : average;
        public double stddev() => count == 0 ? double.NaN : Math.Sqrt(squares / count);
        public double percentile(double percentile)
        {
            if (count == 0)
                return 0;
            ulong target = (ulong)Math.Ceiling(count * percentile / 100);
            ulong total = 0;
            for (int i = 0; i < counts.Count; i++)
            {
                total += counts[i];
                if (total >= target && total != 0)
                    return Math.Min(largest, Upper(i));
            }

            return largest;
        }
    }
}
