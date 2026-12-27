namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;

public static partial class events_registry
{
    [LibraryImport("libc", SetLastError = true)] private static partial int tcgetattr(int fd, Span<ulong> state);
    [LibraryImport("libc", SetLastError = true)] private static partial int tcsetattr(int fd, int when, ReadOnlySpan<ulong> state);
    [LibraryImport("libc")] private static partial void cfmakeraw(Span<ulong> state);

    public static bool stdinIsRaw() => current?.Original != null;
    public static void setStdinRawMode(bool enabled)
    {
        var owner = eventOwner();
        if ((owner.Original != null) == enabled) return;
        if (!enabled)
        {
            Set(owner.Original!);
            owner.Original = null;
            return;
        }
        // Darwin termios has 64-bit flags, Linux uses 32-bit flags. Save the
        // complete aligned block and keep output processing on the terminal.
        var original = new ulong[9];
        if (tcgetattr(0, original) != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "tcgetattr");
        var mode = (ulong[])original.Clone();
        cfmakeraw(mode);
        if (OperatingSystem.IsMacOS()) mode[1] = original[1];
        else mode[0] = (mode[0] & uint.MaxValue) | (original[0] & 0xffffffff00000000UL);
        Set(mode);
        owner.Original = original;
    }

    private static void Set(ulong[] state)
    {
        while (tcsetattr(0, 0, state) != 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error != 4) throw HostError.Failure(error, "tcsetattr");
        }
    }

    private static void Restore(Owner owner)
    {
        if (owner.Original == null) return;
        try { Set(owner.Original); owner.Original = null; }
        catch (System.IO.IOException) { /* A closed terminal cannot be restored. */ }
    }
}
