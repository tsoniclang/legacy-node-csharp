namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;

internal static partial class DnsCares
{
    [StructLayout(LayoutKind.Sequential)] internal struct Options
    {
        internal int Flags, Timeout, Tries, Ndots;
        internal ushort UdpPort, TcpPort;
        internal int Send, Receive;
        internal nint Servers; internal int Nservers;
        internal nint Domains; internal int Ndomains;
        internal nint Lookups, SocketCallback, SocketData, Sortlist;
        internal int Nsort, Edns;
        internal nint Resolvconf, Hosts;
        internal int UdpMax, MaxTimeout;
        internal uint CacheMax;
        internal int EventSystem;
        internal ushort RetryChance;
        internal nuint RetryDelay;
    }
#if TSONIC_MACOS
    private const string Library = "libcares.2.dylib";
#else
    private const string Library = "libcares.so.2";
#endif

    private static readonly object gate = new();
    private static bool initialized;

    internal static int Ensure()
    {
        lock (gate)
        {
            if (initialized) return 0;
            Bundled.Require(Library, "DNS record lookup");
            int status = Init(3);
            initialized = status == 0;
            return status;
        }
    }
    [LibraryImport(Library, EntryPoint = "ares_library_init")]
    internal static partial int Init(int a0);
    [LibraryImport(Library, EntryPoint = "ares_init_options")]
    internal static partial int Open(out nint a0, in Options a1, int a2);
    [LibraryImport(Library, EntryPoint = "ares_destroy")]
    internal static partial void Destroy(nint a0);
    [LibraryImport(Library, EntryPoint = "ares_process_fd")]
    internal static partial void Process(nint a0, int a1, int a2);
    [LibraryImport(Library, EntryPoint = "ares_timeout")]
    internal static partial nint Timeout(nint a0, nint a1, Span<long> a2);
    [LibraryImport(Library, EntryPoint = "ares_set_servers_csv")]
    internal static partial int SetServers(nint a0, ReadOnlySpan<byte> a1);
    [LibraryImport(Library, EntryPoint = "ares_get_servers_csv")]
    internal static partial nint GetServers(nint a0);
    [LibraryImport(Library, EntryPoint = "ares_free_string")]
    internal static partial void FreeString(nint a0);
    [LibraryImport(Library, EntryPoint = "ares_set_local_ip4")]
    internal static partial void SetIp4(nint a0, uint a1);
    [LibraryImport(Library, EntryPoint = "ares_set_local_ip6")]
    internal static partial void SetIp6(nint a0, ReadOnlySpan<byte> a1);
    [LibraryImport(Library, EntryPoint = "ares_query_dnsrec")]
    internal unsafe static partial int Query(nint a0, ReadOnlySpan<byte> a1, int a2, int a3, delegate* unmanaged[Cdecl]<nint,int,nuint,nint,void> a4, nint a5, ushort* a6);
    [LibraryImport(Library, EntryPoint = "ares_dns_record_duplicate")]
    internal static partial nint Duplicate(nint a0);
    [LibraryImport(Library, EntryPoint = "ares_dns_record_destroy")]
    internal static partial void FreeRecord(nint a0);
    [LibraryImport(Library, EntryPoint = "ares_dns_record_rr_cnt")]
    internal static partial nuint Count(nint a0, int a1);
    [LibraryImport(Library, EntryPoint = "ares_dns_record_rr_get_const")]
    internal static partial nint Record(nint a0, int a1, nuint a2);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_type")]
    internal static partial uint Kind(nint a0);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_ttl")]
    internal static partial uint Ttl(nint a0);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_u8")]
    internal static partial byte Get8(nint a0, uint a1);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_u16")]
    internal static partial ushort Get16(nint a0, uint a1);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_u32")]
    internal static partial uint Get32(nint a0, uint a1);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_str")]
    internal static partial nint GetString(nint a0, uint a1);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_addr")]
    internal static partial nint GetAddr(nint a0, uint a1);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_addr6")]
    internal static partial nint GetAddr6(nint a0, uint a1);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_bin")]
    internal static partial nint GetBinary(nint a0, uint a1, ref nuint a2);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_abin_cnt")]
    internal static partial nuint CountBinary(nint a0, uint a1);
    [LibraryImport(Library, EntryPoint = "ares_dns_rr_get_abin")]
    internal static partial nint GetBinaryAt(nint a0, uint a1, nuint a2, ref nuint a3);
}
