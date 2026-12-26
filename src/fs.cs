#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static unsafe class fs
{
    private const string libc = "libc";
    private const int Missing = 2;
    private const int Exists = 17;

    [DllImport(libc, SetLastError = true)]
    private static extern nint realpath([MarshalAs(UnmanagedType.LPUTF8Str)] string path, nint buffer);
    [DllImport(libc)]
    private static extern void free(nint memory);
    [DllImport(libc, SetLastError = true)]
    private static extern int mkdir([MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint mode);
    [DllImport(libc, SetLastError = true)]
    private static extern int rename([MarshalAs(UnmanagedType.LPUTF8Str)] string from, [MarshalAs(UnmanagedType.LPUTF8Str)] string to);
    [DllImport(libc, SetLastError = true)]
    private static extern int unlink([MarshalAs(UnmanagedType.LPUTF8Str)] string path);

    private static string PathArg(string path) => !path.Contains('\0') ? path :
        throw new ArgumentException("A path cannot contain a null character");

    private static IOException Failure(string path, int error) =>
        new IOException($"{path}: {new Win32Exception(error).Message}", error);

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
        [FieldOffset(112)] public long Seconds;
        [FieldOffset(120)] public uint Nanos;
    }

    [DllImport(libc, SetLastError = true)]
    private static extern int statx(int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out Linux data);

    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct Darwin
    {
        [FieldOffset(4)] public ushort Mode;
        [FieldOffset(48)] public long Seconds;
        [FieldOffset(56)] public long Nanos;
        [FieldOffset(96)] public long Length;
    }

    [DllImport(libc, SetLastError = true)]
    private static extern int stat([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out Darwin data);
    [DllImport(libc, SetLastError = true)]
    private static extern int lstat([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out Darwin data);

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

    public static byte[] readBytes(string path) => File.ReadAllBytes(path);
    public static string readText(string path, string encoding) =>
        encoding == "utf8" ? Encoding.UTF8.GetString(readBytes(path)) : throw new ArgumentException(encoding);

    public static void writeBytes(string path, ReadOnlySpan<byte> data, bool append)
    {
        using var file = new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        file.Write(data);
    }

    public static void writeText(string path, string data, bool append) =>
        writeBytes(path, Encoding.UTF8.GetBytes(data), append);

    public static void copyContents(string source, string target) => File.Copy(source, target, true);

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
        var entries = Directory.GetFileSystemEntries(path);
        for (int i = 0; i < entries.Length; i++) entries[i] = Path.GetFileName(entries[i]);
        Array.Sort(entries, static (a, b) => Encoding.UTF8.GetBytes(a).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(b)));
        return entries;
    }

    public static void renameEntry(string source, string target)
    {
        if (rename(PathArg(source), PathArg(target)) != 0) throw Failure(source, Marshal.GetLastPInvokeError());
    }

    public static void makeLink(string target, string path) => File.CreateSymbolicLink(PathArg(path), PathArg(target));

    public static void removeEntry(string path, bool force, bool recursive)
    {
        long kind;
        try { kind = statNumbers(path, false)[0] & 0xf000; }
        catch (IOException e) when (force && e.HResult == Missing) { return; }
        if (kind == 0x4000)
        {
            if (!recursive) throw new IOException("Cannot remove a directory without recursive mode");
            Directory.Delete(path, true);
        }
        else if (unlink(path) != 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (!force || error != Missing) throw Failure(path, error);
        }
    }
}
