namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

public static partial class network_address
{
    public sealed class NativeAddress
    {
        internal EndPoint Point { get; }
        internal NativeAddress(EndPoint point) => Point = point;
        internal IPAddress Ip => ((IPEndPoint)Point).Address;
    }

    private static bool Mac => OperatingSystem.IsMacOS();
    private static int V6 => Mac ? 30 : 10;

    public static int addressFamily(NativeAddress address) => address.Point.AddressFamily switch
    {
        AddressFamily.InterNetwork => 4,
        AddressFamily.InterNetworkV6 => 6,
        _ => 0
    };

    public static ushort addressPort(NativeAddress address) =>
        address.Point is IPEndPoint ip ? (ushort)ip.Port : (ushort)0;

    public static string addressText(NativeAddress address)
    {
        if (address.Point is IPEndPoint ip)
            return new IPAddress(ip.Address.GetAddressBytes()).ToString();
        var path = address.Point.Serialize();
        var bytes = path.Buffer.Span[2..path.Size];
        if (!bytes.IsEmpty && bytes[0] != 0 && bytes[^1] == 0) bytes = bytes[..^1];
        return Encoding.UTF8.GetString(bytes);
    }

    public static NativeAddress unixAddress(string path)
    {
        if (path.Length == 0) throw new IOException("EINVAL: Empty socket path");
        if (Mac && path[0] == 0) throw new IOException("EAFNOSUPPORT: Abstract Unix sockets require Linux");
        if (path[0] != 0 && path.Contains('\0')) throw new IOException("ERR_INVALID_ARG_VALUE: NUL in socket path");
        if (Encoding.UTF8.GetByteCount(path) + (path[0] == 0 ? 0 : 1) > (Mac ? 104 : 108))
            throw new IOException("ENAMETOOLONG: Unix socket path is too long");
        return new(new UnixDomainSocketEndPoint(path));
    }

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial uint if_nametoindex(string name);

    public static uint scopeIndex(string zone)
    {
        CheckName(zone);
        uint index = if_nametoindex(zone);
        return index != 0 ? index : throw new IOException("ENODEV: Unknown network interface");
    }

    private static void CheckName(string name)
    {
        if (name.Contains('\0')) throw new IOException("ERR_INVALID_ARG_VALUE: NUL in network name");
    }

    public static NativeAddress? numericAddress(string host, ushort port, uint scope)
    {
        CheckName(host);
        if (host.Contains('%') || host.StartsWith('[') || !IPAddress.TryParse(host, out var ip)) return null;
        // IPAddress.TryParse also permits abbreviated IPv4, octal and hex spellings.
        if (ip.AddressFamily == AddressFamily.InterNetwork && (scope != 0 || ip.ToString() != host)) return null;
        if (scope != 0) ip.ScopeId = scope;
        return new(new IPEndPoint(ip, port));
    }

    // getaddrinfo preserves hints and result order. Darwin swaps ai_addr and ai_canonname.
    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        internal int Flags, Family, Type, Protocol;
        internal uint Length;
        internal unsafe byte* First;
        internal unsafe byte* Second;
        internal unsafe Info* Next;
    }

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private unsafe static partial int getaddrinfo(string host, string service, in Info hints, Info** head);
    [LibraryImport("libc")]
    private unsafe static partial void freeaddrinfo(Info* head);
    [LibraryImport("libc", SetLastError = true)]
    private static partial int getnameinfo(ReadOnlySpan<byte> addr, uint length, Span<byte> host, uint hlen, Span<byte> service,
        uint slen, int flags);
    [LibraryImport("libc")]
    private static partial nint gai_strerror(int error);

    private static void Check(int rc, string call)
    {
        if (rc == 0) return;
        if (rc == (Mac ? 11 : -11)) throw HostError.Failure(Marshal.GetLastPInvokeError(), call);
        string[] names = Mac
            ? ["ADDRFAMILY","AGAIN","BADFLAGS","FAIL","FAMILY","MEMORY","NODATA","NONAME",
                "SERVICE","SOCKTYPE","SYSTEM","BADHINTS","PROTOCOL","OVERFLOW"]
            : ["BADFLAGS","NONAME","AGAIN","FAIL","NODATA","FAMILY","SOCKTYPE","SERVICE",
                "ADDRFAMILY","MEMORY","SYSTEM","OVERFLOW"];
        int index = (Mac ? rc : -rc) - 1;
        string label = (uint)index < names.Length ? names[index] : rc.ToString(CultureInfo.InvariantCulture);
        string code = label is "NONAME" or "NODATA" ? "ENOTFOUND" : "EAI_" + label;
        throw new IOException($"{code}: {call} {Marshal.PtrToStringUTF8(gai_strerror(rc))}");
    }

    private static NativeAddress[] Lookup(string host, ushort port, int family, bool datagram, int flags)
    {
        CheckName(host);
        var hints = new Info
        {
            Family = family == 6 ? V6 : family == 4 ? 2 : 0,
            Type = datagram ? 2 : 1,
            Flags = Mac ? 4096 | (flags & 7) | ((flags & 8) << 8) | ((flags & 16) << 4) | ((flags & 32) << 5)
                        : flags | 1024
        };
        // The returned list belongs to libc until freeaddrinfo.
        unsafe
        {
            Info* head = null;
            Check(getaddrinfo(host, port.ToString(CultureInfo.InvariantCulture), in hints, &head), "getaddrinfo");
            try
            {
                List<NativeAddress> result = [];
                for (var item = head; item != null; item = item->Next)
                {
                    var addr = Mac ? item->Second : item->First;
                    if (addr == null) continue;
                    if (item->Family == 2 && item->Length >= 16)
                        result.Add(new(new IPEndPoint(new IPAddress(new ReadOnlySpan<byte>(addr + 4, 4)), port)));
                    if (item->Family == V6 && item->Length >= 28)
                    {
                        var ip = new IPAddress(new ReadOnlySpan<byte>(addr + 8, 16), *(uint*)(addr + 24));
                        result.Add(new(new IPEndPoint(ip, port)));
                    }
                }
                return result.ToArray();
            }
            finally { if (head != null) freeaddrinfo(head); }
        }
    }

    public static Task<NativeAddress[]> resolveHost(string host, ushort port, int family, bool datagram, int flags) =>
        Task.Run(() => Lookup(host, port, family, datagram, flags));

    public static Task<string[]> resolveService(NativeAddress address) => Task.Run(() =>
    {
        var addr = address.Point.Serialize();
        Span<byte> host = stackalloc byte[1025];
        Span<byte> service = stackalloc byte[64];
        Check(getnameinfo(addr.Buffer.Span, (uint)addr.Size, host, 1025, service, 64, Mac ? 4 : 8), "getnameinfo");
        return new[] { Encoding.UTF8.GetString(host[..host.IndexOf((byte)0)]),
            Encoding.UTF8.GetString(service[..service.IndexOf((byte)0)]) };
    });
}
