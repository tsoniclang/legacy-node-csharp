namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

internal static partial class Descriptors
{
    [LibraryImport("libc", SetLastError = true)]
    private static partial int dup(int fd);
    [LibraryImport("libc")]
    private static partial int close(int fd);
    [LibraryImport("libc", SetLastError = true)]
    private static partial int ioctl(int fd, nuint command);
    [LibraryImport("System.Native", EntryPoint = "SystemNative_FcntlSetIsNonBlocking", SetLastError = true)]
    private static partial int NonBlocking(nint fd, int enabled);

    internal static void SetNonBlocking(SafeHandle handle)
    {
        if (NonBlocking(handle.DangerousGetHandle(), 1) != 0)
            throw HostError.Failure(Marshal.GetLastPInvokeError(), "set nonblocking");
    }

    // Takes ownership. Reserve any low duplicates until a descriptor above stderr exists.
    internal static int Lift(int fd)
    {
        if (fd >= 3)
            return fd;
        var keep = new List<int>();
        try
        {
            int current = fd;
            while (current < 3)
            {
                keep.Add(current);
                current = dup(current);
                if (current < 0)
                    throw HostError.Failure(Marshal.GetLastPInvokeError(), "dup");
            }

            if (ioctl(current, OperatingSystem.IsMacOS() ? 0x20006601u : 0x5451u) != 0)
            {
                int code = Marshal.GetLastPInvokeError();
                close(current);
                throw HostError.Failure(code, "ioctl");
            }

            return current;
        }
        finally
        {
            foreach (int item in keep)
                close(item);
        }
    }

    internal static int Duplicate(int original)
    {
        int fd = dup(original);
        if (fd < 0)
            throw HostError.Failure(Marshal.GetLastPInvokeError(), "dup");
        if (fd < 3)
            return Lift(fd);
        if (ioctl(fd, OperatingSystem.IsMacOS() ? 0x20006601u : 0x5451u) == 0)
            return fd;
        int error = Marshal.GetLastPInvokeError();
        close(fd);
        throw HostError.Failure(error, "ioctl");
    }
}
