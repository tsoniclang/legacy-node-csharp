namespace tsonic.node_csharp;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Globalization;

public static partial class @process
{
    [StructLayout(LayoutKind.Sequential)] private struct TimeValue { internal long Seconds, Microseconds; }
    [StructLayout(LayoutKind.Sequential)] private struct Usage
    {
        internal TimeValue User, System;
        internal long MaxRss, Shared, Data, Stack, Minor, Major, Swap, Input, Output, Sent, Received, Signals, Voluntary, Involuntary;
    }
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial int getrusage(int who, Usage* usage);
    [StructLayout(LayoutKind.Sequential)] private struct Limit { internal ulong Current, Maximum; }
    [StructLayout(LayoutKind.Sequential)] private struct MachTime { internal int Seconds, Microseconds; }
    [StructLayout(LayoutKind.Sequential)] private struct ThreadInfo
    {
        internal MachTime User, System;
        internal int Cpu, Policy, RunState, Flags, Suspend, Sleep;
    }
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial int getrlimit(int resource, Limit* limit);
    [LibraryImport("/usr/lib/libSystem.B.dylib")] private static partial uint mach_thread_self();
    [LibraryImport("/usr/lib/libSystem.B.dylib")] private static unsafe partial int thread_info(uint thread, int flavor, ThreadInfo* info, uint* count);
    [LibraryImport("/usr/lib/libSystem.B.dylib")] private static partial int mach_port_deallocate(uint task, uint name);
    internal static readonly Lazy<uint> MachTask = new(() =>
    {
        nint library = NativeLibrary.Load("/usr/lib/libSystem.B.dylib");
        return unchecked((uint)Marshal.ReadInt32(NativeLibrary.GetExport(library, "mach_task_self_")));
    });
    private static unsafe long[] MacThreadCpu()
    {
        uint port = mach_thread_self();
        try
        {
            ThreadInfo info = default;
            uint count = (uint)(sizeof(ThreadInfo) / sizeof(int));
            if (thread_info(port, 3, &info, &count) != 0) throw new IOException("thread_info failed");
            return [(long)info.User.Seconds * 1000000 + info.User.Microseconds,
                (long)info.System.Seconds * 1000000 + info.System.Microseconds];
        }
        finally { mach_port_deallocate(MachTask.Value, port); }
    }
    private static unsafe Usage Resource(bool thread)
    {
        Usage usage = default;

        if (getrusage(thread ? 1 : 0, &usage) != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "process");
        return usage;
    }
    private static long Micros(TimeValue t) => checked(t.Seconds * 1000000 + t.Microseconds);
    static @process()
    {
        if (Stopwatch.Frequency != 1_000_000_000)
            throw new PlatformNotSupportedException("Process timing requires a nanosecond clock");
    }
    public static long monotonicTime() => Stopwatch.GetTimestamp();
    public static long[] cpuNumbers(bool thread)
    {
        if (thread && OperatingSystem.IsMacOS()) return MacThreadCpu();
        Usage u = Resource(thread);
        return [Micros(u.User), Micros(u.System)];
    }
    public static long[] resourceNumbers()
    {
        Usage u = Resource(false);
        return [Micros(u.User), Micros(u.System), u.MaxRss / (OperatingSystem.IsMacOS() ? 1024 : 1),
            u.Shared, u.Data, u.Stack, u.Minor, u.Major, u.Swap, u.Input, u.Output, u.Sent, u.Received,
            u.Signals, u.Voluntary, u.Involuntary];
    }
    private static class Metrics
    {
        internal static readonly Process Current = Process.GetCurrentProcess();
        internal static readonly double InitialAge =
            Math.Max(0, (DateTime.UtcNow - Current.StartTime.ToUniversalTime()).TotalSeconds);
        internal static readonly long Origin = Stopwatch.GetTimestamp();
    }
    public static double processAge() => Metrics.InitialAge + Stopwatch.GetElapsedTime(Metrics.Origin).TotalSeconds;

    public static long[] memoryNumbers()
    {
        long rss;
        lock (Metrics.Current)
        {
            Metrics.Current.Refresh();
            rss = Metrics.Current.WorkingSet64;
        }
        var info = GC.GetGCMemoryInfo();
        long allocated = GC.GetTotalMemory(false);
        return [rss, Math.Max(info.TotalCommittedBytes, allocated), allocated, 0, 0];
    }
    private static long? Cgroup(string name)
    {
        try
        {
            string text = File.ReadAllText("/sys/fs/cgroup/memory." + name).Trim();
            return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long value) ? value : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
    private static unsafe long Bound(bool available)
    {
        Limit limit = default;
        if (getrlimit(OperatingSystem.IsMacOS() ? 5 : 9, &limit) != 0)
            throw HostError.Failure(Marshal.GetLastPInvokeError(), "process");
        ulong infinity = OperatingSystem.IsMacOS() ? 0x7fffffffffffffffUL : ulong.MaxValue;
        long bound = limit.Current == infinity || limit.Current > long.MaxValue ? long.MaxValue : (long)limit.Current;
        if (available && bound != long.MaxValue) bound = Math.Max(0, bound - memoryNumbers()[0]);
        if (OperatingSystem.IsLinux() && Cgroup("max") is long max)
        {
            long used = available ? Cgroup("current") ?? 0 : 0;
            bound = Math.Min(bound, Math.Max(0, max - used));
        }
        return bound;
    }
    public static long memoryLimit() { long n = Bound(false); return n == long.MaxValue ? 0 : n; }
    public static long availableBytes() => Math.Min(Bound(true), os.freeMemory());
}
