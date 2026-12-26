#nullable enable
using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class @fs_copy
{
    public sealed class CopyLinks : IDisposable
    {
        internal readonly bool Follow, Verbatim;
        public CopyLinks(bool follow, bool verbatim) { Follow = follow; Verbatim = verbatim; }
        public void Dispose() { }
    }
    public sealed class CopyPolicy : IDisposable
    {
        internal readonly bool Recursive, Force, ErrorOnExist, Timestamps;
        internal readonly CopyLinks Links;
        public CopyPolicy(bool recursive, bool force, bool errorOnExist, bool timestamps, CopyLinks links)
        { Recursive = recursive; Force = force; ErrorOnExist = errorOnExist; Timestamps = timestamps; Links = links; }
        public void Dispose() => Links.Dispose();
    }
}

public static unsafe partial class @fs
{
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct LinuxIdentity
    {
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(136)] public uint DeviceMajor;
        [FieldOffset(140)] public uint DeviceMinor;
    }
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct DarwinIdentity
    {
        [FieldOffset(0)] public uint Device;
        [FieldOffset(8)] public ulong Inode;
    }
    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int statIdentityLinux(int dir, string path, int flags, uint mask, out LinuxIdentity data);
    [LibraryImport("libc", EntryPoint = "stat", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int statIdentityMac(string path, out DarwinIdentity data);
    [LibraryImport("libc", EntryPoint = "lstat", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int lstatIdentityMac(string path, out DarwinIdentity data);
    private static bool SameFile(string source, string target, bool followSource)
    {
        var a = Identity(source, followSource); var b = Identity(target, false);
        return a.Device == b.Device && a.Inode == b.Inode;
    }
    private readonly record struct FileIdentity(ulong Device, ulong Inode);
    private static FileIdentity Identity(string path, bool follow)
    {
        if (OperatingSystem.IsLinux())
        {
            LinuxIdentity info;
            CheckResult(statIdentityLinux(-100, PathArg(path), follow ? 0 : 0x100, 0x7ff, out info), path);
            return new FileIdentity(((ulong)info.DeviceMajor << 32) | info.DeviceMinor, info.Inode);
        }
        DarwinIdentity infoMac;
        CheckResult(follow ? statIdentityMac(PathArg(path), out infoMac) : lstatIdentityMac(PathArg(path), out infoMac), path);
        return new FileIdentity(infoMac.Device, infoMac.Inode);
    }
    public static void cpNative(string from, string to, @fs_copy.CopyPolicy policy)
    { try { CopyEntry(from, to, policy, new()); } finally { policy.Dispose(); } }
    private static void CopyEntry(string from, string to, @fs_copy.CopyPolicy policy, HashSet<FileIdentity> active)
    {
        long[] info = statNumbers(from, policy.Links.Follow);
        long kind = info[0] & 0xf000;
        long[]? existing = statOptional(to, false, false);
        if (existing is not null)
        {
            if (SameFile(from, to, policy.Links.Follow)) throw new IOException("ERR_FS_CP_EINVAL: Source and destination are the same");
            bool destFolder = (existing[0] & 0xf000) == 0x4000;
            if (kind == 0x4000 && !destFolder) throw new IOException("ERR_FS_CP_DIR_TO_NON_DIR: Cannot overwrite a file with a directory");
            if (kind != 0x4000 && destFolder) throw new IOException("ERR_FS_CP_NON_DIR_TO_DIR: Cannot overwrite a directory with a file");
            if (kind != 0x4000 && !policy.Force)
            { if (policy.ErrorOnExist) throw new IOException("ERR_FS_CP_EEXIST: Destination already exists"); return; }
        }
        if (kind == 0x4000 && !policy.Recursive) throw new IOException("ERR_FS_EISDIR: Recursive copy required");
        if (active.Count == 0)
        {
            string? parent = Path.GetDirectoryName(to);
            if (kind == 0x4000) CheckCopyParent(from, parent);
            if (!string.IsNullOrEmpty(parent) && existing is null) makeFolder(parent, true);
        }
        if (kind == 0x4000)
        {
            var id = Identity(from, true);
            if (!active.Add(id)) throw new IOException("ELOOP: Directory cycle during copy");
            if (existing is null) makeFolder(to, true);
            foreach (string name in listFolder(from))
                CopyEntry(Path.Combine(from, name), Path.Combine(to, name), policy, active);
            active.Remove(id);
            if (existing is null) changeMode(to, (uint)(info[0] & 0xfff));
            return;
        }
        if (kind == 0x1000) throw new IOException("ERR_FS_CP_FIFO_PIPE: Cannot copy a FIFO");
        if (kind == 0xc000) throw new IOException("ERR_FS_CP_SOCKET: Cannot copy a socket");
        if (existing is not null) removeFile(to);
        if (kind == 0xa000)
        {
            string target = readLink(from);
            if (!policy.Links.Verbatim && !Path.IsPathRooted(target)) target = Path.GetFullPath(target, Path.GetDirectoryName(Path.GetFullPath(from))!);
            makeLink(target, to); return;
        }
        File.Copy(from, to);
        if (policy.Timestamps) { File.SetLastAccessTimeUtc(to, File.GetLastAccessTimeUtc(from)); File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(from)); }
    }
    private static void CheckCopyParent(string source, string? parent)
    {
        string path = string.IsNullOrEmpty(parent) ? "." : parent;
        while (!pathExists(path))
        {
            string? next = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path));
            if (string.IsNullOrEmpty(next)) { path = "."; break; }
            if (next == path) throw new IOException("ENOENT: No copy destination");
            path = next;
        }
        path = fullPath(path);
        while (true)
        {
            if (SameFile(source, path, true)) throw new IOException("ERR_FS_CP_EINVAL: Cannot copy a directory into itself");
            string? next = Path.GetDirectoryName(path);
            if (next is null || next == path) return;
            path = next;
        }
    }
}
