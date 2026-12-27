namespace tsonic.node_csharp;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

public static partial class @process
{
    [LibraryImport("libc")] private static partial int getppid();
    [LibraryImport("libc")] private static partial uint getuid();
    [LibraryImport("libc")] private static partial uint geteuid();
    [LibraryImport("libc")] private static partial uint getgid();
    [LibraryImport("libc")] private static partial uint getegid();
    [LibraryImport("libc", SetLastError = true)] private static partial int kill(int pid, int signal);
    [LibraryImport("libc")] private static partial uint umask(uint mask);
    [LibraryImport("libc")] private static partial void abort();
    private static readonly object MaskLock = new();
    [ThreadStatic] private static int? status;

    public static string[] programArguments()
    {
        var args = Environment.GetCommandLineArgs();
        if (WorkerIdentity.HasManagedEntry(args)) return args[2..];
        return [Environment.ProcessPath ?? args[0], .. args];
    }
    public static int? programStatus() => status;
    internal static int EndingStatus => onFirstThread() ? Environment.ExitCode : status ?? 0;
    public static void setProgramStatus(int? code)
    {
        status = code;
        if (onFirstThread()) Environment.ExitCode = code ?? 0;
    }
    public static int processNumber() => Environment.ProcessId;
    public static int parentNumber() => getppid();
    public static uint userNumber(bool effective) => effective ? geteuid() : getuid();
    public static uint groupNumber(bool effective) => effective ? getegid() : getgid();
    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int chdir(string path);
    public static void changeDirectory(string path)
    {
        if (path.Contains('\0')) throw new ArgumentException("ERR_INVALID_ARG_VALUE: NUL in path");
        if (chdir(path) != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "chdir");
    }
    public static string executablePath()
    {
        var args = Environment.GetCommandLineArgs();
        if (WorkerIdentity.HasManagedEntry(args)) return args[2];
        return Environment.ProcessPath ?? throw new InvalidOperationException("Process path is unavailable");
    }
    public static string[] environmentNames() => ProcessEnvironment.Names();
    public static void setVariable(string name, string value) => ProcessEnvironment.Change(name, value);
    public static void unsetVariable(string name) => ProcessEnvironment.Change(name, null);
    public static uint writeMask(uint mask) { lock (MaskLock) return umask(mask); }
    public static uint readMask()
    {
        if (OperatingSystem.IsLinux())
        {
            foreach (string line in System.IO.File.ReadLines("/proc/self/status"))
                if (line.StartsWith("Umask:", StringComparison.Ordinal)) return Convert.ToUInt32(line[6..].Trim(), 8);
            throw HostError.Failure(5, "umask");
        }
        lock (MaskLock)
        {
            uint old = umask(0);
            umask(old);
            return old;
        }
    }
    public static bool signalProcess(int pid, int number)
    {
        if (kill(pid, number) == 0) return true;
        throw HostError.Failure(Marshal.GetLastPInvokeError(), "process");
    }
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    public static void abortProgram()
    {
        abort();
        throw new InvalidOperationException("abort returned");
    }
}
