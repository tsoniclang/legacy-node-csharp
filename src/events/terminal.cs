namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;

public static partial class events_registry
{
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial int tcgetattr(int fd, ulong* state);
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial int tcsetattr(int fd, int when, ulong* state);
    [LibraryImport("libc")] private static unsafe partial void cfmakeraw(ulong* state);

    public static bool stdinIsRaw() => current?.Original != null;
    public static unsafe void setStdinRawMode(bool enabled)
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
        fixed (ulong* p = original)
            if (tcgetattr(0, p) != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "tcgetattr");
        var mode = (ulong[])original.Clone();
        fixed (ulong* p = mode)
        {
            cfmakeraw(p);
            if (OperatingSystem.IsMacOS()) mode[1] = original[1];
            else ((uint*)p)[1] = (uint)(original[0] >> 32);
        }
        Set(mode);
        owner.Original = original;
    }

    private static unsafe void Set(ulong[] state)
    {
        fixed (ulong* p = state)
            while (tcsetattr(0, 0, p) != 0)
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
