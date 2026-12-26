namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// kevent on Darwin arm64. Poll the queue with the program's descriptor waiter.
internal static partial class DarwinQueue
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Event
    {
        internal nuint Ident;
        internal short Filter;
        internal ushort Flags;
        internal uint Notes;
        internal nint Data, User;
    }

    [LibraryImport("libc", SetLastError = true)]
    private static partial int kqueue();
    [LibraryImport("libc", SetLastError = true)]
    private static partial int ioctl(int fd, nuint command);
    [LibraryImport("libc", SetLastError = true)]
    private unsafe static partial int kevent(SafeFileHandle queue, Event* change, int count, Event* result, int capacity, long* timeout);

    internal static SafeFileHandle Open()
    {
        int fd = kqueue();
        if (fd < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "kqueue");
        var queue = new SafeFileHandle((nint)fd, true);
        if (ioctl(fd, 0x20006601) == 0) return queue;
        int error = Marshal.GetLastPInvokeError();
        queue.Dispose();
        throw HostError.Failure(error, "ioctl");
    }

    internal static bool Register(SafeFileHandle queue, int key, bool process)
    {
        // EVFILT_PROC is one-shot. EVFILT_VNODE clears the accumulated
        // notes after a read and keeps watching the same open file.
        // Null timeout blocks for registration. A zero timespec polls without waiting.
        Event change = new()
        {
            Ident = (nuint)key, Filter = (short)(process ? -5 : -4),
            Flags = (ushort)(process ? 0x11 : 0x21), Notes = process ? 0x80000000u : 0x7fu
        };
        unsafe
        {
            while (kevent(queue, &change, 1, null, 0, null) < 0)
            {
                int error = Marshal.GetLastPInvokeError();
                if (process && error == 3) return false;
                if (error != 4) throw HostError.Failure(error, "kevent");
            }
        }
        return true;
    }

    internal static string? FileEvent(SafeFileHandle queue)
    {
        Event item;
        unsafe
        {
            long* zero = stackalloc long[2] { 0, 0 };
            int count;
            do { count = kevent(queue, null, 0, &item, 1, zero); }
            while (count < 0 && Marshal.GetLastPInvokeError() == 4);
            if (count < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "kevent");
            if (count == 0) return null;
        }
        if ((item.Flags & 0x4000) != 0) throw HostError.Failure((int)item.Data, "kevent");
        return (item.Notes & 0x61) != 0 ? "rename" : "change";
    }
}
