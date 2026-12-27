namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

internal static partial class WorkerTransport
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
    private static partial int socketpair(int domain, int type, int protocol, Span<int> fd);
    [LibraryImport("libc", SetLastError = true)]
    private static partial int ioctl(int fd, nuint request);
    [LibraryImport("libc")]
    private static partial int close(int fd);
    [LibraryImport("libc", SetLastError = true)]
    private static partial nint sendmsg(int fd, in LinuxMessage message, int flags);
    [LibraryImport("libc", SetLastError = true)]
    private static partial nint sendmsg(int fd, in MacMessage message, int flags);
    [LibraryImport("libc", SetLastError = true)]
    private static partial nint recvmsg(int fd, ref LinuxMessage message, int flags);
    [LibraryImport("libc", SetLastError = true)]
    private static partial nint recvmsg(int fd, ref MacMessage message, int flags);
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
        Span<int> raw = stackalloc int[2];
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
        if (rights.Count > Limit) throw Invalid("Too many ports");
        if (!OperatingSystem.IsMacOS() || rights.Count == 0) return SendGroup(fd, bytes, rights, -1);

        // Darwin can collect a socket whose only remaining references are in flight.
        var (reader, writer) = ChildSpawn.Pipe();
        int error = 0;
        try
        {
            var kept = rights.ToArray();
            nint result = SendGroup(fd, bytes, rights, Number(writer));
            if (result < 0) error = Marshal.GetLastPInvokeError();
            if (result <= 0) return result;
            rights.Clear();
            _ = WorkerReceipt.Hold(reader, kept);
            reader = null;
            return result;
        }
        finally
        {
            writer.Dispose();
            reader?.Dispose();
            if (error != 0) Marshal.SetLastPInvokeError(error);
        }
    }

    private static nint SendGroup(int fd, ReadOnlySpan<byte> bytes, List<SafeFileHandle> rights, int receipt)
    {
        bool mac = OperatingSystem.IsMacOS();
        int width = mac ? 3 : 4;
        unsafe
        {
            int* control = stackalloc int[ControlWords];
            int length = 0;
            if (rights.Count != 0)
            {
                int words = width + rights.Count + (receipt >= 0 ? 1 : 0);
                length = words * 4;
                control[0] = length;
                control[1] = mac ? 0xffff : 0;
                control[2] = 1;
                if (!mac)
                    control[3] = 1;
                for (int i = 0; i < rights.Count; i++)
                    control[width + i] = Number(rights[i]);
                if (receipt >= 0) control[words - 1] = receipt;
                control[words] = 0;
            }

            // The message vector borrows the pinned payload during the system call.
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
                    return sendmsg(fd, in message, 0x80000);
                }

                LinuxMessage linux = new()
                {
                    Vector = (nint)(&vector),
                    Count = 1,
                    Control = pointer,
                    ControlLength = (nuint)((length + 7) & ~7)
                };
                return sendmsg(fd, in linux, 0x4000);
            }
        }
    }

    internal static IOException Invalid(string reason) => new("ERR_INVALID_TRANSFER_OBJECT: " + reason);
    private unsafe static void TakeRights(int* control, int length, int flags, List<SafeFileHandle>? target)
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
            int receipts = mac ? 1 : 0;
            if (truncated || target == null || n <= receipts || n > Limit + receipts || control[0] != (width + n) * 4)
                throw Invalid("Invalid descriptor group");
            if (mac) close(control[width + --n]);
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
        unsafe
        {
            int* control = stackalloc int[ControlWords];
            // The message vector borrows the pinned payload during the system call.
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
                    count = recvmsg(fd, ref m, 0);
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
                    count = recvmsg(fd, ref m, 0x40000000);
                    if (count >= 0)
                        TakeRights(control, (int)m.ControlLength, m.Flags, target);
                }

                return count;
            }
        }
    }
}

// The receipt owns references only. It never performs I/O on a transferred port.
// The receiver closes the last descriptor on arrival. Dropping the message
// produces the same EOF, even if the receiving process exits.
internal sealed class WorkerReceipt(SafeFileHandle reader, SafeFileHandle[] ports) : IDisposable
{
    private int closed;

    internal static async Task Hold(SafeFileHandle reader, SafeFileHandle[] ports)
    {
        using var lease = new WorkerReceipt(reader, ports);
        var end = ProgramDispatch.End(ProgramDispatch.Current);
        using var shutdown = end.UnsafeRegister(static value => ((WorkerReceipt)value!).Dispose(), lease);
        try
        {
            var wait = new DescriptorWait();
            await wait.WaitAsync(WorkerTransport.Number(reader), 1, reader);
        }
        catch (OperationCanceledException) when (end.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        reader.Dispose();
        foreach (var port in ports) port.Dispose();
    }
}
