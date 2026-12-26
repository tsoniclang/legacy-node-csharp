namespace tsonic.node_csharp;
using System;
using System.Globalization;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using static network_tls;

public static class @tls
{
    public static string[] nativeCiphers() => throw network_context.Unsupported("getCiphers");

    public static string? protocol(NativeSession session) => session.Stream.SslProtocol switch
    {
        SslProtocols.Tls12 => "TLSv1.2",
        SslProtocols.Tls13 => "TLSv1.3",
        _ => null
    };

    public static string? servername(NativeSession session) =>
        session.Stream.TargetHostName is { Length: > 0 } name ? name : null;

    public static string? cipherName(NativeSession session)
    {
        var suite = session.Stream.NegotiatedCipherSuite;
        if (suite == 0) return null;
        string name = suite.ToString();
        if (!name.Contains("_WITH_", StringComparison.Ordinal)) return name;
        string openssl = name[4..].Replace("_WITH_", "-", StringComparison.Ordinal)
            .Replace("AES_", "AES", StringComparison.Ordinal)
            .Replace("CHACHA20_POLY1305_SHA256", "CHACHA20_POLY1305", StringComparison.Ordinal)
            .Replace("_CBC_", "_", StringComparison.Ordinal)
            .Replace('_', '-');
        return openssl.StartsWith("RSA-", StringComparison.Ordinal) ? openssl[4..] : openssl;
    }

    private static string When(DateTime local)
    {
        var date = local.ToUniversalTime();
        string day = date.Day.ToString(CultureInfo.InvariantCulture).PadLeft(2);
        return date.ToString("MMM ", CultureInfo.InvariantCulture) + day +
            date.ToString(" HH:mm:ss yyyy 'GMT'", CultureInfo.InvariantCulture);
    }

    public static string[]? peerCertificate(NativeSession session)
    {
        if (session.Stream.RemoteCertificate is not { } peer) return null;
        using var cert = X509CertificateLoader.LoadCertificate(peer.GetRawCertData());
        return [PeerFields.Name(cert.SubjectName), PeerFields.Name(cert.IssuerName),
            PeerFields.Alternatives(cert.Extensions["2.5.29.17"]), When(cert.NotBefore), When(cert.NotAfter),
            BitConverter.ToString(cert.GetCertHash(HashAlgorithmName.SHA256)).Replace('-', ':')];
    }
}
