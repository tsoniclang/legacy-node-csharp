namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using static network_address;

public static partial class network_socket
{
    public sealed class NativeSocket : IDisposable
    {
        private Socket? socket;
        private readonly CancellationTokenRegistration ending;
        internal Socket Raw => socket ?? throw new IOException("EBADF: Socket is closed");
        internal bool Closed => socket == null;
        internal Task? Connecting;
        internal Task<int>? Sending;
        internal bool Listener;
        internal NativeAddress? DatagramPeer;
        internal SocketException? ReadFailure;
        internal Socket? Accepted;
        internal IDisposable? Transport { get; set; }
        internal BoundPath? Bound;

        internal NativeSocket(Socket value)
        {
            socket = value;
            try
            {
                value.Blocking = false;
                if (SynchronizationContext.Current is IServiceProvider services &&
                    services.GetService(typeof(CancellationToken)) is CancellationToken end)
                    ending = end.Register(Dispose);
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            var value = Interlocked.Exchange(ref socket, null);
            if (value == null) return;
            ending.Unregister();
            value.Dispose();
            Accepted?.Dispose();
            Transport?.Dispose();
            Bound?.Release();
        }
    }

    internal static bool Busy(SocketException error) =>
        error.SocketErrorCode is SocketError.WouldBlock or SocketError.IOPending or SocketError.InProgress;
    private static bool Gone(SocketException error) =>
        error.SocketErrorCode is SocketError.ConnectionReset or SocketError.NotConnected;

    public static NativeSocket socketOpen(int family, bool datagram)
    {
        try
        {
            var domain = family switch { 4 => AddressFamily.InterNetwork, 6 => AddressFamily.InterNetworkV6,
                _ => AddressFamily.Unix };
            var socket = new Socket(domain, datagram ? SocketType.Dgram : SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                if (family == 6 && Socket.OSSupportsIPv4) socket.DualMode = true;
                return new(socket);
            }
            catch { socket.Dispose(); throw; }
        }
        catch (SocketException e) { throw HostError.Socket(e); }
    }

    public static bool socketClosed(NativeSocket sock) => sock.Closed;
    public static void socketClose(NativeSocket sock) => sock.Dispose();
    public static bool socketIdle(NativeSocket sock)
    {
        if (sock.Closed) return false;
        try { return !sock.Raw.Poll(0, SelectMode.SelectRead) && !sock.Raw.Poll(0, SelectMode.SelectError); }
        catch (SocketException) { return false; }
    }

    public static void socketBind(NativeSocket sock, NativeAddress address)
    {
        try
        {
            if (address.Point is UnixDomainSocketEndPoint path && addressText(address) is [not '\0', ..] name)
            {
                var bound = new BoundPath(path, name);
                try
                {
                    sock.Raw.Bind(bound);
                    bound.Remember();
                    sock.Bound = bound;
                }
                catch { bound.Release(); throw; }
            }
            else sock.Raw.Bind(address.Point);
        }
        catch (SocketException e) { throw HostError.Socket(e); }
    }

    public static NativeAddress socketName(NativeSocket sock, bool peer)
    {
        Socket socket = sock.Raw;
        if (socket.SocketType == SocketType.Dgram)
            return peer ? sock.DatagramPeer ?? throw new IOException("ENOTCONN: No socket address")
                        : DatagramLocal(socket);
        return new((peer ? socket.RemoteEndPoint : socket.LocalEndPoint)
            ?? throw new IOException("ENOTCONN: No socket address"));
    }

    [LibraryImport("libc", EntryPoint = "getsockname", SetLastError = true)]
    private static unsafe partial int LocalName(SafeSocketHandle fd, byte* address, ref uint size);
    [LibraryImport("libc", EntryPoint = "getpeername", SetLastError = true)]
    private static unsafe partial int PeerName(SafeSocketHandle fd, byte* address, ref uint size);

    // A raw disconnect can unbind the port without invalidating Socket.LocalEndPoint.
    private static unsafe NativeAddress DatagramLocal(Socket socket)
    {
        IPEndPoint template = socket.AddressFamily == AddressFamily.InterNetworkV6
            ? new(IPAddress.IPv6Any, 0) : new(IPAddress.Any, 0);
        SocketAddress address = template.Serialize();
        uint size = (uint)address.Size;
        fixed (byte* data = address.Buffer.Span)
            if (LocalName(socket.SafeHandle, data, ref size) != 0)
                throw HostError.Failure(Marshal.GetLastPInvokeError(), "getsockname");
        address.Size = checked((int)size);
        return new(template.Create(address));
    }

    public static void socketListen(NativeSocket sock, int backlog)
    {
        try
        {
            sock.Raw.Listen(backlog);
            sock.Listener = true;
        }
        catch (SocketException e) { throw HostError.Socket(e); }
    }

    private static bool RetryAccept(SocketException e) =>
        e.SocketErrorCode is SocketError.ConnectionAborted or SocketError.Interrupted ||
        HostError.Name(e.NativeErrorCode) == "EPROTO";

    public static NativeSocket? socketAccept(NativeSocket sock)
    {
        if (Interlocked.Exchange(ref sock.Accepted, null) is { } ready) return new(ready);
        while (true)
        {
            try { return new(sock.Raw.Accept()); }
            catch (SocketException e) when (RetryAccept(e)) { }
            catch (SocketException e) when (Busy(e)) { return null; }
            catch (SocketException e) { throw HostError.Socket(e); }
        }
    }

    public static bool socketStart(NativeSocket sock, NativeAddress address)
    {
        try
        {
            if (sock.Raw.SocketType == SocketType.Dgram)
            {
                DatagramConnect(sock, address);
                return true;
            }
            var task = ConnectStream(sock.Raw, address.Point);
            if (task.IsCompletedSuccessfully) return true;
            sock.Connecting = task;
            return false;
        }
        catch (SocketException e) { throw HostError.Socket(e); }
    }

    private static async Task ConnectStream(Socket socket, EndPoint address)
    {
        try { await socket.ConnectAsync(address).ConfigureAwait(false); }
        catch (SocketException e) when (address is UnixDomainSocketEndPoint &&
            e.SocketErrorCode == SocketError.AddressNotAvailable)
        {
            // Socket maps ENOENT to AddressNotAvailable for a missing Unix endpoint.
            throw HostError.Failure(2, "connect");
        }
        catch (SocketException e) { throw HostError.Socket(e); }
    }

    public static void socketConnected(NativeSocket sock)
    {
        var task = sock.Connecting;
        sock.Connecting = null;
        task?.GetAwaiter().GetResult();
    }

    // Disconnect(true) replaces the descriptor and cancels a pending receive.
    // Use the datagram address family change on the existing descriptor instead.
    [LibraryImport("libc", EntryPoint = "connect", SetLastError = true)]
    private static unsafe partial int Connect(SafeSocketHandle fd, byte* address, uint size);
    private static unsafe void DatagramConnect(NativeSocket sock, NativeAddress? peer)
    {
        var fd = sock.Raw.SafeHandle;
        var address = peer?.Point.Serialize() ?? new SocketAddress(AddressFamily.Unspecified, 16);
        fixed (byte* data = address.Buffer.Span)
        {
            if (peer is null && OperatingSystem.IsMacOS()) data[0] = (byte)address.Size;
            if (Connect(fd, data, (uint)address.Size) != 0)
            {
                int error = Marshal.GetLastPInvokeError();
                // Darwin can detach the peer and still report a family error.
                uint size = (uint)address.Size;
                if (peer is not null || !OperatingSystem.IsMacOS() || error is not (47 or 22) ||
                    PeerName(fd, data, ref size) == 0 || Marshal.GetLastPInvokeError() != 57)
                    throw HostError.Failure(error, "connect");
            }
        }
        sock.DatagramPeer = peer;
    }
    public static void socketDisconnect(NativeSocket sock) => DatagramConnect(sock, null);
    public static void socketEnd(NativeSocket sock, bool closing)
    {
        try { sock.Raw.Shutdown(SocketShutdown.Send); }
        catch (SocketException e) when (closing && Gone(e)) { }
        catch (SocketException e) { throw HostError.Socket(e); }
    }

    public static async Task socketDelay(uint milliseconds)
    {
        if (milliseconds == 0) { await Task.Yield(); return; }
        while (milliseconds > int.MaxValue)
        {
            await Task.Delay(int.MaxValue).ConfigureAwait(false);
            milliseconds -= int.MaxValue;
        }
        await Task.Delay((int)milliseconds).ConfigureAwait(false);
    }

    public static async Task socketReadable(NativeSocket sock)
    {
        try
        {
            var socket = sock.Raw;
            if (sock.Listener)
            {
                if (sock.Accepted != null) return;
                Socket accepted;
                while (true)
                {
                    try { accepted = await socket.AcceptAsync(); break; }
                    catch (SocketException e) when (RetryAccept(e)) { }
                }
                if (sock.Closed || Interlocked.CompareExchange(ref sock.Accepted, accepted, null) != null)
                    accepted.Dispose();
                return;
            }
            // Peeking one byte also wakes on a zero-length datagram without consuming it.
            if (sock.ReadFailure == null && !socket.Poll(0, SelectMode.SelectRead))
            {
                try { await socket.ReceiveAsync(new byte[1].AsMemory(), SocketFlags.Peek).ConfigureAwait(false); }
                // A peek can consume a reset. Save it for the read, which knows whether we are closing.
                catch (SocketException error) when (socket.SocketType == SocketType.Stream && Gone(error))
                {
                    sock.ReadFailure = error;
                }
            }
        }
        catch (SocketException e) { throw HostError.Socket(e); }
    }

    public static async Task socketWritable(NativeSocket sock)
    {
        try
        {
            if (sock.Connecting is { } connection) await connection.ConfigureAwait(false);
            else if (sock.Sending is { } send) await send.ConfigureAwait(false);
        }
        catch (SocketException error) { throw HostError.Socket(error); }
    }

    // The portable writer retries with the same offset after socketWritable.
    // Acknowledge the async send only on that retry. End cannot overtake it.
    private static uint CompleteSend(NativeSocket sock)
    {
        var pending = sock.Sending!;
        if (!pending.IsCompleted) return 0;
        sock.Sending = null;
        return checked((uint)pending.GetAwaiter().GetResult());
    }

    public static byte[]? socketRead(NativeSocket sock, uint count, bool closing)
    {
        var socket = sock.Raw;
        if (Interlocked.Exchange(ref sock.ReadFailure, null) is { } failure)
        {
            if (closing && Gone(failure)) return [];
            throw HostError.Socket(failure);
        }
        if (!socket.Poll(0, SelectMode.SelectRead)) return null;
        var bytes = GC.AllocateUninitializedArray<byte>(checked((int)count));
        try
        {
            int n = socket.Receive(bytes);
            Array.Resize(ref bytes, n);
            return bytes;
        }
        catch (SocketException e) when (Busy(e)) { return null; }
        catch (SocketException e) when (closing && Gone(e)) { return []; }
        catch (SocketException e) { throw HostError.Socket(e); }
    }

    public static uint socketWrite(NativeSocket sock, ReadOnlySpan<byte> data, uint offset)
    {
        if (offset > data.Length) throw new IOException("ERR_OUT_OF_RANGE: Offset exceeds byte count");
        if (offset == data.Length) return 0;
        try
        {
            if (sock.Sending != null) return CompleteSend(sock);
            int n = sock.Raw.Send(data[(int)offset..]);
            return n != 0 ? (uint)n : throw new IOException("EPIPE: Write returned zero");
        }
        catch (SocketException e) when (Busy(e))
        {
            var rest = data[(int)offset..];
            var copy = rest[..Math.Min(rest.Length, 65536)].ToArray();
            sock.Sending = sock.Raw.SendAsync(copy.AsMemory(), SocketFlags.None).AsTask();
            return 0;
        }
        catch (SocketException e) { throw HostError.Socket(e); }
    }
}
