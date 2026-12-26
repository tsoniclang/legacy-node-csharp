namespace tsonic.node_csharp;
using System;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using static network_address;
using static network_socket;
using static network_context;
using static network_tls;

internal static class Tls
{
    internal static async Task Check()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var plain = tlsContext(true, false, true, 0x303, 0x304);
        Limits(plain);
        var mutual = tlsContext(true, true, true, 0x303, 0x304);
        var client = tlsContext(false, false, true, 0x303, 0x304);
        var identity = tlsContext(false, false, true, 0x303, 0x304);
        foreach (var config in new[] { plain, mutual, client, identity })
        {
            contextCertificates(config, cert.ExportCertificatePem(), true);
            contextAlpn(config, [2,104,50]);
            if (config == client) continue;
            contextCertificates(config, cert.ExportCertificatePem(), false);
            contextKey(config, key.ExportPkcs8PrivateKeyPem(), "");
        }
        using var server = socketOpen(4, false);
        socketBind(server, numericAddress("127.0.0.1", 0, 0)!);
        socketListen(server, 3);
        await EarlyClose(server, client);
        var untrusted = tlsContext(false, false, true, 0x303, 0x304);
        await RejectPeer(server, plain, untrusted, "localhost", "DEPTH_ZERO_SELF_SIGNED_CERT");
        await RejectPeer(server, plain, client, "wrong.example", "ERR_TLS_CERT_ALTNAME_INVALID");
        var selected = tlsContext(true, false, true, 0x303, 0x304);
        contextCertificates(selected, cert.ExportCertificatePem(), false);
        contextKey(selected, key.ExportPkcs8PrivateKeyPem(), "");
        await Connect(server, plain, client, selected);
        await Connect(server, mutual, identity, null);
        await Connect(server, mutual, identity, null);
        try { await Connect(server, mutual, client, null); }
        catch (AuthenticationException) { return; }
        throw new Exception("A client without a certificate was accepted");
    }

    private static async Task RejectPeer(NativeSocket server, NativeContext settings, NativeContext context,
        string identity, string code)
    {
        using var client = socketOpen(4, false);
        if (!socketStart(client, socketName(server, false))) await socketWritable(client);
        socketConnected(client);
        await socketReadable(server);
        using var peer = socketAccept(server)!;
        var outgoing = tlsSession(context, client, false);
        var incoming = tlsSession(settings, peer, false);
        tlsName(outgoing, identity, "localhost");
        var accept = tlsHandshake(incoming);
        try { await tlsHandshake(outgoing); throw new Exception("Unexpected trust"); }
        catch (AuthenticationException error) when (error.Message.StartsWith(code + ":", StringComparison.Ordinal)) { }
        finally
        {
            socketClose(client);
            try { await accept; }
            catch (AuthenticationException) { }
            catch (System.IO.IOException) { }
        }
    }

    private static async Task EarlyClose(NativeSocket server, NativeContext context)
    {
        using var client = socketOpen(4, false);
        if (!socketStart(client, socketName(server, false))) await socketWritable(client);
        socketConnected(client);
        await socketReadable(server);
        using var peer = socketAccept(server)!;
        var session = tlsSession(context, client, false);
        tlsName(session, "localhost", "localhost");
        var hello = tlsHandshake(session);
        await socketReadable(peer);
        if (socketRead(peer, 16384, false) is not { Length: > 0 }) throw new Exception("Missing client hello");
        socketClose(peer);
        try { await hello; throw new Exception("Unexpected TLS connection"); }
        catch (System.IO.IOException error) when (error.Message.StartsWith("ECONNRESET:")) { }
    }

    private static void Limits(NativeContext context)
    {
        static void Fails(string code, Action action)
        {
            try { action(); }
            catch (Exception e) when (e.Message.StartsWith(code + ":", StringComparison.Ordinal)) { return; }
            throw new Exception("Missing " + code);
        }
        using var socket = socketOpen(4, false);
        foreach (bool server in new[] { true, false })
        {
            var old = tlsContext(server, false, true, 0x301, 0x302);
            Fails("ERR_TLS_INVALID_PROTOCOL_VERSION", () => tlsSession(old, socket, false));
        }
        foreach (var shortInput in new[] { "bad"u8.ToArray(), new byte[] { 1, 2 } })
        {
            try { contextPfx(context, shortInput, "wrong"); throw new Exception("Accepted truncated PKCS#12"); }
            catch (CryptographicException error) when (error.Message.Contains("not enough data")) { }
        }
        contextAlgorithms(context, "DEFAULT", "", "", "auto");
        Fails("ERR_SSL_NO_CIPHER_MATCH", () => contextAlgorithms(context, "unknown", "", "", ""));
        Fails("ERR_OUT_OF_RANGE", () => contextAlpn(context, new byte[65536]));
        Fails("ERR_OSSL_PEM_NO_START_LINE", () => contextCertificates(context, "bad", false));
        Fails("ERR_INVALID_ARG_VALUE", () => contextKey(context, "", "a\0"));
        Fails("ERR_INVALID_ARG_VALUE", () => contextPfx(context, [], "a\0"));
    }

    private static async Task Connect(NativeSocket server, NativeContext settings, NativeContext identity, NativeContext? selected)
    {
        using var client = socketOpen(4, false);
        if (!socketStart(client, socketName(server, false))) await socketWritable(client);
        socketConnected(client);
        await socketReadable(server);
        using var peer = socketAccept(server)!;
        var outgoing = tlsSession(identity, client, false);
        var incoming = tlsSession(settings, peer, selected != null);
        tlsName(outgoing, "localhost", "localhost");
        var request = tlsHandshake(outgoing);
        var name = await tlsHandshake(incoming);
        if (selected != null)
        {
            if (name != "localhost") throw new Exception("SNI");
            await tlsSelect(incoming, selected);
        }
        await request;
        if (!tlsAuthorized(outgoing) || tlsAlpn(outgoing) != "h2") throw new Exception("ALPN or trust");
        await tlsWrite(outgoing, [4,5,6]);
        if (await tlsRead(incoming, 12) is not [4,5,6]) throw new Exception("plain data");
        await tlsWrite(outgoing, [7,8,9]);
        if (await tlsRead(incoming, 2) is not [7,8] || tlsIdle(incoming)) throw new Exception("pending data");
        if (await tlsRead(incoming, 2) is not [9] || !tlsIdle(incoming)) throw new Exception("pending drain");
        await tlsWrite(outgoing, new byte[16384]);
        int bytes = 0;
        while (bytes < 16384) bytes += (await tlsRead(incoming, 16384) ?? throw new Exception("EOF")).Length;
        if (!tlsIdle(incoming)) throw new Exception("Exact body blocks reuse");
        await tlsShutdown(outgoing);
        if (await tlsRead(incoming, 12) != null) throw new Exception("close");
    }
}
