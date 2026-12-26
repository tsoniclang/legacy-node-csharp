namespace tsonic.node_csharp;
using System;
using System.Text;
using System.Runtime.InteropServices;

public static partial class @process
{
    [LibraryImport("libc")] private static partial int getpid();
    [LibraryImport("libc", EntryPoint = "gettid")] private static partial int gettid();
    [LibraryImport("libc")] private static partial int pthread_main_np();
    [LibraryImport("libc")] private static partial nuint pthread_self();
    [LibraryImport("libc", EntryPoint = "pthread_setname_np", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int setnameLinux(nuint thread, string name);
    [LibraryImport("libc", EntryPoint = "pthread_setname_np", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int setnameMac(string name);
    [ThreadStatic] private static string? title;
    public static bool onFirstThread() => OperatingSystem.IsMacOS() ? pthread_main_np() != 0 : getpid() == gettid();
    public static string currentTitle() => title ??= Environment.GetCommandLineArgs()[0];
    public static void updateTitle(string text)
    {
        if (text.Contains('\0')) throw new ArgumentException("Invalid title");
        int limit = OperatingSystem.IsMacOS() ? 63 : 15;
        string native = text;
        if (Encoding.UTF8.GetByteCount(text) > limit)
        {
            var buffer = new StringBuilder();
            int bytes = 0;
            foreach (var rune in text.EnumerateRunes())
            {
                if (bytes + rune.Utf8SequenceLength > limit) break;
                buffer.Append(rune.ToString());
                bytes += rune.Utf8SequenceLength;
            }
            native = buffer.ToString();
        }
        int rc = OperatingSystem.IsMacOS() ? setnameMac(native) : setnameLinux(pthread_self(), native);
        if (rc != 0) throw HostError.Failure(rc, "pthread_setname_np");
        title = text;
    }
}
