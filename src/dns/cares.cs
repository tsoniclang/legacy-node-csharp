using System;
using System.Runtime.InteropServices;

internal static unsafe class DnsCares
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
    private static readonly nint Library = NativeLibrary.Load(OperatingSystem.IsMacOS() ? "libcares.2.dylib" : "libcares.so.2");
    private static nint Symbol(string name) => NativeLibrary.GetExport(Library, name);
    internal static readonly delegate* unmanaged[Cdecl]<int,int> Init = (delegate* unmanaged[Cdecl]<int,int>)Symbol("ares_library_init");
    internal static readonly delegate* unmanaged[Cdecl]<nint*,Options*,int,int> Open = (delegate* unmanaged[Cdecl]<nint*,Options*,int,int>)Symbol("ares_init_options");
    internal static readonly delegate* unmanaged[Cdecl]<nint,void> Destroy = (delegate* unmanaged[Cdecl]<nint,void>)Symbol("ares_destroy");
    internal static readonly delegate* unmanaged[Cdecl]<nint,int,int,void> Process =
        (delegate* unmanaged[Cdecl]<nint,int,int,void>)Symbol("ares_process_fd");
    internal static readonly delegate* unmanaged[Cdecl]<nint,nint,long*,nint> Timeout =
        (delegate* unmanaged[Cdecl]<nint,nint,long*,nint>)Symbol("ares_timeout");
    internal static readonly delegate* unmanaged[Cdecl]<nint,byte*,int> SetServers = (delegate* unmanaged[Cdecl]<nint,byte*,int>)Symbol("ares_set_servers_csv");
    internal static readonly delegate* unmanaged[Cdecl]<nint,nint> GetServers = (delegate* unmanaged[Cdecl]<nint,nint>)Symbol("ares_get_servers_csv");
    internal static readonly delegate* unmanaged[Cdecl]<nint,void> FreeString = (delegate* unmanaged[Cdecl]<nint,void>)Symbol("ares_free_string");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,void> SetIp4 = (delegate* unmanaged[Cdecl]<nint,uint,void>)Symbol("ares_set_local_ip4");
    internal static readonly delegate* unmanaged[Cdecl]<nint,byte*,void> SetIp6 = (delegate* unmanaged[Cdecl]<nint,byte*,void>)Symbol("ares_set_local_ip6");
    internal static readonly delegate* unmanaged[Cdecl]<nint,byte*,int,int,delegate* unmanaged[Cdecl]<nint,int,nuint,nint,void>,nint,ushort*,int> Query = (delegate* unmanaged[Cdecl]<nint,byte*,int,int,delegate* unmanaged[Cdecl]<nint,int,nuint,nint,void>,nint,ushort*,int>)Symbol("ares_query_dnsrec");
    internal static readonly delegate* unmanaged[Cdecl]<nint,nint> Duplicate = (delegate* unmanaged[Cdecl]<nint,nint>)Symbol("ares_dns_record_duplicate");
    internal static readonly delegate* unmanaged[Cdecl]<nint,void> FreeRecord = (delegate* unmanaged[Cdecl]<nint,void>)Symbol("ares_dns_record_destroy");
    internal static readonly delegate* unmanaged[Cdecl]<nint,int,nuint> Count = (delegate* unmanaged[Cdecl]<nint,int,nuint>)Symbol("ares_dns_record_rr_cnt");
    internal static readonly delegate* unmanaged[Cdecl]<nint,int,nuint,nint> Record = (delegate* unmanaged[Cdecl]<nint,int,nuint,nint>)Symbol("ares_dns_record_rr_get_const");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint> Kind = (delegate* unmanaged[Cdecl]<nint,uint>)Symbol("ares_dns_rr_get_type");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint> Ttl = (delegate* unmanaged[Cdecl]<nint,uint>)Symbol("ares_dns_rr_get_ttl");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,byte> Get8 = (delegate* unmanaged[Cdecl]<nint,uint,byte>)Symbol("ares_dns_rr_get_u8");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,ushort> Get16 = (delegate* unmanaged[Cdecl]<nint,uint,ushort>)Symbol("ares_dns_rr_get_u16");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,uint> Get32 = (delegate* unmanaged[Cdecl]<nint,uint,uint>)Symbol("ares_dns_rr_get_u32");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,nint> GetString = (delegate* unmanaged[Cdecl]<nint,uint,nint>)Symbol("ares_dns_rr_get_str");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,nint> GetAddr = (delegate* unmanaged[Cdecl]<nint,uint,nint>)Symbol("ares_dns_rr_get_addr");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,nint> GetAddr6 = (delegate* unmanaged[Cdecl]<nint,uint,nint>)Symbol("ares_dns_rr_get_addr6");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,nuint*,nint> GetBinary = (delegate* unmanaged[Cdecl]<nint,uint,nuint*,nint>)Symbol("ares_dns_rr_get_bin");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,nuint> CountBinary = (delegate* unmanaged[Cdecl]<nint,uint,nuint>)Symbol("ares_dns_rr_get_abin_cnt");
    internal static readonly delegate* unmanaged[Cdecl]<nint,uint,nuint,nuint*,nint> GetBinaryAt = (delegate* unmanaged[Cdecl]<nint,uint,nuint,nuint*,nint>)Symbol("ares_dns_rr_get_abin");
}
