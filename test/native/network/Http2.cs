namespace tsonic.node_csharp;
using System;
using static http2_engine;
internal static class Http2Probe
{
    private static void Transfer(NativeSession source, NativeSession target)
    {
        byte[] data = nativeOutput(source);
        for (int i = 0; i < data.Length; i += 7) nativeFeed(target, data.AsSpan(i, Math.Min(7, data.Length - i)));
    }
    public static void Main()
    {
        using var client = nativeSession(false, 100, 8192);
        using var server = nativeSession(true, 100, 8192);
        nativeSubmit(client, [3, 10]); nativeSubmit(server, [3, 12]);
        Transfer(client,server); Transfer(server,client); Transfer(client,server);
        if (nativeSettings(client,true)[2] != 12) throw new Exception("settings");
        uint id = nativeHeaders(client,-1,[":method","GET",":scheme","https",":authority","localhost",":path","/"],true,false);
        Transfer(client,server);
        bool head = false, end = false;
        while (nativeNext(server) is { } e) { head |= eventKind(e) == 1; end |= eventKind(e) == 2; }
        if (!head || !end) throw new Exception("request headers");
        nativeHeaders(server,(int)id,[":status","200"],false,false); Transfer(server,client);
        nativeData(server,id,[1,2,3],true); Transfer(server,client);
        var body = new System.Collections.Generic.List<byte>();
        while (nativeNext(client) is { } e)
            if (eventKind(e) == 0) { var b = eventBytes(e); body.AddRange(b); nativeConsume(client,id,(uint)b.Length); }
        if (!body.ToArray().AsSpan().SequenceEqual(new byte[] { 1, 2, 3 })) throw new Exception("body");
        nativePing(client,[1,2,3,4,5,6,7,8]); Transfer(client,server); Transfer(server,client);
        bool pong = false;
        while (nativeNext(client) is { } e) pong |= eventKind(e) == 5;
        if (!pong) throw new Exception("ping");
    }
}
