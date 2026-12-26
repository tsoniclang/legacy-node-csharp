using System;
using System.Threading.Tasks;
using D = dns_native;
public static class DnsProbe
{
    public static async Task Main()
    {
        var resolver = D.createResolverNative(1000, 1);
        using var sink = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        string address = sink.Client.LocalEndPoint!.ToString()!;
        D.resolverSetServersNative(resolver, [address]);
        var servers = resolver.getServers();
        if (servers.Length != 1 || servers[0] != address) throw new Exception("server list");
        var query = D.beginQuery(resolver, "example.invalid", 1);
        var wait = D.readiness(query, 0);
        resolver.cancel();
        await wait;
        if (!D.complete(query)) throw new Exception("cancel completion");
        try { D.checkAnswer(query); throw new Exception("cancel accepted"); }
        catch (InvalidOperationException e) when (e.Message.StartsWith("ECANCELLED")) { }
    }
}
