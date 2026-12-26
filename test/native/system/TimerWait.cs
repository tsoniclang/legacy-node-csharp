namespace tsonic.node_csharp;
using System;
using System.Threading;

public sealed class TimerWait : SynchronizationContext, IServiceProvider
{
    private readonly CancellationTokenSource stop = new();
    private Action? post;
    private int active;
    public object GetService(Type type) => stop.Token;
    public override void Post(SendOrPostCallback call, object? state) => post = () => call(state);
    public override void OperationStarted() => active++;
    public override void OperationCompleted() => active--;

    public static void Main()
    {
        var loop = new TimerWait();
        SetSynchronizationContext(loop);
        var once = timers_wait.immediateWait(true);
        if (once.IsCompleted || loop.active != 0 || loop.post == null) throw new Exception();
        loop.post!();
        if (!once.IsCompletedSuccessfully || loop.active != 0) throw new Exception();
        var every = timers_wait.startInterval(0, false);
        loop.post!();
        if (!timers_wait.intervalWait(every).IsCompletedSuccessfully) throw new Exception();
        var next = timers_wait.intervalWait(every);
        timers_wait.clearInterval(every);
        if (!next.IsCanceled || loop.active != 0) throw new Exception();
        var pending = timers_wait.timeoutWait(120000, true);
        if (pending.IsCompleted || loop.active != 0) throw new Exception("timeout prolonged the loop");
        loop.stop.Cancel();
        if (!pending.IsCanceled || loop.active != 0) throw new Exception();
        loop.stop.Dispose();
    }
}
