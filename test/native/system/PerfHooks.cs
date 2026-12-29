namespace tsonic.node_csharp;
using System;
using System.Threading;
using P = perf_hooks_samples;
using static performance_clock;
internal sealed class PerformanceLoop : SynchronizationContext, IServiceProvider, IDisposable
{
    private readonly CancellationTokenSource end = new();
    internal long Idle;
    internal Action? Ready;
    public override void Post(SendOrPostCallback call, object? state) => Ready = () => call(state);
    public object GetService(Type t) => t == typeof(CancellationToken) ? end.Token : t == typeof(Func<long>) ? (Func<long>)(() => Idle) : throw new InvalidOperationException();
    public void Dispose() { end.Cancel(); end.Dispose(); }
}
public static class PerfHooksProbe
{
    public static void Main()
    {
        using var first = new PerformanceLoop(); SynchronizationContext.SetSynchronizationContext(first);
        using var before = P.sampleUsage(); if (before.active() != 0 || before.idle() != 0) throw new Exception("first sample");
        first.Idle = 250000;
        using var next = P.sampleUsage();
        if (next.idle() != 0.25 || next.active() < 0) throw new Exception("idle units");
        using var second = new PerformanceLoop();
        var observer = nativeObserver();
        int calls = 0;
        nativeRegister(observer, () => calls++);
        nativeObserve(observer, ["mark"], true, false);
        SynchronizationContext.SetSynchronizationContext(second);
        try { nativeRecord("a", "mark", 1, 0, null); }
        finally { SynchronizationContext.SetSynchronizationContext(first); }
        if (second.Ready != null || first.Ready == null) throw new Exception("Wrong observer loop");
        first.Ready();
        if (calls != 1) throw new Exception("Expected one observer call");
        nativeEnd(observer);
        SynchronizationContext.SetSynchronizationContext(second);
        using var reset = P.sampleUsage(); if (reset.active() != 0 || reset.idle() != 0) throw new Exception("new program");
        var histogram = new P.NativeDelay(10); if (!double.IsNaN(histogram.mean()) || histogram.percentile(50) != 0) throw new Exception("empty histogram");
    }
}
