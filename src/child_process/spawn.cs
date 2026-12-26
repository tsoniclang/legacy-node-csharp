namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static unsafe partial class ChildSpawn
{
    [LibraryImport("libc", SetLastError = true)]
    private static partial int pipe(int* fd);
    [LibraryImport("libc", SetLastError = true)]
    private static partial int pipe2(int* fd, int flags);
    [LibraryImport("System.Native", EntryPoint = "SystemNative_FcntlSetIsNonBlocking", SetLastError = true)]
    private static partial int NonBlocking(nint fd, int enabled);
    [LibraryImport("libc", SetLastError = true)]
    private static partial int fcntl(int fd, int command);
    [LibraryImport("libc")]
    private static partial int close(int fd);
    [LibraryImport("libc", SetLastError = true)]
    private static partial int ioctl(int fd, nuint command);
    [LibraryImport("libc")]
    private static partial int posix_spawn_file_actions_init(void* p);
    [LibraryImport("libc")]
    private static partial int posix_spawn_file_actions_destroy(void* p);
    [LibraryImport("libc")]
    private static partial int posix_spawnattr_init(void* p);
    [LibraryImport("libc")]
    private static partial int posix_spawnattr_destroy(void* p);
    [LibraryImport("libc")]
    private static partial int posix_spawnattr_setflags(void* p, short flags);
    [LibraryImport("libc")]
    private static partial int posix_spawnattr_setsigmask(void* p, void* set);
    [LibraryImport("libc")]
    private static partial int posix_spawnattr_setsigdefault(void* p, void* set);
    [LibraryImport("libc")]
    private static partial int sigfillset(void* set);
    [LibraryImport("libc")]
    private static partial int sigemptyset(void* set);
    [LibraryImport("libc")]
    private static partial int posix_spawn_file_actions_adddup2(void* p, int source, int target);
    [LibraryImport("libc")]
    private static partial int posix_spawn_file_actions_addinherit_np(void* p, int source);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int posix_spawn_file_actions_addchdir_np(void* p, string path);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int posix_spawn_file_actions_addopen(void* p, int fd, string path, int flags, uint mode);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int posix_spawn(int* pid, string path, void* actions, void* attrs, nint* args, nint* env);
    private static void Check(int code)
    {
        if (code != 0)
            throw HostError.Failure(code, "spawn");
    }

    internal static (SafeFileHandle Read, SafeFileHandle Write) Pipe()
    {
        int* fds = stackalloc int[2];
        bool mac = OperatingSystem.IsMacOS();
        if ((mac ? pipe(fds) : pipe2(fds, 0x80000)) != 0)
            throw HostError.Failure(Marshal.GetLastPInvokeError(), "pipe");
        int a = -1, b = -1;
        try
        {
            int first = fds[0];
            fds[0] = -1;
            a = Descriptors.Lift(first);
            int second = fds[1];
            fds[1] = -1;
            b = Descriptors.Lift(second);
            if (mac && (ioctl(a, 0x20006601) != 0 || ioctl(b, 0x20006601) != 0))
                throw HostError.Failure(Marshal.GetLastPInvokeError(), "ioctl");
            var result = (new SafeFileHandle((nint)a, true), new SafeFileHandle((nint)b, true));
            a = b = -1;
            return result;
        }
        finally
        {
            if (a >= 0)
                close(a);
            if (b >= 0)
                close(b);
            if (fds[0] >= 0)
                close(fds[0]);
            if (fds[1] >= 0)
                close(fds[1]);
        }
    }

    private sealed class Strings : IDisposable
    {
        private readonly List<nint> memory = [];
        internal readonly nint[] Pointers;
        internal Strings(IEnumerable<string> values)
        {
            try
            {
                foreach (string text in values)
                {
                    if (text.Contains('\0'))
                        throw new ArgumentException("ERR_INVALID_ARG_VALUE: NUL in process argument");
                    memory.Add(Marshal.StringToCoTaskMemUTF8(text));
                }

                Pointers = new nint[memory.Count + 1];
                memory.CopyTo(Pointers);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            foreach (nint p in memory)
                Marshal.FreeCoTaskMem(p);
            memory.Clear();
        }
    }

    private static void Attach(child_process_system.NativePlan plan, ulong* actions, List<SafeFileHandle> ends, SafeFileHandle? [] parents)
    {
        bool mac = OperatingSystem.IsMacOS();
        for (int i = 0; i < 3; i++)
        {
            if (plan.Modes[i] == "inherit")
            {
                if (mac && (fcntl(i, 1) >= 0 || Marshal.GetLastPInvokeError() != 9))
                    Check(posix_spawn_file_actions_addinherit_np(actions, i));
                continue;
            }

            if (plan.Modes[i] == "ignore")
            {
                Check(posix_spawn_file_actions_addopen(actions, i, "/dev/null", 2, 0));
                continue;
            }

            var(read, write) = Pipe();
            ends.Add(read);
            ends.Add(write);
            var child = i == 0 ? read : write;
            parents[i] = i == 0 ? write : read;
            if (NonBlocking(parents[i]!.DangerousGetHandle(), 1) != 0)
                throw HostError.Failure(Marshal.GetLastPInvokeError(), "set nonblocking");
            Check(posix_spawn_file_actions_adddup2(actions, checked((int)child.DangerousGetHandle()), i));
        }
    }

    private static int Search(child_process_system.NativePlan plan, string path, ulong* actions, ulong* attrs, out int pid)
    {
        int id = -1;
        if (path.Contains('\0'))
            throw new ArgumentException("ERR_INVALID_ARG_VALUE: NUL in search path");
        using var args = new Strings(plan.Arguments);
        using var environment = new Strings(plan.Environment is null ? ProcessEnvironment.Snapshot().Select(static pair => pair.Key + "=" + pair.Value) : plan.Environment);
        fixed (nint* argv = args.Pointers, env = environment.Pointers)
        {
            bool denied = false, notDirectory = false;
            foreach (string folder in plan.File.Contains('/') ? new[]
            {
                ""
            }

            : path.Split(':'))
            {
                string candidate = folder.Length == 0 ? plan.File : folder + "/" + plan.File;
                int code = posix_spawn(&id, candidate, actions, attrs, argv, env);
                if (code == 0)
                {
                    pid = id;
                    return 0;
                }

                if (code == 13)
                    denied = true;
                else if (code == 20)
                    notDirectory = true;
                else if (code != 2)
                {
                    pid = -1;
                    return code;
                }
            }

            pid = -1;
            return denied ? 13 : notDirectory &&
                (plan.File.Contains('/') || plan.Cwd is not null && !System.IO.Directory.Exists(plan.Cwd)) ? 20 : 2;
        }
    }

    // Aligned storage for the largest supported POSIX file-actions, attributes
    // and signal sets. Darwin initializes a pointer in each opaque slot.
    internal static int Launch(@child_process_system.NativePlan plan, string path, SafeFileHandle? [] parents, out int pid)
    {
        bool mac = OperatingSystem.IsMacOS();
        ulong* actions = stackalloc ulong[10];
        ulong* attrs = stackalloc ulong[42];
        ulong* empty = stackalloc ulong[16];
        ulong* defaults = stackalloc ulong[16];
        *actions = 0;
        *attrs = 0;
        Check(posix_spawn_file_actions_init(actions));
        try
        {
            Check(posix_spawnattr_init(attrs));
            try
            {
                if (mac)
                {
                    *empty = 0;
                    *defaults = uint.MaxValue;
                }
                else
                {
                    Check(sigemptyset(empty));
                    Check(sigfillset(defaults));
                }

                Check(posix_spawnattr_setsigmask(attrs, empty));
                Check(posix_spawnattr_setsigdefault(attrs, defaults));
                Check(posix_spawnattr_setflags(attrs, (short)(mac ? 0x400c | (plan.Detached ? 0x400 : 0) : 0x0c | (plan.Detached ? 0x80 : 0))));
                if (plan.Cwd is not null)
                    Check(posix_spawn_file_actions_addchdir_np(actions, plan.Cwd));
                if (plan.Channel >= 0)
                    Check(mac ? posix_spawn_file_actions_addinherit_np(actions, plan.Channel) : posix_spawn_file_actions_adddup2(actions, plan.Channel, plan.Channel));
                var ends = new List<SafeFileHandle>();
                try
                {
                    Attach(plan, actions, ends, parents);
                    return Search(plan, path, actions, attrs, out pid);
                }
                finally
                {
                    foreach (var fd in ends)
                        if (Array.IndexOf(parents, fd) < 0)
                            fd.Dispose();
                }
            }
            finally
            {
                _ = posix_spawnattr_destroy(attrs);
            }
        }
        finally
        {
            _ = posix_spawn_file_actions_destroy(actions);
        }
    }
}
