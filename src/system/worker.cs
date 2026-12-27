namespace tsonic.node_csharp;
using System;
using System.ComponentModel;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

internal static partial class WorkerIdentity
{
    [LibraryImport("libc", SetLastError = true)] private static partial int getsockopt(int fd, int level, int name, Span<int> value, ref uint length);
    [LibraryImport("libc", SetLastError = true)] private static partial int ioctl(int fd, nuint request);
    [LibraryImport("libc")] private static partial int getppid();
    [LibraryImport("libc")] private static partial int close(int fd);
    private static readonly object Gate = new();
    private static bool initialized;
    private static int channel = -1;
    private static int identity;
    private static CancellationTokenRegistration registration;

    private static int Peer(int descriptor)
    {
        if (OperatingSystem.IsLinux())
        {
            Span<int> cred = stackalloc int[3];
            uint length = 12;
            return getsockopt(descriptor, 1, 17, cred, ref length) == 0 && length == 12 ? cred[0] : -1;
        }
        if (OperatingSystem.IsMacOS())
        {
            Span<int> pid = stackalloc int[1];
            uint length = 4;
            return getsockopt(descriptor, 0, 2, pid, ref length) == 0 && length == 4 ? pid[0] : -1;
        }
        return -1;
    }

    private static int Number(string name) =>
        int.TryParse(ProcessEnvironment.Get(name), NumberStyles.None, CultureInfo.InvariantCulture, out int n)
            ? n : -1;

    private static bool Parent(int pid)
    {
        if (getppid() == pid) return true;
        // A live non-parent is an inherited channel. A dead peer means the worker must exit.
        try { using var process = Process.GetProcessById(pid); return false; }
        catch (ArgumentException) { Environment.Exit(1); return false; }
    }

    private static void Ensure()
    {
        lock (Gate)
        {
            if (initialized) return;
            initialized = true;
            int parent = Number("TSONIC_PARENT_PID"), fd = Number("TSONIC_PARENT_FD");
            if (parent <= 0 || fd < 3 || Peer(fd) != parent || !Parent(parent)) return;
            var loop = ProgramDispatch.Current;
            Process process;
            try { process = Process.GetProcessById(parent); }
            catch (ArgumentException) { Environment.Exit(1); return; }
            if (process.HasExited || getppid() != parent) { process.Dispose(); Environment.Exit(1); }
            if (ioctl(fd, OperatingSystem.IsMacOS() ? 0x20006601u : 0x5451u) < 0) { process.Dispose(); throw new Win32Exception(Marshal.GetLastPInvokeError()); }
            channel = fd;
            identity = Environment.ProcessId;
            ProcessEnvironment.Change("TSONIC_PARENT_PID", null);
            ProcessEnvironment.Change("TSONIC_PARENT_FD", null);
            registration = ProgramDispatch.End(loop).UnsafeRegister(static _ => Release(), null);
            _ = Monitor(process, ProgramDispatch.End(loop));
        }
    }

    private static async Task Monitor(Process process, CancellationToken ending)
    {
        try
        {
            await process.WaitForExitAsync(ending).ConfigureAwait(false);
            Environment.Exit(1);
        }
        catch (OperationCanceledException) when (ending.IsCancellationRequested) { }
        finally { process.Dispose(); }
    }

    private static void Release()
    {
        lock (Gate)
        {
            if (channel >= 0) close(channel);
            channel = -1;
        }
    }

    internal static int Identity() { Ensure(); return identity; }
    internal static int Take()
    {
        Ensure();
        lock (Gate)
        {
            int result = channel;
            channel = -1;
            registration.Unregister();
            return result;
        }
    }
}
