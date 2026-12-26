namespace tsonic.node_csharp;
#if TSONIC_MACOS
using PollCount = System.UInt32;
#else
using PollCount = System.UIntPtr;
#endif
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

// One subscription per pending operation. One poll thread and one interrupt
// pipe serve the program, including all child pipes and DNS timeouts.
internal sealed partial class DescriptorWait
{
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial int pipe(int* ends);
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial int pipe2(int* ends, int flags);
    [LibraryImport("libc", SetLastError = true)] private static partial int ioctl(int fd, nuint command);
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial nint read(int fd, byte* data, nuint size);
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial nint write(int fd, byte* data, nuint size);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Interest
    {
        internal int Fd;
        internal short Events, Returned;
    }
    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial int poll(Interest* fds, PollCount count, int timeout);

    internal static unsafe bool Poll(Span<Interest> entries, int timeout)
    {
        fixed (Interest* items = entries)
        {
            if (poll(items, (PollCount)entries.Length, timeout) >= 0) return true;
            int error = Marshal.GetLastPInvokeError();
            if (error == 4) return false;
            throw HostError.Failure(error, "poll");
        }
    }

    internal static bool Ready(int fd, short events)
    {
        Span<Interest> entry = stackalloc Interest[1];
        entry[0] = new() { Fd = fd, Events = events };
        while (!Poll(entry, 0)) { }
        return entry[0].Returned != 0;
    }

    [ThreadStatic] private static Waiter? program;
    private readonly Waiter owner;
    private bool interrupted;
    private Request? pending;

    internal DescriptorWait()
    {
        var loop = ProgramDispatch.Current;
        if (program == null || program.Loop != loop) program = new Waiter(loop);
        owner = program;
    }

    internal Task WaitAsync(int fd, short events, SafeHandle? handle) =>
        WaitAsync([new() { Fd = fd, Events = events }], -1, handle);

    internal Task WaitAsync(Interest[] entries, int timeout, SafeHandle? handle = null)
    {
        lock (owner)
        {
            if (interrupted) return Task.CompletedTask;
            if (pending != null) throw new InvalidOperationException("Descriptor wait already active");
            owner.End.ThrowIfCancellationRequested();
            if (owner.Failure is { } failure) throw failure;
            var request = new Request(this, entries, timeout);
            owner.Requests.Add(request);
            try
            {
                if (handle != null)
                {
                    bool retained = false;
                    handle.DangerousAddRef(ref retained);
                    request.Handle = handle;
                }
                pending = request;
                owner.Signal();
                return request.Done.Task;
            }
            catch
            {
                owner.Requests.Remove(request);
                pending = null;
                request.Handle?.DangerousRelease();
                throw;
            }
        }
    }

    internal void Wake()
    {
        lock (owner)
        {
            interrupted = true;
            if (pending != null) owner.Signal();
        }
    }

    private sealed class Request(DescriptorWait subscription, Interest[] entries, int timeout)
    {
        internal readonly DescriptorWait Subscription = subscription;
        internal readonly Interest[] Entries = entries;
        internal readonly long Deadline = timeout < 0 ? long.MaxValue : Environment.TickCount64 + timeout;
        internal readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal SafeHandle? Handle;

        internal void Complete(Exception? failure)
        {
            Subscription.pending = null;
            Handle?.DangerousRelease();
            if (failure != null) Done.TrySetException(failure);
            else if (Subscription.owner.End.IsCancellationRequested) Done.TrySetCanceled(Subscription.owner.End);
            else Done.TrySetResult();
        }
    }

    private sealed class Waiter
    {
        internal readonly SynchronizationContext Loop;
        internal readonly CancellationToken End;
        internal readonly List<Request> Requests = [];
        internal Exception? Failure;
        private readonly SafeFileHandle reader, writer;
        private readonly CancellationTokenRegistration stopping;
        private bool signalled;
        private Interest[] buffer = new Interest[16];

        internal unsafe Waiter(SynchronizationContext loop)
        {
            Loop = loop;
            End = ProgramDispatch.End(loop);
            End.ThrowIfCancellationRequested();
            int* ends = stackalloc int[2];
            bool mac = OperatingSystem.IsMacOS();
            if ((mac ? pipe(ends) : pipe2(ends, 0x80000)) != 0)
                throw HostError.Failure(Marshal.GetLastPInvokeError(), "pipe");
            reader = new(ends[0], true);
            writer = new(ends[1], true);
            try
            {
                const nuint closeOnExec = 0x20006601;
                if (mac && (ioctl(ends[0], closeOnExec) != 0 || ioctl(ends[1], closeOnExec) != 0))
                    throw HostError.Failure(Marshal.GetLastPInvokeError(), "ioctl");
                stopping = End.UnsafeRegister(static state =>
                {
                    var waiter = (Waiter)state!;
                    lock (waiter) if (!waiter.writer.IsClosed) waiter.Signal();
                }, this);
                new Thread(Run) { IsBackground = true, Name = "Tsonic descriptor readiness" }.Start();
            }
            catch
            {
                stopping.Dispose();
                writer.Dispose();
                reader.Dispose();
                throw;
            }
        }

        // Called under this waiter's lock, so at most one byte is in the pipe.
        internal void Signal()
        {
            if (signalled) return;
            Transfer(true);
            signalled = true;
        }

        private unsafe void Transfer(bool sending)
        {
            byte value = 1;
            while (true)
            {
                nint count = sending ? write((int)writer.DangerousGetHandle(), &value, 1)
                    : read((int)reader.DangerousGetHandle(), &value, 1);
                if (count == 1) return;
                int error = count < 0 ? Marshal.GetLastPInvokeError() : 5;
                if (error != 4) throw HostError.Failure(error, "descriptor wake");
            }
        }

        // An addition and its interrupt can share the byte that woke an
        // earlier snapshot. Recheck every subscription before sleeping.
        private (int, int, int) Prepare()
        {
            long now = Environment.TickCount64;
            long earliest = long.MaxValue;
            int count = Requests.Count, kept = 0;
            int size = 1;
            buffer[0] = new() { Fd = (int)reader.DangerousGetHandle(), Events = 1 };
            for (int i = 0; i < count; i++)
            {
                var request = Requests[i];
                if (request.Subscription.interrupted || request.Deadline <= now)
                {
                    request.Complete(null);
                    continue;
                }
                Requests[kept++] = request;
                int next = checked(size + request.Entries.Length);
                if (next > buffer.Length) Array.Resize(ref buffer, Math.Max(next, buffer.Length * 2));
                request.Entries.CopyTo(buffer, size);
                size = next;
                earliest = Math.Min(earliest, request.Deadline);
            }
            if (kept != count) Requests.RemoveRange(kept, count - kept);
            int timeout = earliest == long.MaxValue ? -1 : (int)Math.Clamp(earliest - Environment.TickCount64, 0, int.MaxValue);
            return (kept, size, timeout);
        }

        // Requests may only be appended by other threads while poll is running.
        // Only this thread retires a request and releases its descriptor.
        private void Publish(int count)
        {
            if (buffer[0].Returned != 0)
            {
                Transfer(false);
                signalled = false;
            }
            int offset = 1, kept = 0;
            long now = Environment.TickCount64;
            for (int i = 0; i < count; i++)
            {
                var request = Requests[i];
                bool done = request.Subscription.interrupted || now >= request.Deadline;
                foreach (ref var entry in request.Entries.AsSpan())
                {
                    entry.Returned = buffer[offset++].Returned;
                    done |= entry.Returned != 0;
                }
                if (done) request.Complete(null);
                else Requests[kept++] = request;
            }
            if (kept != count) Requests.RemoveRange(kept, count - kept);
        }

        private void Run()
        {
            Exception? failure = null;
            try
            {
                while (!End.IsCancellationRequested)
                {
                    int count, size, timeout;
                    lock (this)
                    {
                        (count, size, timeout) = Prepare();
                    }
                    if (Poll(buffer.AsSpan(0, size), timeout))
                        lock (this) Publish(count);
                }
            }
            catch (Exception error) { failure = error; }
            finally
            {
                stopping.Dispose();
                lock (this)
                {
                    Failure = failure;
                    foreach (var request in Requests) request.Complete(failure);
                    Requests.Clear();
                    writer.Dispose();
                    reader.Dispose();
                }
            }
        }
    }
}
