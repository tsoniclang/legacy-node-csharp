namespace tsonic.node_csharp;
#if TSONIC_MACOS
using GroupCount = System.Int32;
#else
using GroupCount = System.UIntPtr;
#endif
using System;
using System.IO;
using System.Runtime.InteropServices;

public static partial class @process
{
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private unsafe static partial int getpwnam_r(string name, Span<ulong> record, byte* buffer, nuint size, out nint found);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private unsafe static partial int getgrnam_r(string name, Span<ulong> record, byte* buffer, nuint size, out nint found);
    [LibraryImport("libc")]
    private unsafe static partial int getpwuid_r(uint id, Span<ulong> record, byte* buffer, nuint size, out nint found);
    [LibraryImport("libc", SetLastError = true)] private static partial int getgroups(int count, Span<uint> groups);
    [LibraryImport("libc", SetLastError = true)] private static partial int setgroups(GroupCount count, ReadOnlySpan<uint> groups);
    [LibraryImport("libc", SetLastError = true)] private static partial int setuid(uint id);
    [LibraryImport("libc", SetLastError = true)] private static partial int seteuid(uint id);
    [LibraryImport("libc", SetLastError = true)] private static partial int setgid(uint id);
    [LibraryImport("libc", SetLastError = true)] private static partial int setegid(uint id);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)] private static partial int initgroups(string user, uint group);

    private static (uint, os.Account?) Lookup(string? name, uint id, bool user)
    {
        int size = 1024;
        // passwd occupies 48 bytes on Linux and 72 on Darwin. uid/gid is at offset 16.
        Span<ulong> record = stackalloc ulong[9];
        while (true)
        {
            byte[] buffer = new byte[size];
            nint found = 0;
            // The record holds pointers into buffer until its strings have been copied.
            unsafe
            {
                fixed (byte* data = buffer)
                {
                    int code = name is null ? getpwuid_r(id, record, data, (nuint)size, out found) : user
                        ? getpwnam_r(name, record, data, (nuint)size, out found)
                        : getgrnam_r(name, record, data, (nuint)size, out found);
                    if (code == 34) { size = checked(size * 2); continue; }
                    if (code != 0 && code != 2) throw HostError.Failure(code, "account");
                    if (found == 0) throw new IOException("ERR_UNKNOWN_CREDENTIAL: No such user or group");
                    uint number = (uint)record[2];
                    if (name != null) return (number, null);
                    static string Read(ulong field) => Marshal.PtrToStringUTF8((nint)field) ?? "";
                    int folder = OperatingSystem.IsMacOS() ? 6 : 4;
                    return (number, new os.Account(Read(record[0]), number, (uint)(record[2] >> 32),
                        Read(record[folder + 1]), Read(record[folder])));
                }
            }
        }
    }
    public static uint accountNumber(string name, bool user) => Lookup(name, 0, user).Item1;
    internal static os.Account Account(uint number) => Lookup(null, number, true).Item2!;
    public static string accountName(uint number) => Account(number).username();
    public static uint[] groupNumbers()
    {
        int count = getgroups(0, default);
        if (count < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "process");
        var groups = new uint[count + 1];
        count = getgroups(groups.Length, groups);
        if (count < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "process");
        uint effective = groupNumber(true);
        bool found = false;
        for (int i = 0; i < count; i++) found |= groups[i] == effective;
        if (!found) groups[count++] = effective;
        Array.Resize(ref groups, count);
        return groups;
    }
    public static void setNumber(bool user, bool effective, uint value)
    {
        int result = user ? (effective ? seteuid(value) : setuid(value)) : (effective ? setegid(value) : setgid(value));
        if (result != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "process");
    }
    public static void setSupplementary(uint[] groups)
    {
        if (setgroups((GroupCount)groups.Length, groups) != 0)
            throw HostError.Failure(Marshal.GetLastPInvokeError(), "process");
    }
    public static void initializeGroups(string user, uint group)
    {
        if (initgroups(user, group) != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "process");
    }
}
