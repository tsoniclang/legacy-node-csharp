namespace tsonic.node_csharp;
#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Net;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static partial class @os
{
    [LibraryImport("libc", SetLastError = true)] private static partial int uname(Span<byte> record);
    [LibraryImport("libc", SetLastError = true)] private static partial int getloadavg(Span<double> values, int count);
    [LibraryImport("libc", SetLastError = true)] private static partial int getpriority(int which, uint who);
    [LibraryImport("libc", SetLastError = true)] private static partial int setpriority(int which, uint who, int value);
    [LibraryImport("libc", SetLastError = true)] private static partial int clock_gettime(int clock, Span<long> time);
    [LibraryImport("libc")] private static partial long sysconf(int name);
    public static string targetArchitecture() => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
    [LibraryImport("libc")] private static partial int sched_getaffinity(int pid, nuint bytes, Span<ulong> mask);
    public static uint processors()
    {
        if (!OperatingSystem.IsLinux()) return (uint)Environment.ProcessorCount;
        Span<ulong> mask = stackalloc ulong[16];
        if (sched_getaffinity(0, 128, mask) == 0)
        {
            uint available = 0;
            for (int i = 0; i < 16; i++) available += (uint)System.Numerics.BitOperations.PopCount(mask[i]);
            if (available > 0) return available;
        }
        return (uint)Math.Max(1, sysconf(84));
    }
    private static string Uname(int field)
    {
        Span<byte> data = stackalloc byte[2048];
        if (uname(data) != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "uname");
        int width = OperatingSystem.IsMacOS() ? 256 : 65;
        var name = data.Slice(field * width, width);
        return System.Text.Encoding.UTF8.GetString(name[..name.IndexOf((byte)0)]);
    }
    public static string machineName() => Uname(1);
    public static string kernelMachine() => Uname(4);
    public static string releaseName() => Uname(2);
    public static string versionName() => Uname(3);
    public static string systemName() => Uname(0);
    public static double[] loadAverages()
    {
        Span<double> values = stackalloc double[3];
        if (getloadavg(values, 3) != 3) throw HostError.Failure(Marshal.GetLastPInvokeError(), "getloadavg");
        return [values[0], values[1], values[2]];
    }
    public static int processPriority(int pid)
    {
        int result = getpriority(0, unchecked((uint)pid));
        int error = Marshal.GetLastPInvokeError();
        if (result == -1 && error != 0) throw HostError.Failure(error, "getpriority");
        return result;
    }
    public static void setProcessPriority(int pid, int priority)
    { if (setpriority(0, unchecked((uint)pid), priority) != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "setpriority"); }
    public static double systemUptime()
    {
        Span<long> time = stackalloc long[2];
        if (OperatingSystem.IsMacOS())
        {
            // Node uses whole seconds from the wall clock and the boot timeval.
            nuint length = 2 * sizeof(long);
            if (sysctlbyname("kern.boottime", MemoryMarshal.AsBytes(time), ref length, 0, 0) != 0 || length < sizeof(long)) return 0;
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds() - time[0];
        }
        if (clock_gettime(7, time) != 0) return 0;
        return time[0] + time[1] / 1_000_000_000.0;
    }
    // Linux x64 struct sysinfo stores totalram and freeram as unsigned longs.
    [StructLayout(LayoutKind.Explicit, Size = 112)]
    private struct SystemInfo
    {
        [FieldOffset(32)] internal ulong Total;
        [FieldOffset(40)] internal ulong Free;
        [FieldOffset(104)] internal uint Unit;
    }
    [LibraryImport("libc", SetLastError = true)] private static partial int sysinfo(out SystemInfo data);
    private static long LinuxMemory(bool free)
    {
        if (sysinfo(out var info) != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "sysinfo");
        return checked((long)((free ? info.Free : info.Total) * info.Unit));
    }
    public static long totalMemory() => OperatingSystem.IsLinux() ? LinuxMemory(false) : MacTotal();
    public static long freeMemory()
    {
        if (!OperatingSystem.IsLinux()) return MacPages(false);
        try
        {
            foreach (string line in File.ReadLines("/proc/meminfo"))
            {
                if (!line.StartsWith("MemAvailable:", StringComparison.Ordinal)) continue;
                var value = line.AsSpan(13).Trim();
                if (!value.EndsWith("kB") || !long.TryParse(value[..^2].TrimEnd(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out long kb)) throw HostError.Failure(5, "/proc/meminfo");
                return checked(kb * 1024);
            }
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
        return LinuxMemory(true);
    }

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int sysctlbyname(string name, Span<byte> value, ref nuint length, nint next, nuint size);
    [LibraryImport("libc")] private static partial uint mach_host_self();
    [LibraryImport("libc")] private static partial int host_statistics(uint host, int flavor, Span<uint> data, ref uint count);
    [LibraryImport("libc")] private static partial int mach_port_deallocate(uint task, uint port);
    [LibraryImport("libc")] private static partial int getpagesize();
    private static long MacTotal()
    {
        Span<ulong> mem = stackalloc ulong[1];
        nuint n = sizeof(ulong);
        if (sysctlbyname("hw.memsize", MemoryMarshal.AsBytes(mem), ref n, 0, 0) != 0)
            throw HostError.Failure(Marshal.GetLastPInvokeError(), "sysctlbyname");
        return checked((long)mem[0]);
    }
    internal static long AvailableMemory() => OperatingSystem.IsMacOS() ? MacPages(true) : freeMemory();
    private static long MacPages(bool available)
    {
        uint task = process.MachTask.Value;
        uint host = mach_host_self();
        // HOST_VM_INFO returns vm_statistics_data_t in 32-bit words.
        const int hostVmInfo = 2, free = 0, inactive = 2, purgeable = 12;
        uint count = 15;
        Span<uint> data = stackalloc uint[(int)count];
        int status;
        try { status = host_statistics(host, hostVmInfo, data, ref count); }
        finally { _ = mach_port_deallocate(task, host); }
        if (status != 0 || count <= purgeable) throw new IOException("host_statistics failed");
        long pages = data[free];
        if (available) pages += (long)data[inactive] + data[purgeable];
        return checked(pages * getpagesize());
    }
    public sealed class NetworkRow : IDisposable
    {
        public void Dispose() { }
        internal uint Owner; internal string Address = "", Mask = "", Mac = ""; internal int Family; internal bool Loopback; internal uint? Scope;
        public uint owner() => Owner; public string address() => Address; public string netmask() => Mask;
        public int family() => Family; public string mac() => Mac; public bool @internal() => Loopback; public uint? scope() => Scope;
    }
    public sealed class Interfaces(string[] labels, NetworkRow[] entries) : IDisposable
    {
        public void Dispose() { }
        public string[] names() => labels;
        public NetworkRow[] rows() => entries;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Interface
    {
        internal unsafe Interface* Next;
        internal nint Name;
        internal uint Flags;
        internal unsafe byte* Address;
        internal unsafe byte* Mask;
    }

    [LibraryImport("libc", SetLastError = true)] private unsafe static partial int getifaddrs(out Interface* list);
    [LibraryImport("libc")] private unsafe static partial void freeifaddrs(Interface* list);

    private unsafe static string Hardware(byte* link, bool mac)
    {
        // sockaddr_dl has an inline interface name before the link address.
        int at = mac ? 8 + link[5] : 12;
        if (link[mac ? 6 : 11] != 6 || mac && at + 6 > link[0]) return "00:00:00:00:00:00";
        return string.Create(17, (nint)(link + at), static (output, start) =>
        {
            const string hex = "0123456789abcdef";
            for (int i = 0; i < 6; i++)
            {
                byte b = ((byte*)start)[i];
                if (i != 0) output[3 * i - 1] = ':';
                output[3 * i] = hex[b >> 4];
                output[3 * i + 1] = hex[b & 15];
            }
        });
    }

    private unsafe static string Ip(byte* address, int size, bool mac)
    {
        int start = size == 4 ? 4 : 8;
        if (!mac || address[0] >= start + size) return new IPAddress(new ReadOnlySpan<byte>(address + start, size)).ToString();
        // Darwin omits trailing zero bytes of some netmasks.
        Span<byte> bytes = stackalloc byte[size];
        bytes.Clear();
        if (address[0] > start) new ReadOnlySpan<byte>(address + start, address[0] - start).CopyTo(bytes);
        return new IPAddress(bytes).ToString();
    }

    public static Interfaces networkSnapshot()
    {
        // OperationalStatus alone cannot tell us whether both IFF_UP and IFF_RUNNING are set.
        var macs = new Dictionary<string, string>();
        var names = new List<string>();
        var rows = new List<NetworkRow>();
        bool mac = OperatingSystem.IsMacOS();
        // libc owns this linked list and its addresses until freeifaddrs.
        unsafe
        {
            if (getifaddrs(out var list) != 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "getifaddrs");
            try
            {
                for (var item = list; item != null; item = item->Next)
                {
                    byte* addr = item->Address;
                    if (addr == null || (item->Flags & 0x41) != 0x41) continue;
                    string name = Marshal.PtrToStringUTF8(item->Name) ?? throw HostError.Failure(5, "getifaddrs");
                    int family = mac ? addr[1] : *(ushort*)addr;
                    if (family == (mac ? 18 : 17)) macs[name] = Hardware(addr, mac);
                    int size = family == 2 ? 4 : family == (mac ? 30 : 10) ? 16 : 0;
                    if (size == 0 || item->Mask == null) continue;
                    int index = names.IndexOf(name);
                    if (index < 0) { index = names.Count; names.Add(name); }
                    rows.Add(new NetworkRow { Owner = (uint)index, Address = Ip(addr, size, mac),
                        Mask = Ip(item->Mask, size, mac), Family = size == 4 ? 4 : 6,
                        Loopback = (item->Flags & 8) != 0, Scope = size == 16 ? *(uint*)(addr + 24) : null });
                }
            }
            finally { freeifaddrs(list); }
        }
        foreach (var row in rows) row.Mac = macs.GetValueOrDefault(names[(int)row.Owner], "00:00:00:00:00:00");
        return new(names.ToArray(), rows.ToArray());
    }
    public static string accountFolder() => accountDetails().home();
    public static Account accountDetails() => process.Account(process.userNumber(true));
    public sealed class Account(string name, uint user, uint group, string loginShell, string folder) : IDisposable
    {
        public void Dispose() { }
        public string username() => name;
        public long uid() => user;
        public long gid() => group;
        public string shell() => loginShell;
        public string home() => folder;
    }

    public sealed class CpuPage(string[] names, uint[] rates, double[] samples) : IDisposable
    {
        public void Dispose() { }
        public string[] models() => names;
        public uint[] speeds() => rates;
        public double[] times() => samples;
    }

    public static CpuPage cpuSnapshot()
    {
        if (OperatingSystem.IsMacOS()) return CpuMac();
        string[] blocks = File.ReadAllText("/proc/cpuinfo").Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        string[] lines = File.ReadAllLines("/proc/stat"); double scale = 1000.0 / sysconf(2);
        var names = new List<string>(); var rates = new List<uint>(); var samples = new List<double>();
        foreach (string block in blocks)
        {
            var fields = new Dictionary<string, string>();
            foreach (string row in block.Split('\n')) { int colon = row.IndexOf(':'); if (colon >= 0) fields[row[..colon].Trim()] = row[(colon + 1)..].Trim(); }
            if (!fields.TryGetValue("processor", out string? id)) continue;
            string? sample = lines.FirstOrDefault(x => x.StartsWith("cpu" + id + " ", StringComparison.Ordinal));
            if (sample is null) continue;
            string[] parts = sample.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 7) continue;
            names.Add(fields.GetValueOrDefault("model name", "unknown"));
            rates.Add(fields.TryGetValue("cpu MHz", out var mhz) && double.TryParse(mhz, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? (uint)value : 0);
            foreach (int i in new[] { 1, 2, 3, 4, 6 }) samples.Add(double.Parse(parts[i], CultureInfo.InvariantCulture) * scale);
        }
        return new(names.ToArray(), rates.ToArray(), samples.ToArray());
    }
    [LibraryImport("libc")] private static partial int host_processor_info(uint host, int flavor, out uint count, out nint data, out uint words);
    [LibraryImport("libc")] private static partial int vm_deallocate(uint task, nint address, nuint size);
    private static CpuPage CpuMac()
    {
        Span<byte> label = stackalloc byte[256];
        nuint size = 256;
        string model = sysctlbyname("machdep.cpu.brand_string", label, ref size, 0, 0) == 0 ? System.Text.Encoding.UTF8.GetString(label[..label.IndexOf((byte)0)]) : "";
        Span<ulong> frequency = stackalloc ulong[1];
        size = sizeof(ulong);
        ulong hz = sysctlbyname("hw.cpufrequency", MemoryMarshal.AsBytes(frequency), ref size, 0, 0) == 0 ? frequency[0] : 0;
        uint task = process.MachTask.Value;
        uint host = mach_host_self(), count = 0, words = 0;
        nint address = 0;
        try
        {
            if (host_processor_info(host, 2, out count, out address, out words) != 0 || words != count * 4 || address == 0)
                throw new IOException("host_processor_info failed");
            var models = new string[count];
            var speeds = new uint[count];
            var times = new double[count * 5];
            double rate = sysconf(3);
            double scale = 1000.0 / (rate > 0 ? rate : 100.0);
            // Mach owns the returned array through vm_deallocate.
            ReadOnlySpan<uint> data;
            unsafe { data = new ReadOnlySpan<uint>((void*)address, checked((int)words)); }
            for (int i = 0; i < count; i++)
            {
                models[i] = model;
                speeds[i] = (uint)(hz / 1_000_000);
                int j = i * 4, k = i * 5;
                times[k] = data[j] * scale;
                times[k + 1] = data[j + 3] * scale;
                times[k + 2] = data[j + 1] * scale;
                times[k + 3] = data[j + 2] * scale;
            }
            return new(models, speeds, times);
        }
        finally
        {
            if (address != 0) _ = vm_deallocate(task, address, (nuint)words * 4);
            _ = mach_port_deallocate(task, host);
        }
    }
}
