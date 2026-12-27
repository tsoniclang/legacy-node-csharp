namespace tsonic.node_csharp;
using System;
using System.Threading.Tasks;

public static class events_wake
{
    public sealed class NativeSignal
    {
        internal bool Ready;
        internal TaskCompletionSource? Pending;
    }
    public static NativeSignal nativeSignal() => new();
    public static Task nativeWait(NativeSignal signal)
    {
        if (signal.Ready)
        {
            signal.Ready = false;
            return Task.CompletedTask;
        }
        signal.Pending ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return signal.Pending.Task;
    }
    public static void nativeWake(NativeSignal signal)
    {
        TaskCompletionSource? pending = signal.Pending;
        signal.Pending = null;
        if (pending is null) signal.Ready = true;
        else pending.TrySetResult();
    }
}
