using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

internal sealed partial class DescriptorWait : IDisposable
{
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial int pipe(int* ends);
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial int pipe2(int* ends, int flags);
    [LibraryImport("libc", SetLastError = true)] private static partial int ioctl(int fd, nuint command);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Interest
    {
        internal int Fd;
        internal short Events, Returned;
    }
    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial int poll(Interest* fds, nuint count, int timeout);

    // Closing the write end wakes poll even if cancellation wins before entry.
    private readonly SafeFileHandle readEnd;
    private readonly SafeFileHandle writeEnd;

    internal unsafe DescriptorWait()
    {
        int* ends = stackalloc int[2];
        bool mac = OperatingSystem.IsMacOS();
        if ((mac ? pipe(ends) : pipe2(ends, 0x80000)) != 0)
            throw HostError.Failure(Marshal.GetLastPInvokeError(), "pipe");
        readEnd = new(ends[0], true);
        writeEnd = new(ends[1], true);
        const nuint CloseOnExec = 0x20006601;
        if (mac && (ioctl(ends[0], CloseOnExec) != 0 || ioctl(ends[1], CloseOnExec) != 0))
        {
            int code = Marshal.GetLastPInvokeError();
            Dispose();
            throw HostError.Failure(code, "ioctl");
        }
    }

    private static unsafe void Poll(Span<Interest> entries, int timeout)
    {
        fixed (Interest* items = entries)
            while (poll(items, (nuint)entries.Length, timeout) < 0)
            {
                int error = Marshal.GetLastPInvokeError();
                if (error != 4) throw HostError.Failure(error, "poll");
            }
    }

    internal static bool Ready(int fd, short events)
    {
        Span<Interest> entry = stackalloc Interest[1];
        entry[0] = new() { Fd = fd, Events = events };
        Poll(entry, 0);
        return entry[0].Returned != 0;
    }

    internal void Wait(int fd, short events)
    {
        Span<Interest> entries = stackalloc Interest[2];
        entries[0] = new() { Fd = fd, Events = events };
        Wait(entries, -1);
    }

    // The final slot belongs to the interrupt pipe.
    internal void Wait(Span<Interest> entries, int timeout)
    {
        entries[^1] = new() { Fd = (int)readEnd.DangerousGetHandle(), Events = 1 };
        Poll(entries, timeout);
        GC.KeepAlive(readEnd);
    }

    internal void Wake() => writeEnd.Dispose();
    public void Dispose()
    {
        Wake();
        readEnd.Dispose();
    }
}
