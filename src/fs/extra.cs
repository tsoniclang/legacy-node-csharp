namespace tsonic.node_csharp;
#nullable enable
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

public static unsafe partial class @fs
{
    // statx and Darwin stat return a stable device/inode identity for copy checks.
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int access(string path, int mode);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int chmod(string path, uint mode);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int chown(string path, uint uid, uint gid);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int lchown(string path, uint uid, uint gid);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int link(string source, string target);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial long readlink(string path, byte* buffer, nuint length);
    private static void CheckResult(int value, string path)
    { if (value != 0) throw Failure(path, Marshal.GetLastPInvokeError()); }
    public static long[]? statOptional(string path, bool follow, bool required)
    {
        try { return statNumbers(path, follow); }
        catch (IOException e) when (!required && (e.HResult == 2 || follow && e.HResult == 20)) { return null; }
    }
    public static void removeFile(string path)
    { if (unlink(PathArg(path)) != 0) throw Failure(path, Marshal.GetLastPInvokeError()); }
    public static void accessPath(string path, uint mode) => CheckResult(access(PathArg(path), (int)mode), path);
    public static void changeMode(string path, uint mode) => CheckResult(chmod(PathArg(path), mode), path);
    public static void changeOwner(string path, int uid, int gid, bool follow) =>
        CheckResult(follow ? chown(PathArg(path), unchecked((uint)uid), unchecked((uint)gid)) : lchown(PathArg(path), unchecked((uint)uid), unchecked((uint)gid)), path);
    public static void makeHardLink(string path, string destination) => CheckResult(link(PathArg(path), PathArg(destination)), path);
    public static string readLink(string path)
    {
        for (int length = 256; length <= 1024 * 1024; length *= 2)
        {
            byte[] data = new byte[length]; long count;
            fixed (byte* p = data) count = readlink(PathArg(path), p, (nuint)data.Length);
            if (count < 0) throw Failure(path, Marshal.GetLastPInvokeError());
            if (count < length) return System.Text.Encoding.UTF8.GetString(data, 0, (int)count);
        }
        throw new IOException("Symbolic link target is too long");
    }
    public static void removeFolder(string path)
    { if (rmdir(PathArg(path)) != 0) throw Failure(path, Marshal.GetLastPInvokeError()); }
    public static void truncateFile(string path, long length)
    { try { using var file = new FileStream(PathArg(path), FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); file.SetLength(length); }
      catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw Translate(e, path); } }
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int statfs(string path, ulong* data);
    [LibraryImport("libc", SetLastError = true)]
    private static partial nint mkdtemp(byte* template);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int utimensat(int directory, string path, long* times, int flags);
    public static long[] fileSystemNumbers(string path)
    {
        ulong* info = stackalloc ulong[271];
        CheckResult(statfs(PathArg(path), info), path);
        var result = new long[7];
        if (OperatingSystem.IsMacOS())
        {
            result[0] = unchecked((long)(info[7] >> 32));
            result[1] = unchecked((long)(info[0] & 0xffffffff));
            for (int i = 0; i < 5; i++) result[i + 2] = unchecked((long)info[i + 1]);
        }
        else for (int i = 0; i < 7; i++) result[i] = unchecked((long)info[i]);
        return result;
    }
    public static string makeTemporary(string prefix)
    {
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(PathArg(prefix) + "XXXXXX\0");
        fixed (byte* name = bytes)
        {
            if (mkdtemp(name) == 0) throw Failure(prefix, Marshal.GetLastPInvokeError());
            return System.Text.Encoding.UTF8.GetString(bytes, 0, bytes.Length - 1);
        }
    }
    public static void changeTimes(string path, double atime, double mtime, bool follow)
    {
        long* values = stackalloc long[4];
        double now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        for (int i = 0; i < 2; i++)
        {
            double time = i == 0 ? atime : mtime;
            if (time < 0) time = now;
            if (!double.IsFinite(time) || time >= 9223372036854775808.0) throw new ArgumentOutOfRangeException(nameof(atime));
            values[i * 2] = (long)time;
            values[i * 2 + 1] = (long)((time - values[i * 2]) * 1_000_000_000);
        }
        int atFdcwd = OperatingSystem.IsMacOS() ? -2 : -100;
        int noFollow = OperatingSystem.IsMacOS() ? 0x20 : 0x100;
        CheckResult(utimensat(atFdcwd, PathArg(path), values, follow ? 0 : noFollow), path);
    }
    public static fs_directory.DirectoryPage directoryPage(string path) =>
        new(path);
}
