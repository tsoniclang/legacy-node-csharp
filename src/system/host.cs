namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;

public static class @system_host
{
    public sealed class Rows : IDisposable
    {
        public void Dispose() { }
        internal readonly (string Name, int Code)[] Values;
        internal Rows((string, int)[] values) { Values = values; }
        public uint count() => (uint)Values.Length;
        public string name(uint index) => Values[checked((int)index)].Name;
        public int value(uint index) => Values[checked((int)index)].Code;
    }
    public static bool linux() => OperatingSystem.IsLinux();
    public static Rows errors() => new(HostError.Numbers);
    internal const int Kill = 9;
    internal static int Stop => OperatingSystem.IsMacOS() ? 17 : 19;
    public static Rows signals()
    {
        bool mac = OperatingSystem.IsMacOS();
        (string, int)[] entries = [
            ("SIGHUP", 1), ("SIGINT", 2), ("SIGQUIT", 3), ("SIGILL", 4),
            ("SIGTRAP", 5), ("SIGABRT", 6), ("SIGIOT", 6), ("SIGBUS", mac ? 10 : 7),
            ("SIGFPE", 8), ("SIGKILL", Kill), ("SIGUSR1", mac ? 30 : 10), ("SIGSEGV", 11),
            ("SIGUSR2", mac ? 31 : 12), ("SIGPIPE", 13), ("SIGALRM", 14), ("SIGTERM", 15),
            ("SIGCHLD", mac ? 20 : 17), ("SIGSTKFLT", mac ? 0 : 16), ("SIGCONT", mac ? 19 : 18),
            ("SIGSTOP", Stop), ("SIGTSTP", mac ? 18 : 20), ("SIGTTIN", 21),
            ("SIGTTOU", 22), ("SIGURG", mac ? 16 : 23), ("SIGXCPU", 24), ("SIGXFSZ", 25),
            ("SIGVTALRM", 26), ("SIGPROF", 27), ("SIGWINCH", 28), ("SIGIO", mac ? 23 : 29),
            ("SIGPOLL", mac ? 0 : 29), ("SIGPWR", mac ? 0 : 30), ("SIGINFO", mac ? 29 : 0),
            ("SIGSYS", mac ? 12 : 31)
        ];
        var active = new List<(string, int)>(entries.Length);
        foreach (var row in entries) if (row.Item2 != 0) active.Add(row);
        return new Rows(active.ToArray());
    }
}
