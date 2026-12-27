namespace tsonic.node_csharp;
#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static partial class @fs
{
    private const string libc = "libc";
    private const int Missing = 2;
    private const int Exists = 17;

    [LibraryImport(libc, StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial nint realpath(string path, nint buffer);
    [LibraryImport(libc)]
    private static partial void free(nint memory);
    [LibraryImport(libc, StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int mkdir(string path, uint mode);
    [LibraryImport(libc, StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int rename(string from, string to);
    [LibraryImport(libc, StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int unlink(string path);

    internal static string PathArg(string path)
    {
        if (path.Contains('\0')) throw new ArgumentException("ERR_INVALID_ARG_VALUE: NUL in path");
        if (path.Length == 0) throw Failure(path, Missing);
        return path;
    }

    private static IOException Failure(string path, int error) =>
        HostError.Failure(error, path);

    public static string fullPath(string path)
    {
        var name = realpath(PathArg(path), 0);
        if (name == 0) throw Failure(path, Marshal.GetLastPInvokeError());
        try { return Marshal.PtrToStringUTF8(name)!; }
        finally { free(name); }
    }

    // Linux statx has the same layout on x64 and arm64.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Linux
    {
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(40)] public long Length;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(136)] public uint DeviceMajor;
        [FieldOffset(140)] public uint DeviceMinor;
        [FieldOffset(112)] public long Seconds;
        [FieldOffset(120)] public uint Nanos;
    }

    [LibraryImport(libc, StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int statx(int directory, string path,
        int flags, uint mask, out Linux data);

    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct Darwin
    {
        [FieldOffset(4)] public ushort Mode;
        [FieldOffset(0)] public uint Device;
        [FieldOffset(8)] public ulong Inode;
        [FieldOffset(48)] public long Seconds;
        [FieldOffset(56)] public long Nanos;
        [FieldOffset(96)] public long Length;
    }

    [LibraryImport(libc, StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int stat(string path, out Darwin data);
    [LibraryImport(libc, StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int lstat(string path, out Darwin data);

    public static long[] statNumbers(string path, bool follow)
    {
        PathArg(path);
        if (OperatingSystem.IsLinux())
        {
            if (statx(-100, path, follow ? 0 : 0x100, 0x7ff, out var info) != 0)
                throw Failure(path, Marshal.GetLastPInvokeError());
            return [info.Mode, info.Length, info.Seconds, info.Nanos];
        }
        if (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            Darwin info;
            if ((follow ? stat(path, out info) : lstat(path, out info)) != 0)
                throw Failure(path, Marshal.GetLastPInvokeError());
            return [info.Mode, info.Length, info.Seconds, info.Nanos];
        }
        throw new PlatformNotSupportedException();
    }

    public static bool pathExists(string path)
    {
        try { statNumbers(path, true); return true; }
        catch (IOException) { return false; }
        catch (ArgumentException) { return false; }
    }

    internal static IOException Translate(Exception error, string path)
    {
        if (error is IOException known && known.HResult is > 0 and <= 255)
        {
            string prefix = HostError.Name(known.HResult) + ":";
            return known.Message.StartsWith(prefix, StringComparison.Ordinal) ? known : Failure(path, known.HResult);
        }
        int code = error switch
        {
            FileNotFoundException or DirectoryNotFoundException => 2,
            UnauthorizedAccessException { InnerException: System.ComponentModel.Win32Exception inner }
                when inner.NativeErrorCode is > 0 and <= 255 => inner.NativeErrorCode,
            UnauthorizedAccessException { InnerException: { HResult: > 0 and <= 255 } cause } => cause.HResult,
            UnauthorizedAccessException => 13,
            PathTooLongException => OperatingSystem.IsMacOS() ? 63 : 36,
            IOException e when (e.HResult & 0xffff) is 80 or 183 => 17,
            IOException e when (e.HResult & 0xffff) == 145 => OperatingSystem.IsMacOS() ? 66 : 39,
            IOException e when (e.HResult & 0xffff) == 2 => 2,
            _ => 5
        };
        // Managed file opening folds a non-directory component into DirectoryNotFound.
        if (code == Missing)
        {
            try { statNumbers(path, true); }
            catch (IOException e) when (e.HResult == 20) { return e; }
            catch (IOException) { }
        }
        if (error is UnauthorizedAccessException && code == 13)
        {
            try { if ((statNumbers(path, true)[0] & 0xf000) == 0x4000) code = 21; }
            catch (IOException) { }
        }
        return HostError.Failure(code, path);
    }
    public static byte[] readBytes(string path)
    {
        try { return File.ReadAllBytes(PathArg(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw Translate(e, path); }
    }
    public static string readText(string path, string encoding) =>
        encoding == "utf8" ? Encoding.UTF8.GetString(readBytes(path)) :
        new string_decoder.NativeDecoder(encoding).read(readBytes(path), true);

    public static void writeBytes(string path, ReadOnlySpan<byte> data, bool append)
    {
        using var file = fs_handle.FileHandleHandle.open(path, append ? "a" : "w", false, 0);
        while (!data.IsEmpty)
        {
            uint written = file.write(data, null);
            if (written == 0) throw new IOException("EIO: write returned zero");
            data = data[checked((int)written)..];
        }
    }

    public static void writeText(string path, string data, bool append) =>
        writeBytes(path, Encoding.UTF8.GetBytes(data), append);

    public static void copyContents(string source, string target) => CopyFileBytes(source, target, false);

    private static void CopyFileBytes(string source, string target, bool preserveTimes)
    {
        string current = source;
        Span<long> times = stackalloc long[4];
        try
        {
            FileIdentity origin = Identity(source, true);
            if (preserveTimes)
            {
                using var input = File.OpenHandle(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                fs_handle.Inspect(input, times);
            }
            current = target;
            try
            {
                if (Identity(target, true) == origin) return;
            }
            catch (IOException missing) when (missing.HResult == 2) { }
            File.Copy(source, target, true);
            int cwd = OperatingSystem.IsMacOS() ? -2 : -100;
            // A default span supplies null to request the current time.
            CheckResult(utimensat(cwd, target, preserveTimes ? times : default, 0), target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw Translate(e, current); }
    }

    public static string? makeFolder(string path, bool parents)
    {
        PathArg(path);
        if (!parents)
        {
            if (mkdir(path, 0x1ff) != 0) throw Failure(path, Marshal.GetLastPInvokeError());
            return null;
        }
        var missing = new Stack<string>();
        string next = path;
        string? first = null;
        while (true)
        {
            if (mkdir(next, 0x1ff) == 0) first ??= next;
            else
            {
                int error = Marshal.GetLastPInvokeError();
                if (error == Missing && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(next)) is { Length: > 0 } parent &&
                    parent != next)
                {
                    missing.Push(next);
                    next = parent;
                    continue;
                }
                if (error != Exists || !Directory.Exists(next)) throw Failure(next, error);
            }
            if (missing.Count == 0) return first;
            next = missing.Pop();
        }
    }

    public static string[] listFolder(string path)
    {
        var (names, _) = ReadDirectory(path);
        return names;
    }

    public static void renameEntry(string source, string target)
    {
        if (rename(PathArg(source), PathArg(target)) != 0) throw Failure(source, Marshal.GetLastPInvokeError());
    }

    [LibraryImport(libc, StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int symlink(string target, string path);
    public static void makeLink(string target, string path)
    { if (symlink(PathArg(target), PathArg(path)) != 0) throw Failure(path, Marshal.GetLastPInvokeError()); }

    public static void removeEntry(string path, bool force, bool recursive) =>
        RemoveTree(PathArg(path), force, recursive);
}
