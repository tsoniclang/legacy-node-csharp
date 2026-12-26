namespace tsonic.node_csharp;
using System;
using System.Threading.Tasks;
using D = dns_native;
using System.Threading;
public sealed class DnsProbe : SynchronizationContext, IServiceProvider
{
    private readonly CancellationTokenSource ending = new();
    public object GetService(Type type) => ending.Token;
    public static async Task Main()
    {
        var loop = new DnsProbe();
        SetSynchronizationContext(loop);
        try { await Check().ConfigureAwait(false); }
        finally { loop.ending.Cancel(); loop.ending.Dispose(); }
    }
    private static async Task Check()
    {
        var resolver = D.createResolverNative(1000, 1);
        using var sink = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        string address = sink.Client.LocalEndPoint!.ToString()!;
        D.resolverSetServersNative(resolver, [address]);
        var servers = resolver.getServers();
        if (servers.Length != 1 || servers[0] != address) throw new Exception("server list");
        foreach (string bad in new[] { "127.0.0.1 127.0.0.2", "1.1.1", "dns://127.0.0.1:55", "1.2.3.4:", "1.2.3.4:53abc" })
        {
            try { D.resolverSetServersNative(resolver, ["::1", bad]); throw new Exception("accepted invalid server"); }
            catch (ArgumentException error) when (error.Message.StartsWith("ERR_INVALID_IP_ADDRESS:", StringComparison.Ordinal)) { }
            if (resolver.getServers()[0] != address) throw new Exception("replaced old servers");
        }
        var queries = new D.Query[100];
        var waits = new Task[queries.Length];
        int workers = ThreadPool.ThreadCount;
        for (int i = 0; i < queries.Length; i++)
        {
            queries[i] = D.beginQuery(resolver, "example.invalid", 1);
            waits[i] = D.readiness(queries[i], 0);
        }
        if (ThreadPool.ThreadCount > workers + 10) throw new Exception("blocked workers");
        resolver.cancel();
        await Task.WhenAll(waits).WaitAsync(TimeSpan.FromSeconds(3));
        foreach (var query in queries) Cancelled(query);
    }
    private static void Cancelled(D.Query query)
    {
        if (!D.complete(query)) throw new Exception("cancel completion");
        try { D.checkAnswer(query); throw new Exception("cancel accepted"); }
        catch (InvalidOperationException e) when (e.Message.StartsWith("ECANCELLED")) { }
    }
}
