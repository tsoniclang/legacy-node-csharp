using System;
using System.Threading;

public static class timers_handles
{
    public sealed class NativeTimer
    {
        private readonly uint delay;
        private readonly bool repeat;
        private readonly SynchronizationContext loop;
        private Action? callback;
        private Action? retained;
        private CancellationTokenRegistration shutdown;
        private Timer? timer;
        private long generation;
        private bool running;
        private bool referenced;

        internal bool Cancelled { get; private set; }
        internal bool Closed => callback is null;
        internal bool HasRef => !Closed && referenced;
        internal void SetRef(bool value)
        {
            if (Closed || referenced == value) return;
            referenced = value;
            if (value) loop.OperationStarted();
            else loop.OperationCompleted();
        }

        internal NativeTimer(Action callback, uint delay, bool repeat)
        {
            this.callback = callback;
            this.delay = delay;
            this.repeat = repeat;
            loop = ProgramDispatch.Current;
            retained = callback;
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
            if (generation != token || callback is not { } call) return;
            timer?.Dispose();
            timer = null;
            if (remaining != 0) { Schedule(token, remaining); return; }
            running = true;
            if (!repeat) Stop();
            try
            {
                call();
                if (repeat && generation == token) Refresh();
            }
            catch
            {
                Stop();
                throw;
            }
            finally
            {
                running = false;
                if (Closed) Release();
            }
        }

        internal void Cancel()
        {
            Cancelled = true;
            Stop();
        }

        private void Stop()
        {
            ++generation;
            SetRef(false);
            callback = null;
            timer?.Dispose();
            timer = null;
            shutdown.Unregister();
            if (!running) Release();
        }

        private void Release()
        {
            var end = retained;
            retained = null;
            if (end != null) ProgramDispatch.Release(end);
        }
    }
}
