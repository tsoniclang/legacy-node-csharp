namespace tsonic.node_csharp;
using System;
using System.Threading.Tasks;

public static class timers_wait
{
    public sealed class IntervalHandle : IDisposable
    {
        private readonly timers_handles.NativeTimer timer;
        private ulong count;
        private TaskCompletionSource? waiter;
        private bool ended;

        internal IntervalHandle(uint delay, bool referenced)
        {
            timer = new timers_handles.NativeTimer(Tick, delay, true);
            timer.SetRef(referenced);
        }

        private void Tick()
        {
            if (waiter is { } current)
            {
                waiter = null;
                current.TrySetResult();
            }
            else count++;
        }

        internal Task Wait()
        {
            if (ended) return Task.FromCanceled(new System.Threading.CancellationToken(true));
            if (count > 0)
            {
                count--;
                return Task.CompletedTask;
            }
            return (waiter ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }

        internal void Clear() => timer.Cancel();

        // NativeTimer releases the delegate target on cancellation and loop shutdown.
        public void Dispose()
        {
            ended = true;
            waiter?.TrySetCanceled();
            waiter = null;
        }
    }

    private sealed class Completion : IDisposable
    {
        internal readonly TaskCompletionSource Source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal void Finish() => Source.TrySetResult();
        public void Dispose() => Source.TrySetCanceled();
    }

    public static Task timeoutWait(uint milliseconds, bool referenced)
    {
        var completed = new Completion();
        var timer = new timers_handles.NativeTimer(completed.Finish, milliseconds, false);
        timer.SetRef(referenced);
        return completed.Source.Task;
    }

    public static Task immediateWait(bool referenced) => timeoutWait(0, referenced);
    public static IntervalHandle startInterval(uint delay, bool referenced) => new(delay, referenced);
    public static Task intervalWait(IntervalHandle handle) => handle.Wait();
    public static void clearInterval(IntervalHandle handle) => handle.Clear();
}
