namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static unsafe partial class WorkerTransport
{
    internal const int Limit = 253;
    // Linux pads cmsghdr to an eight-byte boundary. Darwin uses four bytes.
    private const int ControlWords = 4 + Limit + 1;
    [StructLayout(LayoutKind.Sequential)]
    private struct Vector
    {
        internal nint Address;
        internal nuint Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LinuxMessage
    {
        internal nint Name;
        internal uint NameLength;
        internal nint Vector;
        internal nuint Count;
        internal nint Control;
        internal nuint ControlLength;
        internal int Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MacMessage
    {
        internal nint Name;
        internal uint NameLength;
        internal nint Vector;
        internal int Count;
        internal nint Control;
        internal uint ControlLength;
        internal int Flags;
    }

    [LibraryImport("libc", SetLastError = true)]
    private static partial int socketpair(int domain, int type, int protocol, int* fd);
    [LibraryImport("libc", SetLastError = true)]
    private static partial int ioctl(int fd, nuint request);
    [LibraryImport("libc")]
    private static partial int close(int fd);
    [LibraryImport("libc", SetLastError = true)]
    private static partial nint sendmsg(int fd, void* message, int flags);
    [LibraryImport("libc", SetLastError = true)]
    private static partial nint recvmsg(int fd, void* message, int flags);
    internal static int Number(SafeFileHandle handle) => checked((int)handle.DangerousGetHandle());
    private static SafeFileHandle Adopt(int fd)
    {
        var handle = new SafeFileHandle(Descriptors.Lift(fd), true);
        if (OperatingSystem.IsMacOS() && ioctl(Number(handle), 0x20006601) != 0)
        {
            int code = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw HostError.Failure(code, "ioctl");
        }

        return handle;
    }

    internal static (SafeFileHandle, SafeFileHandle) Pair()
    {
        bool mac = OperatingSystem.IsMacOS();
        int* raw = stackalloc int[2];
        if (socketpair(1, mac ? 1 : 1 | 0x800 | 0x80000, 0, raw) != 0)
            throw HostError.Failure(Marshal.GetLastPInvokeError(), "socketpair");
        SafeFileHandle? a = null, b = null;
        try
        {
            a = Adopt(raw[0]);
            b = Adopt(raw[1]);
            if (mac)
            {
                Descriptors.SetNonBlocking(a);
                Descriptors.SetNonBlocking(b);
            }

            return (a, b);
        }
        catch
        {
            if (a is null)
                close(raw[1]);
            a?.Dispose();
            b?.Dispose();
            throw;
        }
    }

    internal static nint Send(int fd, ReadOnlySpan<byte> bytes, List<SafeFileHandle> rights)
    {
        bool mac = OperatingSystem.IsMacOS();
        int width = mac ? 3 : 4;
        int* control = stackalloc int[ControlWords];
        int length = 0;
        if (rights.Count != 0)
        {
            if (rights.Count > Limit)
                throw Invalid("Too many ports");
            length = (width + rights.Count) * 4;
            control[0] = length;
            control[1] = mac ? 0xffff : 0;
            control[2] = 1;
            if (!mac)
                control[3] = 1;
            for (int i = 0; i < rights.Count; i++)
                control[width + i] = Number(rights[i]);
            control[width + rights.Count] = 0;
        }

        fixed (byte* data = bytes)
        {
            Vector vector = new()
            {
                Address = (nint)data,
                Length = (nuint)bytes.Length
            };
            nint pointer = length == 0 ? 0 : (nint)control;
            if (mac)
            {
                MacMessage message = new()
                {
                    Vector = (nint)(&vector),
                    Count = 1,
                    Control = pointer,
                    ControlLength = (uint)length
                };
                return sendmsg(fd, &message, 0x80000);
            }

            LinuxMessage linux = new()
            {
                Vector = (nint)(&vector),
                Count = 1,
                Control = pointer,
                ControlLength = (nuint)((length + 7) & ~7)
            };
            return sendmsg(fd, &linux, 0x4000);
        }
    }

    internal static IOException Invalid(string reason) => new("ERR_INVALID_TRANSFER_OBJECT: " + reason);
    private static void TakeRights(int* control, int length, int flags, List<SafeFileHandle>? target)
    {
        bool mac = OperatingSystem.IsMacOS();
        int width = mac ? 3 : 4;
        bool truncated = (flags & (mac ? 0x20 : 8)) != 0;
        if (length == 0 && !truncated)
            return;
        int n = 0;
        if (length >= width * 4 && control[width - 2] == (mac ? 0xffff : 1) && control[width - 1] == 1)
            n = Math.Min(length, control[0]) / 4 - width;
        int consumed = 0;
        try
        {
            if (truncated || target == null || n <= 0 || n > Limit || control[0] != (width + n) * 4)
                throw Invalid("Invalid descriptor group");
            while (consumed < n)
                target.Add(Adopt(control[width + consumed++]));
        }
        finally
        {
            while (consumed < n)
                close(control[width + consumed++]);
        }
    }

    internal static nint Receive(int fd, Span<byte> bytes, List<SafeFileHandle>? target)
    {
        int* control = stackalloc int[ControlWords];
        fixed (byte* data = bytes)
        {
            Vector vector = new()
            {
                Address = (nint)data,
                Length = (nuint)bytes.Length
            };
            nint count;
            if (OperatingSystem.IsMacOS())
            {
                MacMessage m = new()
                {
                    Vector = (nint)(&vector),
                    Count = 1,
                    Control = (nint)control,
                    ControlLength = ControlWords * 4
                };
                count = recvmsg(fd, &m, 0);
                if (count >= 0)
                    TakeRights(control, (int)m.ControlLength, m.Flags, target);
            }
            else
            {
                LinuxMessage m = new()
                {
                    Vector = (nint)(&vector),
                    Count = 1,
                    Control = (nint)control,
                    ControlLength = ControlWords * 4
                };
                count = recvmsg(fd, &m, 0x40000000);
                if (count >= 0)
                    TakeRights(control, (int)m.ControlLength, m.Flags, target);
            }

            return count;
        }
    }
}
