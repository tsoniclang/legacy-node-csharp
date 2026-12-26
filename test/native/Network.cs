namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Threading.Tasks;
using static network_address;
using static network_socket;

internal static class Network
{
    static void Check(bool ok) { if (!ok) throw new Exception("network probe"); }
    static async Task Main()
    {
        if (numericAddress("127.1", 0, 0) != null || numericAddress("010.1.1.1", 0, 0) != null)
            throw new Exception("IPv4 shorthand");
        await Transport();
        await MissingEndpoint();
        await UnixPeer();
        await Reset();
        await Tls.Check();
        Pool.Probe();
        Console.WriteLine("Network probe passed");
    }

    private static async Task Transport()
    {
        var local = numericAddress("127.0.0.1", 0, 0)!;
        Check(addressText(numericAddress("::1", 3, 8)!) == "::1");
        var resolved = await resolveHost("localhost", 80, 4, false, 0);
        Check(resolved.Length > 0 && addressPort(resolved[0]) == 80);
        var service = await resolveService(resolved[0]);
        Check(service.Length == 2);
        using var server = socketOpen(4, false);
        socketReuse(server, true);
        socketBind(server, local);
        socketListen(server, 2);
        using var client = socketOpen(4, false);
        var listener = socketReadable(server);
        if (!socketStart(client, socketName(server, false))) await socketWritable(client);
        socketConnected(client);
        await listener;
        using var peer = socketAccept(server)!;
        Check(socketIdle(peer) && socketRead(peer, 16, false) == null);
        var ready = socketReadable(peer);
        Check(socketWrite(client, [1,2,3], 1) == 2);
        await ready;
        Check(socketRead(peer, 16, false) is [2,3]);
        socketEnd(client, false);
        await socketReadable(peer);
        Check(socketRead(peer, 16, false) is []);
        using var udp = socketOpen(4, true);
        socketBind(udp, local);
        using var sender = socketOpen(4, true);
        ready = socketReadable(udp);
        Check(socketSend(sender, [], socketName(udp, false)));
        await ready;
        Check(packetData(socketReceive(udp)!) is []);
        Invalid(() => socketTTL(udp, 0, false));
        Invalid(() => socketTTL(udp, 256, true));
        Invalid(() => socketMembership(udp, numericAddress("ff02::1", 0, 0)!, null, true));
        Invalid(() => socketMembership(udp, numericAddress("ff02::1", 0, 0)!, null, false));
        socketTTL(udp, 0, true);
        Unix();
    }

    private static async Task UnixPeer()
    {
        string suffix = Guid.NewGuid().ToString("N");
        string path = ".temp/s" + suffix[..8];
        string peer = ".temp/client-" + suffix;
        using var server = socketOpen(0, false);
        socketBind(server, unixAddress(path));
        socketListen(server, 2);
        Check(addressText(socketName(server, false)) == path);
        var ready = socketReadable(server);
        using var client = socketOpen(0, false);
        socketBind(client, unixAddress(peer));
        if (!socketStart(client, socketName(server, false))) await socketWritable(client);
        socketConnected(client);
        await ready;
        using var accepted = socketAccept(server)!;
        Check(addressText(socketName(accepted, true)) == peer);
    }

    private static async Task MissingEndpoint()
    {
        using var client = socketOpen(0, false);
        var address = unixAddress("./absent-" + Guid.NewGuid().ToString("N") + ".sock");
        try
        {
            if (!socketStart(client, address)) await socketWritable(client);
            socketConnected(client);
            throw new Exception("Connected to absent socket");
        }
        catch (IOException error) when (error.Message.StartsWith("ENOENT:")) { }
    }

    private static async Task Reset()
    {
        using var server = socketOpen(4, false);
        socketBind(server, numericAddress("127.0.0.1", 0, 0)!);
        socketListen(server, 1);
        using var client = socketOpen(4, false);
        if (!socketStart(client, socketName(server, false))) await socketWritable(client);
        socketConnected(client);
        await socketReadable(server);
        using var peer = socketAccept(server)!;
        var waiting = socketReadable(peer);
        socketReset(client);
        socketClose(client);
        await waiting;
        Check(socketRead(peer, 8, true) is []);
    }

    private static void Invalid(Action action)
    {
        try { action(); }
        catch (IOException ex) when (ex.Message.StartsWith("EINVAL:", StringComparison.Ordinal)) { return; }
        throw new Exception("Missing EINVAL");
    }

    private static void Unix()
    {
        using var unix = socketOpen(0, false);
        var path = Path.Join(".temp", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        socketBind(unix, unixAddress(path));
        File.Delete(path);
        File.WriteAllText(path, "replacement");
        socketClose(unix);
        Check(File.Exists(path));
        File.Delete(path);
        using var moved = socketOpen(0, false);
        Directory.CreateDirectory(path);
        socketBind(moved, unixAddress(Path.Join(path, "s")));
        Directory.Move(path, path + "-new");
        socketClose(moved);
        Directory.Delete(path + "-new");
    }
}
