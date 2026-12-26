namespace tsonic.node_csharp;
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

public static partial class @dns_native
{
    private static readonly string[] Errors = "ENODATA EFORMERR ESERVFAIL ENOTFOUND ENOTIMP EREFUSED EBADQUERY EBADNAME EBADFAMILY EBADRESP ECONNREFUSED ETIMEOUT EOF EFILE ENOMEM EDESTRUCTION EBADSTR EBADFLAGS ENONAME EBADHINTS ENOTINITIALIZED ELOADIPHLPAPI EADDRGETNETWORKPARAMS ECANCELLED ESERVICE ENOSERVER".Split(' ');
    private static void Check(int code)
    { if (code != 0) throw new InvalidOperationException($"{(code > 0 && code <= Errors.Length ? Errors[code - 1] : "EUNKNOWN")}: DNS query failed"); }
    private static byte[] Utf8(string text)
    { if (text.Contains('\0')) throw new ArgumentException("EINVAL: NUL in DNS name"); return Encoding.UTF8.GetBytes(text + "\0"); }
    public sealed class ResolverRef
    {
        internal readonly int Timeout, Tries;
        internal string[]? Servers;
        internal IPAddress? V4, V6;
        internal readonly List<WeakReference<Query>> Active = new();
        internal ResolverRef(int timeout, int tries) { Timeout = timeout; Tries = tries; }
        public string[] getServers()
        {
            using var channel = new Channel(this);
            nint pointer = DnsCares.GetServers(channel.Pointer);
            if (pointer == 0) return Array.Empty<string>();
            try
            {
                string csv = Marshal.PtrToStringUTF8(pointer) ?? "";
                return csv.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.EndsWith(":53", StringComparison.Ordinal) ? s[..^3].Trim('[', ']') : s).ToArray();
            }
            finally { DnsCares.FreeString(pointer); }
        }
        public void cancel()
        {
            foreach (var entry in Active)
                if (entry.TryGetTarget(out Query? query)) query.Cancel();
        }
    }
    internal sealed class Channel : IDisposable
    {
        internal nint Pointer;
        internal Channel(ResolverRef resolver, nint context = 0)
        {
            Check(DnsCares.Ensure());
            var options = new DnsCares.Options { Timeout = resolver.Timeout, Tries = resolver.Tries, EventSystem = 0 };
            nint channel = 0;
            int mask = 4 | (resolver.Timeout >= 0 ? 8192 : 0);
            if (context != 0)
            {
                unsafe { options.SocketCallback = (nint)(delegate* unmanaged[Cdecl]<nint, int, int, int, void>)&Interest; }
                options.SocketData = context;
                mask |= 1 << 9;
            }
            Check(DnsCares.Open(out channel, in options, mask));
            Pointer = channel;
            try
            {
                if (resolver.Servers is not null) Set(resolver.Servers);
                if (resolver.V4 is not null) DnsCares.SetIp4(Pointer, System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(resolver.V4.GetAddressBytes()));
                if (resolver.V6 is not null) { byte[] bytes = resolver.V6.GetAddressBytes(); DnsCares.SetIp6(Pointer, bytes); }
            }
            catch { Dispose(); throw; }
        }
        internal void Set(string[] servers)
        { byte[] csv = Utf8(string.Join(',', servers)); if (DnsCares.SetServers(Pointer, csv) != 0) throw new ArgumentException("ERR_INVALID_IP_ADDRESS: Invalid DNS server address"); }
        public void Dispose() { nint p = Pointer; Pointer = 0; if (p != 0) DnsCares.Destroy(p); }
    }
    public sealed class Query
    {
        internal readonly Dictionary<int, short> Sockets = [];
        internal readonly DescriptorWait Interrupt = new();
        internal Task Work = Task.CompletedTask;
        internal volatile bool Cancelled;
        internal int Status = -1;
        internal nint Answer;
        internal Exception? Failure;
        internal events_wake.NativeSignal? Wake;

        internal void Cancel()
        {
            if (Work.IsCompleted || Cancelled) return;
            Cancelled = true;
            Interrupt.Wake();
            if (Wake != null) events_wake.nativeWake(Wake);
            Wake = null;
        }

        ~Query()
        {
            if (Answer != 0) DnsCares.FreeRecord(Answer);
        }
    }

    [ThreadStatic] private static ResolverRef? current;
    [ThreadStatic] private static string? order;
    public static ResolverRef currentResolver() => current ??= new ResolverRef(-1, 4);
    public static string defaultOrder() => order ?? "verbatim";
    public static void setOrder(string value) => order = value;
    public static ResolverRef createResolverNative(int? timeout, uint? tries)
    {
        int n = timeout ?? -1; uint count = tries ?? 4;
        if (n < -1 || count is 0 or > int.MaxValue) throw new ArgumentException("ERR_OUT_OF_RANGE: Invalid timeout or tries");
        return new ResolverRef(n, (int)count);
    }
    public static void resolverSetLocalAddressNative(ResolverRef r, string ipv4, string? ipv6)
    {
        if (network_address.numericAddress(ipv4, 0, 0)?.Ip is not { AddressFamily: AddressFamily.InterNetwork } a ||
            network_address.numericAddress(ipv6 ?? "::", 0, 0)?.Ip is not { AddressFamily: AddressFamily.InterNetworkV6 } b)
            throw new ArgumentException("ERR_INVALID_ARG_VALUE: Invalid local address");
        r.V4 = a; r.V6 = b;
    }
    private static string Server(string entry)
    {
        static ArgumentException Invalid() => new("ERR_INVALID_IP_ADDRESS: Invalid DNS server address");
        if (entry.Length == 0 || entry.Contains('\0')) throw Invalid();
        string host = entry;
        string? port = null;
        if (entry[0] == '[')
        {
            int end = entry.IndexOf(']');
            if (end < 0) throw Invalid();
            host = entry[1..end];
            if (end + 1 < entry.Length)
            {
                if (entry[end + 1] != ':') throw Invalid();
                port = entry[(end + 2)..];
            }
        }
        else if (entry.IndexOf(':') >= 0 && entry.IndexOf(':') == entry.LastIndexOf(':'))
        {
            int split = entry.IndexOf(':');
            host = entry[..split];
            port = entry[(split + 1)..];
        }
        var address = network_address.numericAddress(host, 0, 0) ?? throw Invalid();
        if (entry[0] == '[' && network_address.addressFamily(address) != 6) throw Invalid();
        if (port == null) return host;
        if (port.Length == 0 || !port.All(char.IsAsciiDigit)) throw Invalid();
        if (!ushort.TryParse(port, out ushort number))
            throw new ArgumentException("ERR_SOCKET_BAD_PORT: Port must be in range 0 to 65535");
        if (number == 0) return host;
        return network_address.addressFamily(address) == 6 ? $"[{host}]:{number}" : $"{host}:{number}";
    }

    public static void resolverSetServersNative(ResolverRef resolver, ReadOnlySpan<string> servers)
    {
        string[] values = new string[servers.Length];
        for (int i = 0; i < servers.Length; i++) values[i] = Server(servers[i]);
        using var candidate = new Channel(resolver);
        candidate.Set(values);
        resolver.Servers = values;
    }
    private static string Reverse(string text)
    {
        if (network_address.numericAddress(text, 0, 0)?.Ip is not { } ip) throw new ArgumentException("EINVAL: Invalid IP address");
        byte[] b = ip.GetAddressBytes(); Array.Reverse(b);
        if (ip.AddressFamily == AddressFamily.InterNetwork) return string.Join('.', b) + ".in-addr.arpa";
        const string digits = "0123456789abcdef"; var result = new StringBuilder();
        foreach (byte v in b) result.Append(digits[v & 15]).Append('.').Append(digits[v >> 4]).Append('.');
        return result.Append("ip6.arpa").ToString();
    }
    // Only the pump calls c-ares while a request is in flight. The GCHandle
    // remains rooted through ares_destroy, including any destruction callback.
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void Interest(nint context, int fd, int read, int write)
    {
        var query = (Query)GCHandle.FromIntPtr(context).Target!;
        try
        {
            short events = (short)((read != 0 ? 1 : 0) | (write != 0 ? 4 : 0));
            if (events == 0) query.Sockets.Remove(fd);
            else query.Sockets[fd] = events;
        }
        catch (Exception e) { query.Failure = e; }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void Done(nint context, int status, nuint timeouts, nint response)
    {
        var query = (Query)GCHandle.FromIntPtr(context).Target!;
        query.Status = status;
        if (status != 0 || response == 0) return;
        query.Answer = DnsCares.Duplicate(response);
        if (query.Answer == 0) query.Status = 15;
    }

    private static int NextTimeout(nint channel)
    {
        Span<long> interval = stackalloc long[2];
        interval[0] = interval[1] = 0;
        if (DnsCares.Timeout(channel, 0, interval) == 0)
            throw new InvalidOperationException("EBADRESP: No pending DNS request");
        return (int)Math.Clamp(interval[0] * 1000 + (interval[1] + 999) / 1000, 0, int.MaxValue);
    }

    public static Query beginQuery(ResolverRef resolver, string name, int kind)
    {
        byte[] bytes = Utf8(kind == 0 ? Reverse(name) : name);
        var stop = SynchronizationContext.Current is IServiceProvider services &&
            services.GetService(typeof(CancellationToken)) is CancellationToken token ? token : default;
        var q = new Query();
        var handle = GCHandle.Alloc(q);
        Channel? owner = null;
        try
        {
            var context = GCHandle.ToIntPtr(handle);
            owner = new Channel(resolver, context);
            unsafe { Check(DnsCares.Query(owner.Pointer, bytes, 1, kind == 0 ? 12 : kind, &Done, context, null)); }
            resolver.Active.RemoveAll(x => !x.TryGetTarget(out var item) || item.Work.IsCompleted);
            resolver.Active.Add(new(q));
            q.Work = Pump(q, owner, handle, stop);
            return q;
        }
        catch
        {
            owner?.Dispose();
            handle.Free();
            throw;
        }
    }

    public static bool complete(Query q) => q.Work.IsCompleted;
    public static void listenForCancel(Query q, events_wake.NativeSignal signal) => q.Wake = signal;
    // Slot zero waits for the combined descriptor and timeout operation.
    public static uint interestCount(Query q) => 0;
    public static Task readiness(Query q, uint index) => q.Work;
    public static void advance(Query q, uint index) => q.Wake = null;
    public static void checkAnswer(Query q)
    {
        if (q.Cancelled) Check(24);
        if (q.Failure != null) throw q.Failure;
        Check(q.Status);
        if (q.Answer == 0) throw new InvalidOperationException("ENODATA: No records in DNS answer");
    }
    private static nint Record(Query q, uint i)
    { checkAnswer(q); nint r = DnsCares.Record(q.Answer, 1, i); return r != 0 ? r : throw new InvalidOperationException("EBADRESP: Missing DNS record"); }
    private static T Field<T>(Query q, uint index, Func<nint, T> get)
    {
        try { return get(Record(q, index)); }
        finally { GC.KeepAlive(q); }
    }

    public static uint answerCount(Query q)
    {
        checkAnswer(q);
        try { return checked((uint)DnsCares.Count(q.Answer, 1)); }
        finally { GC.KeepAlive(q); }
    }
    public static uint answerKind(Query q, uint i) => Field(q, i, static rr => DnsCares.Kind(rr));
    public static uint answerTtl(Query q, uint i) => Field(q, i, static rr => DnsCares.Ttl(rr));
    public static uint answerNumber(Query q, uint i, uint key) => Field(q, i, rr =>
    {
        uint kind = DnsCares.Kind(rr), field = kind * 100 + key;
        return kind == 6 ? DnsCares.Get32(rr, field) : kind is 52 or 257 ? DnsCares.Get8(rr, field) : DnsCares.Get16(rr, field);
    });
    private static byte[] Binary(nint rr, uint key, nuint? i = null)
    {
        nuint n = 0;
        // Missing records can return null without writing a length. Preserve zero in that case.
        nint p = i is null ? DnsCares.GetBinary(rr, key, ref n) : DnsCares.GetBinaryAt(rr, key, i.Value, ref n);
        if (p == 0 && n != 0) throw new InvalidOperationException("EBADRESP: Missing DNS data");
        unsafe { return new ReadOnlySpan<byte>((void*)p, checked((int)n)).ToArray(); }
    }
    public static string answerText(Query q, uint i, uint key) => Field(q, i, rr =>
    {
        uint field = DnsCares.Kind(rr) * 100 + key;
        return field == 25703 ? Encoding.UTF8.GetString(Binary(rr, field)) : Marshal.PtrToStringUTF8(DnsCares.GetString(rr, field)) ?? "";
    });
    public static string answerAddress(Query q, uint i) => Field(q, i, static rr =>
    {
        uint kind = DnsCares.Kind(rr);
        nint p = kind == 1 ? DnsCares.GetAddr(rr, 101) : DnsCares.GetAddr6(rr, 2801);
        if (p == 0 || (kind != 1 && kind != 28)) throw new InvalidOperationException("EBADRESP: Invalid DNS address");
        unsafe { return new IPAddress(new ReadOnlySpan<byte>((void*)p, kind == 1 ? 4 : 16)).ToString(); }
    });
    public static string[] answerEntries(Query q, uint i) => Field(q, i, static rr =>
    {
        var items = new string[checked((int)DnsCares.CountBinary(rr, 1601))];
        for (int j = 0; j < items.Length; j++) items[j] = Encoding.UTF8.GetString(Binary(rr, 1601, (nuint)j));
        return items;
    });
    public static byte[] answerBytes(Query q, uint i) => Field(q, i, static rr => Binary(rr, 5204));
}
