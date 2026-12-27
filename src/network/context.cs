namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Formats.Asn1;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

public static class network_context
{
    public sealed class NativeContext
    {
        internal readonly bool Server, Request, Strict;
        internal readonly SslProtocols Versions;
        internal readonly X509Certificate2Collection Roots = new();
        internal readonly X509Certificate2Collection Certificates = new();
        internal bool SystemRoots;
        internal List<SslApplicationProtocol>? Protocols;
        internal CipherSuitesPolicy? Ciphers;
        internal SslStreamCertificateContext? Credentials;

        internal NativeContext(bool server, bool request, bool strict, SslProtocols versions)
        {
            Server = server;
            Request = request;
            Strict = strict;
            Versions = versions;
        }

        internal SslProtocols SessionVersions() => Versions != 0 ? Versions :
            throw new AuthenticationException("ERR_TLS_INVALID_PROTOCOL_VERSION: TLS 1.2 or 1.3 required");

        internal X509ChainPolicy Trust()
        {
            var policy = new X509ChainPolicy
            {
                RevocationMode = X509RevocationMode.NoCheck,
                DisableCertificateDownloads = true
            };
            if (!SystemRoots)
            {
                policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                policy.CustomTrustStore.AddRange(Roots);
            }
            return policy;
        }

        internal SslStreamCertificateContext? Certificate()
        {
            if (Certificates.Count == 0) return null;
            if (Credentials != null) return Credentials;
            var leaf = Certificates[0];
            if (!leaf.HasPrivateKey) throw new AuthenticationException("ERR_TLS_INVALID_CONTEXT: Missing private key");
            var extra = new X509Certificate2Collection();
            for (int i = 1; i < Certificates.Count; i++) extra.Add(Certificates[i]);
            return Credentials = SslStreamCertificateContext.Create(leaf, extra, offline: true);
        }
    }

    public static NativeContext tlsContext(bool server, bool request, bool strict, int minimum, int maximum)
    {
        if (minimum < 0x301 || maximum > 0x304 || maximum < minimum)
            throw new ArgumentException("ERR_TLS_INVALID_PROTOCOL_VERSION: Invalid protocol range");
        SslProtocols versions = 0;
        if (minimum <= 0x303 && maximum >= 0x303) versions |= SslProtocols.Tls12;
        if (maximum >= 0x304) versions |= SslProtocols.Tls13;
        return new(server, request, strict, versions);
    }

    public static void contextSystem(NativeContext context) => context.SystemRoots = true;
    public static void contextAlpn(NativeContext context, byte[] names)
    {
        if (names.Length > 65535) throw new ArgumentException("ERR_OUT_OF_RANGE: ALPN list exceeds 65535 bytes");
        List<SslApplicationProtocol> protocols = [];
        int offset = 0;
        while (offset < names.Length)
        {
            int size = names[offset++];
            if (size == 0 || size > names.Length - offset)
                throw new ArgumentException("ERR_TLS_PROTOCOL: Invalid ALPN list");
            protocols.Add(new SslApplicationProtocol(names.AsSpan(offset, size).ToArray()));
            offset += size;
        }
        context.Protocols = protocols;
    }

    public static void contextCertificates(NativeContext context, string text, bool authority)
    {
        var chain = new X509Certificate2Collection();
        chain.ImportFromPem(text);
        if (chain.Count == 0) throw new CryptographicException("ERR_OSSL_PEM_NO_START_LINE: Missing certificate");
        if (authority) context.Roots.AddRange(chain);
        else context.Certificates.AddRange(chain);
    }

    public static void contextKey(NativeContext context, string text, string passphrase)
    {
        if (passphrase.Contains('\0')) throw new ArgumentException("ERR_INVALID_ARG_VALUE: NUL in passphrase");
        if (context.Certificates.Count == 0)
            throw new CryptographicException("ERR_TLS_INVALID_CONTEXT: Key requires a certificate");
        string cert = context.Certificates[0].ExportCertificatePem();
        var withKey = text.Contains("-----BEGIN ENCRYPTED PRIVATE KEY-----", StringComparison.Ordinal)
            ? X509Certificate2.CreateFromEncryptedPem(cert, text, passphrase)
            : X509Certificate2.CreateFromPem(cert, text);
        context.Certificates[0].Dispose();
        context.Certificates[0] = withKey;
        context.Credentials = null;
    }

    public static void contextPfx(NativeContext context, ReadOnlySpan<byte> data, string passphrase)
    {
        if (passphrase.Contains('\0')) throw new ArgumentException("ERR_INVALID_ARG_VALUE: NUL in passphrase");
        if (!AsnDecoder.TryReadEncodedValue(data, AsnEncodingRules.BER, out _, out _, out _, out _))
            throw new CryptographicException("ERR_OSSL_ASN1_NOT_ENOUGH_DATA: not enough data");
        var certs = X509CertificateLoader.LoadPkcs12Collection(data, passphrase,
            OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet);
        X509Certificate2? leaf = null;
        foreach (var cert in certs)
            if (cert.HasPrivateKey) { leaf = cert; break; }
        if (leaf == null)
        {
            foreach (var cert in certs) cert.Dispose();
            throw new CryptographicException("ERR_TLS_INVALID_CONTEXT: Missing private key");
        }
        context.Certificates.Insert(0, leaf);
        foreach (var cert in certs)
            if (cert != leaf) context.Certificates.Add(cert);
        context.Credentials = null;
    }

    internal static NotSupportedException Unsupported(string option) =>
        new($"ERR_TLS_UNSUPPORTED_OPTION: {option} is unavailable with SslStream");

    private static TlsCipherSuite Suite(string name)
    {
        string iana = name switch
        {
            "ECDHE-RSA-AES128-GCM-SHA256" => "TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256",
            "ECDHE-RSA-AES256-GCM-SHA384" => "TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384",
            "ECDHE-ECDSA-AES128-GCM-SHA256" => "TLS_ECDHE_ECDSA_WITH_AES_128_GCM_SHA256",
            "ECDHE-ECDSA-AES256-GCM-SHA384" => "TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384",
            "ECDHE-RSA-CHACHA20-POLY1305" => "TLS_ECDHE_RSA_WITH_CHACHA20_POLY1305_SHA256",
            "ECDHE-ECDSA-CHACHA20-POLY1305" => "TLS_ECDHE_ECDSA_WITH_CHACHA20_POLY1305_SHA256",
            _ => name
        };
        if (iana.StartsWith("TLS_", StringComparison.Ordinal) &&
            Enum.TryParse<TlsCipherSuite>(iana, out var suite) && suite.ToString() == iana) return suite;
        if (name.IndexOfAny(['!', '+', '-', '@']) == 0 || name.Contains('+')) throw Unsupported("ciphers");
        throw new AuthenticationException($"ERR_SSL_NO_CIPHER_MATCH: Unknown cipher {name}");
    }

    public static void contextAlgorithms(NativeContext context, string ciphers, string suites,
        string sigalgs, string groups)
    {
        if (sigalgs.Length != 0) throw Unsupported("sigalgs");
        if (groups.Length != 0 && groups != "auto") throw Unsupported("ecdhCurve");
        if (ciphers == "DEFAULT") ciphers = "";
        if (ciphers.Length == 0 && suites.Length == 0) return;
        List<TlsCipherSuite> choices = [];
        foreach (string name in (ciphers + ":" + suites).Split(':', StringSplitOptions.RemoveEmptyEntries))
            choices.Add(Suite(name));
        if (OperatingSystem.IsWindows()) throw Unsupported("ciphers");
        context.Ciphers = new CipherSuitesPolicy(choices);
        foreach (var suite in choices)
            if (!System.Linq.Enumerable.Contains(context.Ciphers.AllowedCipherSuites, suite))
                throw Unsupported($"ciphers ({suite})");
    }

    public static byte[] contextTickets(NativeContext context) => throw Unsupported("getTicketKeys");
    public static void setContextTickets(NativeContext context, ReadOnlySpan<byte> keys) =>
        throw Unsupported("ticketKeys / setTicketKeys");
}
