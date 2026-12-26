namespace tsonic.node_csharp;
using System;
using System.Net;
using System.Net.Sockets;
using static network_address;

public static partial class network_socket
{
    private static void Option(Action apply)
    {
        try { apply(); }
        catch (SocketException error) { throw HostError.Socket(error); }
        catch (ArgumentException) { throw HostError.Failure(22, "setsockopt"); }
        catch (OverflowException) { throw HostError.Failure(22, "setsockopt"); }
    }

    public static void socketReuse(NativeSocket sock, bool reusePort) => Option(() =>
    {
        bool mac = OperatingSystem.IsMacOS();
        int level = mac ? 0xffff : 1;
        // .NET maps ReuseAddress onto both flags on Unix. They are distinct here.
        sock.Raw.SetRawSocketOption(level, mac ? 4 : 2, BitConverter.GetBytes(1));
        if (reusePort) sock.Raw.SetRawSocketOption(level, mac ? 0x200 : 15, BitConverter.GetBytes(1));
    });

    public static void socketOnlyV6(NativeSocket sock, bool enabled) => Option(() => sock.Raw.DualMode = !enabled);
    public static void socketNoDelay(NativeSocket sock, bool enabled) => Option(() =>
    {
        if (sock.Raw.AddressFamily != AddressFamily.Unix) sock.Raw.NoDelay = enabled;
    });

    public static void socketKeepAlive(NativeSocket sock, bool enabled, uint milliseconds) => Option(() =>
    {
        var socket = sock.Raw;
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, enabled);
        if (!enabled || milliseconds < 1000) return;
        socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, (int)(milliseconds / 1000));
        socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 1);
        socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 10);
    });

    public static void socketReset(NativeSocket sock) => Option(() => sock.Raw.LingerState = new(true, 0));
    public static void socketSetBuffer(NativeSocket sock, bool send, uint size) => Option(() =>
    {
        if (send) sock.Raw.SendBufferSize = checked((int)size);
        else sock.Raw.ReceiveBufferSize = checked((int)size);
    });

    public static uint socketGetBuffer(NativeSocket sock, bool send)
    {
        try { return (uint)(send ? sock.Raw.SendBufferSize : sock.Raw.ReceiveBufferSize); }
        catch (SocketException error) { throw HostError.Socket(error); }
    }

    public static void socketTTL(NativeSocket sock, uint ttl, bool multicast) => Option(() =>
    {
        if (ttl > 255 || !multicast && ttl == 0) throw HostError.Failure(22, "setsockopt");
        if (!multicast) sock.Raw.Ttl = checked((short)ttl);
        else sock.Raw.SetSocketOption(sock.Raw.AddressFamily == AddressFamily.InterNetworkV6 ?
            SocketOptionLevel.IPv6 : SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, checked((int)ttl));
    });

    public static void socketFlag(NativeSocket sock, bool broadcast, bool enabled) => Option(() =>
    {
        if (broadcast) sock.Raw.EnableBroadcast = enabled;
        else sock.Raw.MulticastLoopback = enabled;
    });

    public static void socketMembership(NativeSocket sock, NativeAddress group, NativeAddress? local, bool add) => Option(() =>
    {
        if (group.Ip.AddressFamily != sock.Raw.AddressFamily ||
            (local != null && local.Ip.AddressFamily != sock.Raw.AddressFamily))
            throw HostError.Failure(22, "setsockopt");
        var option = add ? SocketOptionName.AddMembership : SocketOptionName.DropMembership;
        if (addressFamily(group) == 4)
            sock.Raw.SetSocketOption(SocketOptionLevel.IP, option,
                new MulticastOption(group.Ip, local?.Ip ?? IPAddress.Any));
        else sock.Raw.SetSocketOption(SocketOptionLevel.IPv6, option,
            new IPv6MulticastOption(group.Ip, (local ?? group).Ip.ScopeId));
    });

    public sealed class NativePacket
    {
        internal readonly NativeAddress Source;
        internal readonly byte[] Bytes;
        internal NativePacket(EndPoint source, byte[] data) { Source = new(source); Bytes = data; }
    }

    public static NativeAddress packetAddress(NativePacket packet) => packet.Source;
    public static byte[] packetData(NativePacket packet) => (byte[])packet.Bytes.Clone();

    public static NativePacket? socketReceive(NativeSocket sock)
    {
        var socket = sock.Raw;
        if (!socket.Poll(0, SelectMode.SelectRead)) return null;
        EndPoint source = new IPEndPoint(socket.AddressFamily == AddressFamily.InterNetworkV6
            ? IPAddress.IPv6Any : IPAddress.Any, 0);
        var rented = System.Buffers.ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            int n = socket.ReceiveFrom(rented, ref source);
            return new(source, rented.AsSpan(0, n).ToArray());
        }
        catch (SocketException e) when (Busy(e)) { return null; }
        catch (SocketException e) { throw HostError.Socket(e); }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(rented); }
    }

    public static bool socketSend(NativeSocket sock, ReadOnlySpan<byte> bytes, NativeAddress? destination)
    {
        try
        {
            if (sock.Sending is { } pending)
            {
                if (!pending.IsCompleted) return false;
                sock.Sending = null;
                _ = pending.GetAwaiter().GetResult();
                return true;
            }
            if (destination == null) sock.Raw.Send(bytes);
            else sock.Raw.SendTo(bytes, destination.Point);
            return true;
        }
        catch (SocketException e) when (Busy(e))
        {
            var copy = bytes.ToArray().AsMemory();
            sock.Sending = destination == null ? sock.Raw.SendAsync(copy, SocketFlags.None).AsTask()
                : sock.Raw.SendToAsync(copy, SocketFlags.None, destination.Point).AsTask();
            return false;
        }
        catch (SocketException e) { throw HostError.Socket(e); }
    }
}
