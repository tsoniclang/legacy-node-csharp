namespace tsonic.node_csharp;
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using StreamHandle = stream_native.NativeStream;

public static partial class @child_process_system
{
    [LibraryImport("libc", SetLastError = true)]
    private static partial int pidfd_open(int pid, uint flags);
    [LibraryImport("libc", SetLastError = true)]
    private static partial int pidfd_send_signal(int fd, int signal, nint info, uint flags);
    [LibraryImport("libc", SetLastError = true)]
    private static partial int kill(int pid, int signal);
    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial int waitpid(int pid, int* status, int flags);
    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial nint read(int fd, byte* data, nuint size);
    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial nint write(int fd, byte* data, nuint size);
    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial int poll(DescriptorWait.Interest* fds, nuint count, int timeout);
    public sealed class NativePlan
    {
        internal readonly string File;
        internal readonly List<string> Arguments;
        internal readonly string? Cwd;
        internal string[] Modes = ["pipe", "pipe", "pipe"];
        internal bool Detached;
        internal string[]? Environment;
        internal int Channel = -1;
        internal NativePlan(string file, ReadOnlySpan<string> args, string? cwd)
        {
            if (file.Length == 0 || file.Contains('\0') || cwd?.Contains('\0') == true)
                throw new ArgumentException("ERR_INVALID_ARG_VALUE: Invalid executable or directory");
            File = file;
            Cwd = cwd;
            Arguments = [file];
            foreach (string arg in args)
            {
                if (arg.Contains('\0'))
                    throw new ArgumentException("ERR_INVALID_ARG_VALUE: NUL in argument");
                Arguments.Add(arg);
            }
        }
    }

    public sealed class NativeChild
    {
        internal int Pid = -1, Signal;
        internal uint Limit;
        internal int? Status;
        internal string? Error;
        internal bool Killed;
        internal SafeFileHandle? Monitor;
        internal CancellationTokenRegistration Cleanup;
        internal readonly SafeFileHandle? [] Pipes = new SafeFileHandle? [3];
        internal byte[]? Scratch;
        internal readonly MemoryStream[] Output = [new(), new()];
        internal readonly HashSet<DescriptorWait> MonitorWaits = [];
        internal readonly HashSet<DescriptorWait>[] PipeWaits = [[], [], []];
    }

    public static NativePlan prepare(string file, ReadOnlySpan<string> args, string? cwd) => new(file, args, cwd);
    public static void configure(NativePlan p, string input, string output, string errors, bool detached)
    {
        p.Modes = [input, output, errors];
        p.Detached = detached;
    }

    public static void useEnvironment(NativePlan p, ReadOnlySpan<string> entries)
    {
        foreach (string s in entries)
            if (s.Contains('\0'))
                throw new ArgumentException("ERR_INVALID_ARG_VALUE: NUL in environment");
        p.Environment = entries.ToArray();
    }

    private static unsafe int Reap(int pid)
    {
        int raw = 0, result;
        do
        {
            result = waitpid(pid, &raw, 0);
        }
        while (result < 0 && Marshal.GetLastPInvokeError() == 4);
        if (result < 0)
            throw HostError.Failure(Marshal.GetLastPInvokeError(), "waitpid");
        int signal = raw & 127;
        return signal != 0 ? -signal : raw >> 8 & 255;
    }

    private static void Monitor(NativeChild c)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                c.Monitor = DarwinQueue.Open();
                if (DarwinQueue.Register(c.Monitor, c.Pid, true))
                    return;
                c.Monitor.Dispose();
                c.Monitor = null;
            }
            else
            {
                int fd = pidfd_open(c.Pid, 0);
                if (fd < 0)
                    throw HostError.Failure(Marshal.GetLastPInvokeError(), "pidfd_open");
                c.Monitor = new SafeFileHandle((nint)fd, true);
                return;
            }
        }
        catch
        {
            _ = kill(c.Pid, 9);
            _ = Reap(c.Pid);
            throw;
        }

        c.Status = Reap(c.Pid);
    }

    private static void ReleaseIfDone(NativeChild c)
    {
        if (c.Monitor is null && Array.TrueForAll(c.Pipes, static pipe => pipe is null))
            c.Cleanup.Unregister();
    }

    public static NativeChild startChild(NativePlan plan, string path, uint limit, int signal)
    {
        var end = ProgramDispatch.End(ProgramDispatch.Current);
        end.ThrowIfCancellationRequested();
        var c = new NativeChild
        {
            Limit = limit,
            Signal = signal
        };
        try
        {
            int code = ChildSpawn.Launch(plan, path, c.Pipes, out c.Pid);
            if (code != 0)
            {
                c.Error = HostError.Name(code);
                foreach (var p in c.Pipes)
                    p?.Dispose();
                Array.Clear(c.Pipes);
                return c;
            }

            Monitor(c);
            c.Cleanup = end.UnsafeRegister(static obj => Cleanup((NativeChild)obj!), c);
            ReleaseIfDone(c);
            return c;
        }
        catch
        {
            foreach (var p in c.Pipes)
                p?.Dispose();
            c.Monitor?.Dispose();
            throw;
        }
    }

    private static void Cleanup(NativeChild c)
    {
        var monitor = c.Monitor;
        c.Monitor = null;
        foreach (var wait in c.MonitorWaits)
            wait.Wake();
        foreach (var set in c.PipeWaits)
            foreach (var wait in set)
                wait.Wake();
        foreach (var fd in c.Pipes)
            fd?.Dispose();
        Array.Clear(c.Pipes);
        if (monitor is not null)
        {
            monitor.Dispose();
            int pid = c.Pid;
            _ = Task.Run(() =>
            {
                try
                {
                    _ = Reap(pid);
                }
                catch (IOException)
                {
                }
            });
        }
    }

    public static StreamHandle? childPipe(NativeChild c, int index)
    {
        var handle = c.Pipes[index];
        c.Pipes[index] = null;
        ReleaseIfDone(c);
        return handle is null ? null : stream_native.childPipe(handle);
    }

    public static void endUnread(StreamHandle stream) => stream_native.endChildUnread(stream);
    public static int? processId(NativeChild c) => c.Pid < 0 ? null : c.Pid;
    public static int? status(NativeChild c) => c.Status;
    public static string? problem(NativeChild c) => c.Error;
    public static bool killed(NativeChild c) => c.Killed;
    public static bool sendSignal(NativeChild c, int signal)
    {
        var monitor = c.Monitor;
        if (monitor is null)
            return false;
        int rc = OperatingSystem.IsMacOS() ? kill(c.Pid, signal) : pidfd_send_signal((int)monitor.DangerousGetHandle(), signal, 0, 0);
        if (rc < 0)
        {
            int code = Marshal.GetLastPInvokeError();
            if (code == 3)
                return false;
            throw HostError.Failure(code, "kill");
        }

        c.Killed = true;
        return true;
    }

    public static void expired(NativeChild c)
    {
        try { _ = sendSignal(c, c.Signal); }
        finally
        {
            // Public spawn streams have already moved out of these slots.
            for (int i = 0; i < c.Pipes.Length; i++)
            {
                foreach (var wait in c.PipeWaits[i]) wait.Wake();
                c.Pipes[i]?.Dispose();
                c.Pipes[i] = null;
            }
            ReleaseIfDone(c);
        }
    }

    private static async Task Wait(SafeFileHandle? fd, short events, HashSet<DescriptorWait> waits)
    {
        if (fd is null)
            return;
        var wait = new DescriptorWait();
        waits.Add(wait);
        try
        {
            await wait.WaitAsync((int)fd.DangerousGetHandle(), events, fd);
        }
        finally
        {
            waits.Remove(wait);
        }
    }

    public static Task childReady(NativeChild c) => Wait(c.Monitor, 1, c.MonitorWaits);
    public static void waitStatus(NativeChild c)
    {
        if (c.Monitor is null)
            return;
        c.Status = Reap(c.Pid);
        foreach (var wait in c.MonitorWaits)
            wait.Wake();
        c.Monitor.Dispose();
        c.Monitor = null;
        ReleaseIfDone(c);
    }

    public static void closeInput(NativeChild c)
    {
        foreach (var wait in c.PipeWaits[0])
            wait.Wake();
        c.Pipes[0]?.Dispose();
        c.Pipes[0] = null;
        ReleaseIfDone(c);
    }

    public static Task outputReady(NativeChild c, int index) => Wait(c.Pipes[index], 1, c.PipeWaits[index]);
    public static unsafe bool readOutput(NativeChild c, int index)
    {
        var handle = c.Pipes[index];
        if (handle is null)
            return true;
        var output = c.Output[index - 1];
        int room = checked((int)Math.Min(65536L, (long)c.Limit - output.Length + 1));
        byte[] block = c.Scratch ??= new byte[room];
        nint n;
        fixed (byte* p = block)
        {
            do
            {
                n = read((int)handle.DangerousGetHandle(), p, (nuint)room);
            }
            while (n < 0 && Marshal.GetLastPInvokeError() == 4);
        }

        if (n < 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error == (OperatingSystem.IsMacOS() ? 35 : 11))
                return false;
            throw HostError.Failure(error, "read");
        }

        int count = (int)n;
        int accepted = (int)Math.Min(count, (long)c.Limit - output.Length);
        output.Write(block, 0, accepted);
        if (accepted != count)
        {
            c.Error ??= "ENOBUFS";
            expired(c);
            return true;
        }

        if (n == 0)
        {
            foreach (var wait in c.PipeWaits[index])
                wait.Wake();
            handle.Dispose();
            c.Pipes[index] = null;
            ReleaseIfDone(c);
            return true;
        }

        return false;
    }

    public static byte[] collect(NativeChild c, int index)
    {
        var output = c.Output[index - 1];
        byte[] bytes = output.ToArray();
        output.SetLength(0);
        return bytes;
    }

    private static unsafe void Prepare(NativeChild c, DescriptorWait.Interest* fds, bool done)
    {
        var stdin = c.Pipes[0];
        if (stdin is not null && done)
            closeInput(c);
        for (int i = 0; i < 3; i++)
            fds[i] = new()
            {
                Fd = c.Pipes[i] is null ? -1 : (int)c.Pipes[i]!.DangerousGetHandle(),
                Events = (short)(i == 0 ? 4 : 1)
            };
        fds[3] = new()
        {
            Fd = c.Monitor is null ? -1 : (int)c.Monitor.DangerousGetHandle(),
            Events = 1
        };
    }

    private static unsafe void WriteInput(NativeChild c, int fd, ReadOnlySpan<byte> input, ref int offset)
    {
        nint count;
        fixed (byte* data = input)
            count = write(fd, data + offset, (nuint)(input.Length - offset));
        if (count > 0)
            offset += (int)count;
        else if (count < 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error == 32)
                closeInput(c);
            else if (error != 4 && error != (OperatingSystem.IsMacOS() ? 35 : 11))
                throw HostError.Failure(error, "write");
        }
    }

    public static unsafe void collectSync(NativeChild c, ReadOnlySpan<byte> input, uint timeout)
    {
        if (c.Pid < 0)
            return;
        long deadline = timeout == 0 ? 0 : Environment.TickCount64 + timeout;
        int offset = 0;
        DescriptorWait.Interest* fds = stackalloc DescriptorWait.Interest[4];
        try
        {
            while (c.Monitor is not null || c.Pipes[1] is not null || c.Pipes[2] is not null)
            {
                Prepare(c, fds, offset == input.Length);
                int delay = deadline == 0 ? -1 : (int)Math.Clamp(deadline - Environment.TickCount64, 0, int.MaxValue);
                if (delay == 0)
                {
                    deadline = 0;
                    expired(c);
                    continue;
                }

                if (poll(fds, 4, delay) < 0)
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error == 4)
                        continue;
                    throw HostError.Failure(error, "poll");
                }

                if (fds[0].Fd >= 0 && fds[0].Returned != 0)
                    WriteInput(c, fds[0].Fd, input, ref offset);
                for (int i = 1; i < 3; i++)
                    if (fds[i].Fd >= 0 && fds[i].Returned != 0)
                        _ = readOutput(c, i);
                if (fds[3].Fd >= 0 && fds[3].Returned != 0)
                {
                    waitStatus(c);
                    closeInput(c);
                }
            }
        }
        catch
        {
            try
            {
                _ = sendSignal(c, 9);
                waitStatus(c);
            }
            finally
            {
                Cleanup(c);
                c.Cleanup.Unregister();
            }

            throw;
        }
        finally
        {
            closeInput(c);
        }
    }
}
