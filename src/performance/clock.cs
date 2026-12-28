namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

public static class performance_clock
{
    internal sealed record Entry(string Name, string Kind, double Start, double Duration, string? Detail);

    public sealed class NativeEntries
    {
        internal readonly List<Entry> Items = [];
        internal Entry Get(uint index) => index < Items.Count ? Items[(int)index] :
            throw new ArgumentOutOfRangeException(null, $"ERR_OUT_OF_RANGE: no entry {index}");
    }

    private sealed class Timeline
    {
        internal readonly NativeEntries History = new();
        internal readonly List<NativeObserver> Active = [];
        internal readonly long Start = Stopwatch.GetTimestamp();
        internal readonly double Origin, Age;

        internal Timeline()
        {
            var now = DateTime.UtcNow;
            try
            {
                using var process = Process.GetCurrentProcess();
                Age = Math.Max(0, (now - process.StartTime.ToUniversalTime()).TotalMilliseconds);
            }
            catch (System.ComponentModel.Win32Exception) { }
            Origin = (now - DateTime.UnixEpoch).TotalMilliseconds - Age;
        }
    }

    [ThreadStatic] private static Timeline? timeline;
    private static Timeline Current => timeline ??= new();
    public static double nativeNow() => Current.Age + Stopwatch.GetElapsedTime(Current.Start).TotalMilliseconds;
    public static double nativeTimeOrigin() => Current.Origin;
    public static NativeEntries nativeTimeline() => Current.History;
    public static uint nativeCount(NativeEntries entries) => (uint)entries.Items.Count;
    public static string nativeName(NativeEntries entries, uint i) => entries.Get(i).Name;
    public static string nativeType(NativeEntries entries, uint i) => entries.Get(i).Kind;
    public static string? nativeDetail(NativeEntries entries, uint i) => entries.Get(i).Detail;
    public static double nativeStart(NativeEntries entries, uint i) => entries.Get(i).Start;
    public static double nativeDuration(NativeEntries entries, uint i) => entries.Get(i).Duration;
    public static void nativeClear(string kind, string? name) =>
        Current.History.Items.RemoveAll(e => e.Kind == kind && (name == null || e.Name == name));

    public static void nativeRecord(string name, string kind, double start, double duration, string? detail)
    {
        var entry = new Entry(name, kind, start, duration, detail);
        foreach (var observer in Current.Active)
            if (observer.Kinds.Contains(kind)) observer.Append(entry);
        Current.History.Items.Add(entry);
    }

    public sealed class NativeObserver
    {
        internal NativeEntries Pending = new();
        internal readonly HashSet<string> Kinds = [];
        internal bool? Single;
        internal (SynchronizationContext Loop, Kept<Action> Handler)? Registration;
        internal CancellationTokenRegistration Shutdown;
        private bool scheduled;

        internal void Append(Entry entry)
        {
            Pending.Items.Add(entry);
            if (scheduled || Registration is not { } registration) return;
            scheduled = true;
            registration.Loop.Post(_ =>
            {
                scheduled = false;
                if (Pending.Items.Count != 0) Registration?.Handler.Call(static call => call());
            }, null);
        }
    }

    public static NativeObserver nativeObserver() => new();
    public static void nativeRegister(NativeObserver observer, Action handler)
    {
        var loop = ProgramDispatch.Current;
        observer.Registration = (loop, new Kept<Action>(handler));
        observer.Shutdown = ProgramDispatch.End(loop).Register(() => nativeEnd(observer));
    }

    public static void nativeObserve(NativeObserver observer, ReadOnlySpan<string> types, bool single, bool buffered)
    {
        if (observer.Single is bool mode && mode != single)
            throw new ArgumentException("ERR_INVALID_ARG_VALUE: Cannot switch observation mode");
        if (observer.Single == null) Current.Active.Add(observer);
        observer.Single = single;
        if (!single) observer.Kinds.Clear();
        foreach (string kind in types)
        {
            if (kind is not ("mark" or "measure")) continue;
            observer.Kinds.Add(kind);
            if (single && buffered)
                foreach (var entry in Current.History.Items)
                    if (entry.Kind == kind) observer.Append(entry);
        }
    }

    public static NativeEntries nativeTake(NativeObserver observer)
    {
        var entries = observer.Pending;
        observer.Pending = new();
        return entries;
    }

    public static void nativeDisconnect(NativeObserver observer)
    {
        if (observer.Single != null) Current.Active.Remove(observer);
        observer.Single = null;
        observer.Kinds.Clear();
        observer.Pending.Items.Clear();
    }

    public static void nativeEnd(NativeObserver observer)
    {
        nativeDisconnect(observer);
        observer.Shutdown.Unregister();
        var handler = observer.Registration?.Handler;
        observer.Registration = null;
        handler?.End();
    }
}
