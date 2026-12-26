namespace tsonic.node_csharp;
#nullable enable
using System;
using System.IO;
using System.Runtime.InteropServices;

public static partial class @fs
{
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int open(string name, int flags);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int openat(int fd, string name, int flags);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int unlinkat(int fd, string name, int flags);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int rmdir(string name);
    [LibraryImport("libc", SetLastError = true)] private static partial nint fdopendir(int fd);
    [LibraryImport("libc", SetLastError = true)] private static partial nint readdir(nint stream);
    [LibraryImport("libc")] private static partial int closedir(nint stream);
    [LibraryImport("libc")] private static partial int close(int fd);
    private static int FolderFlags => OperatingSystem.IsMacOS() ? 0x1100100 : 0xb0000;
    private static void RemoveAt(int fd, string name, byte kind, string path, bool force)
    {
        if (kind is 4 or 0)
        {
            int child = openat(fd, name, FolderFlags);
            if (child >= 0)
            {
                EmptyFolder(child, path, force);
                UnlinkAt(fd, name, OperatingSystem.IsMacOS() ? 128 : 512, path, force);
                return;
            }
            int code = Marshal.GetLastPInvokeError();
            int loop = OperatingSystem.IsMacOS() ? 62 : 40;
            if (code != 20 && code != loop)
            { if (force && code == 2) return; throw Failure(path, code); }
        }
        UnlinkAt(fd, name, 0, path, force);
    }
    private static void UnlinkAt(int fd, string name, int flags, string path, bool force)
    {
        if (unlinkat(fd, name, flags) == 0) return;
        int code = Marshal.GetLastPInvokeError();
        if (!force || code != 2) throw Failure(path, code);
    }
    private static void EmptyFolder(int fd, string path, bool force)
    {
        nint stream = fdopendir(fd);
        if (stream == 0) { int code = Marshal.GetLastPInvokeError(); _ = close(fd); throw Failure(path, code); }
        try
        {
            while (true)
            {
                nint entry = readdir(stream);
                if (entry == 0)
                { int code = Marshal.GetLastPInvokeError(); if (code != 0) throw Failure(path, code); break; }
                int typeOffset = OperatingSystem.IsMacOS() ? 20 : 18;
                unsafe
                {
                    byte kind = *((byte*)entry + typeOffset);
                    string name = Marshal.PtrToStringUTF8(entry + typeOffset + 1)!;
                    if (name is "." or "..") continue;
                    RemoveAt(fd, name, kind, Path.Combine(path, name), force);
                }
            }
        }
        finally { _ = closedir(stream); }
    }
    private static void RemoveTree(string path, bool force, bool recursive)
    {
        long[]? info = statOptional(path, false, !force);
        if (info is null) return;
        if ((info[0] & 0xf000) != 0x4000)
        {
            if (unlink(PathArg(path)) != 0) { int code = Marshal.GetLastPInvokeError(); if (!force || code != 2) throw Failure(path, code); }
            return;
        }
        if (!recursive) throw new IOException("EISDIR: Cannot remove a directory without recursive mode");
        int fd = open(PathArg(path), FolderFlags);
        if (fd < 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (force && error == Missing) return;
            throw Failure(path, error);
        }
        EmptyFolder(fd, path, force);
        if (rmdir(PathArg(path)) != 0)
        { int code = Marshal.GetLastPInvokeError(); if (!force || code != 2) throw Failure(path, code); }
    }
}

public static partial class @fs
{
    [LibraryImport("libc", SetLastError = true)]
    private unsafe static partial int fstatat(int fd, byte* name, Span<ulong> data, int flags);

    internal static (string[], byte[]) ReadDirectory(string path)
    {
        Memory<byte> remaining = default;
        var entries = new System.Collections.Generic.List<(ReadOnlyMemory<byte> Name, byte Kind)>();
        bool mac = OperatingSystem.IsMacOS();
        int fd = open(PathArg(path), FolderFlags & ~(mac ? 0x100 : 0x20000));
        if (fd < 0) throw Failure(path, Marshal.GetLastPInvokeError());
        nint stream = fdopendir(fd);
        if (stream == 0) { int code = Marshal.GetLastPInvokeError(); close(fd); throw Failure(path, code); }
        try
        {
            Span<ulong> info = stackalloc ulong[18];
            while (true)
            {
                nint entry = readdir(stream);
                if (entry == 0)
                {
                    int code = Marshal.GetLastPInvokeError();
                    if (code != 0) throw Failure(path, code);
                    break;
                }
                int index = mac ? 20 : 18;
                unsafe
                {
                    byte kind = *((byte*)entry + index);
                    // readdir owns the name until the next directory operation.
                    byte* name = (byte*)entry + index + 1;
                    var bytes = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(name);
                    if (bytes.SequenceEqual("."u8) || bytes.SequenceEqual(".."u8)) continue;
                    if (kind == 0)
                    {
                        CheckResult(fstatat(fd, name, info, mac ? 0x20 : 0x100), path);
                        kind = (byte)(((mac ? info[0] >> 32 : info[3]) >> 12) & 15);
                    }
                    // readdir reuses the record. Share a block across names without bounding the whole directory.
                    if (remaining.Length < bytes.Length) remaining = new byte[Math.Max(256, bytes.Length)];
                    bytes.CopyTo(remaining.Span);
                    entries.Add((remaining[..bytes.Length], kind));
                    remaining = remaining[bytes.Length..];
                }
            }
        }
        finally { closedir(stream); }
        entries.Sort(static (a, b) => a.Name.Span.SequenceCompareTo(b.Name.Span));
        var names = new string[entries.Count];
        var kinds = new byte[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            names[i] = System.Text.Encoding.UTF8.GetString(entries[i].Name.Span);
            kinds[i] = entries[i].Kind;
        }
        return (names, kinds);
    }
}
