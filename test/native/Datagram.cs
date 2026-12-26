namespace tsonic.node_csharp;
using System;
using System.Threading.Tasks;
using static network_address;
using static network_socket;

internal static class Datagram
{
    public static async Task Main()
    {
        await DualStack(false);
        await DualStack(true);
        foreach (int family in new[] { 4, 6 })
        {
            using var source = socketOpen(family, true);
            using var target = socketOpen(family, true);
            var local = numericAddress(family == 4 ? "127.0.0.1" : "::1", 0, 0)!;
            socketBind(target, local);
            socketBind(source, local);
            var destination = socketName(target, false);
            for (int i = 0; i < 2; i++)
            {
                var waiting = socketReadable(source);
                if (!socketStart(source, destination)) await socketWritable(source);
                socketConnected(source);
                if (!socketSend(source, [7], null)) throw new Exception("send");
                await socketReadable(target).WaitAsync(TimeSpan.FromSeconds(2));
                if (packetData(socketReceive(target)!) is not [7]) throw new Exception("connected");
                socketDisconnect(source);
                if (OperatingSystem.IsLinux() && addressPort(socketName(source, false)) != 0)
                    throw new Exception("stale local port after disconnect");
                socketSend(source, [2], destination);
                await socketReadable(target).WaitAsync(TimeSpan.FromSeconds(2));
                var packet = socketReceive(target)!;
                if (addressPort(packetAddress(packet)) == 0) throw new Exception("missing sender port");
                if (addressPort(socketName(source, false)) != addressPort(packetAddress(packet)))
                    throw new Exception("local port differs from sender port");
                socketSend(target, [3], packetAddress(packet));
                await waiting.WaitAsync(TimeSpan.FromSeconds(2));
                if (packetData(socketReceive(source)!) is not [3]) throw new Exception("reply");
            }
        }
    }

    private static async Task DualStack(bool udp)
    {
        using var listener = socketOpen(6, udp);
        using var client = socketOpen(4, udp);
        socketBind(listener, numericAddress("::", 0, 0)!);
        var address = numericAddress("127.0.0.1", addressPort(socketName(listener, false)), 0)!;
        if (udp)
        {
            socketBind(client, numericAddress("127.0.0.1", 0, 0)!);
            socketSend(client, [123], address);
            await socketReadable(listener).WaitAsync(TimeSpan.FromSeconds(2));
            if (packetData(socketReceive(listener)!) is not [123]) throw new Exception("UDP dual stack");
        }
        else
        {
            socketListen(listener, 2);
            if (!socketStart(client, address)) await socketWritable(client);
            socketConnected(client);
            await socketReadable(listener).WaitAsync(TimeSpan.FromSeconds(2));
            using var peer = socketAccept(listener) ?? throw new Exception("TCP dual stack");
        }
    }
}
