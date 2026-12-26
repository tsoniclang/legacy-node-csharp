namespace tsonic.node_csharp;
using System;
using System.Threading;

public static class timers_handles
{
    public sealed class NativeTimer
    {
        private readonly uint delay;
        private readonly bool repeat, retain;
        private readonly SynchronizationContext loop;
        private readonly Kept<Action> callback;
        private CancellationTokenRegistration shutdown;
        private Timer? timer;
        private long generation;
        private bool referenced;

        internal bool Cancelled { get; private set; }
        internal bool Closed => callback.Ended;
        internal bool HasRef => !Closed && referenced;
        internal void SetRef(bool value)
        {
            if (Closed || referenced == value) return;
            referenced = value;
            if (value) loop.OperationStarted();
            else loop.OperationCompleted();
        }

        internal NativeTimer(Action callback, uint delay, bool repeat, bool retain = false)
        {
            this.callback = new(callback);
            this.delay = delay;
            this.repeat = repeat;
            this.retain = retain;
            loop = ProgramDispatch.Current;
            try
            {
                SetRef(true);
                shutdown = ProgramDispatch.End(loop).UnsafeRegister(static state => ((NativeTimer)state!).Stop(), this);
                Refresh();
            }
            catch
            {
                Stop();
                throw;
            }
        }

        internal void Refresh()
        {
            if (Closed) return;
            timer?.Dispose();
            long token = ++generation;
            // The largest uint is the CLR sentinel for infinite delay.
            Schedule(token, delay);
        }

        private void Schedule(long token, uint remaining)
        {
            uint wait = Math.Min(remaining, uint.MaxValue - 1);
            if (wait == 0)
            {
                loop.Post(_ => Ready(token, 0), null);
                return;
            }
            timer = new Timer(_ => loop.Post(_ => Ready(token, remaining - wait), null),
                null, wait, uint.MaxValue);
        }

        private void Ready(long token, uint remaining)
        {
            if (generation != token || Closed) return;
            timer?.Dispose();
            timer = null;
            if (remaining != 0) { Schedule(token, remaining); return; }
            bool last = !repeat && !retain;
            if (last) Detach();
            try
            {
                callback.Call(static call => call(), last);
                if (repeat && generation == token) Refresh();
            }
            catch
            {
                Stop();
                throw;
            }
        }

        internal void Cancel()
        {
            if (Cancelled) return;
            Cancelled = true;
            if (retain && !Closed)
            {
                // WebSocket cancellation occurs under the state lock. Closing
                // the callback target re-enters that lock from Activity.drop.
                ++generation;
                loop.Post(static state => ((NativeTimer)state!).Stop(), this);
            }
            else Stop();
        }

        private void Detach()
        {
            ++generation;
            SetRef(false);
            timer?.Dispose();
            timer = null;
            shutdown.Unregister();
        }

        private void Stop()
        {
            Detach();
            callback.End();
        }
    }
}
