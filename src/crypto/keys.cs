namespace tsonic.node_csharp;
using System;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Threading.Tasks;
using static crypto_state;

public static partial class crypto_native
{
    public sealed class Pair(string publicKey, string privateKey) : IDisposable
    {
        public void Dispose() { }
        public string publicPem() => publicKey;
        public string privatePem() => privateKey;
    }

    public static string keyObjectTypeNative(KeyObjectHandle key) => key.Kind;
    public static string? keyObjectAsymmetricTypeNative(KeyObjectHandle key) => key.Algorithm;
    public static uint? keyObjectSymmetricKeySizeNative(KeyObjectHandle key) => (uint?)key.Secret?.Length;
    public static KeyObjectHandle createSecretKeyNative(ReadOnlySpan<byte> secret) => new(secret);
    public static KeyObjectHandle createPrivateKeyNative(string pem) => Import(pem, true);
    public static KeyObjectHandle createPublicKeyPemNative(string pem) => Import(pem, false);
    public static KeyObjectHandle createPublicKeyFromKeyNative(KeyObjectHandle key) =>
        ReadKey("PUBLIC KEY", key.Encode(false), false);

    private static KeyObjectHandle Import(ReadOnlySpan<char> pem, bool secret)
    {
        if (!PemEncoding.TryFind(pem, out var fields))
            throw new CryptographicException("ERR_OSSL_UNSUPPORTED: Expected a PEM key");
        string label = pem[fields.Label].ToString();
        bool priv = label is "PRIVATE KEY" or "RSA PRIVATE KEY" or "EC PRIVATE KEY";
        if (!priv && (secret || label is not ("PUBLIC KEY" or "RSA PUBLIC KEY")))
            throw new CryptographicException("ERR_OSSL_UNSUPPORTED: Expected unencrypted key");
        byte[] der = new byte[fields.DecodedDataLength];
        try
        {
            if (!Convert.TryFromBase64Chars(pem[fields.Base64Data], der, out int n) || n != der.Length)
                throw new CryptographicException("Invalid key encoding");
            if (secret || !priv) return ReadKey(label, der, priv);
            using var original = ReadKey(label, der, true);
            return createPublicKeyFromKeyNative(original);
        }
        finally { CryptographicOperations.ZeroMemory(der); }
    }

    private static string Algorithm(string label, byte[] der, bool secret)
    {
        if (label is "RSA PRIVATE KEY" or "RSA PUBLIC KEY") return "rsa";
        if (label == "EC PRIVATE KEY") return "ec";
        var sequence = new AsnReader(der, AsnEncodingRules.DER).ReadSequence();
        if (secret) sequence.ReadIntegerBytes();
        return sequence.ReadSequence().ReadObjectIdentifier() switch
        {
            "1.2.840.113549.1.1.1" => "rsa",
            "1.2.840.113549.1.1.10" => "rsa-pss",
            "1.2.840.10045.2.1" => "ec",
            "1.2.840.10040.4.1" => "dsa",
            "1.2.840.113549.1.3.1" or "1.2.840.10046.2.1" => "dh",
            "1.3.101.110" => "x25519",
            "1.3.101.111" => "x448",
            "1.3.101.112" => "ed25519",
            "1.3.101.113" => "ed448",
            _ => throw new CryptographicException("ERR_OSSL_UNSUPPORTED: Unknown key algorithm")
        };
    }

    private static KeyObjectHandle ReadKey(string label, byte[] der, bool secret)
    {
        string name = Algorithm(label, der, secret);
        string kind = secret ? "private" : "public";
        AsymmetricAlgorithm? key = name switch
        {
            "rsa" => RSA.Create(),
            "ec" => ECDsa.Create(),
            "dsa" => DSA.Create(),
            _ => null
        };
        if (key == null) return new(kind, name, CryptoEvp.ImportDer(der, secret));
        try
        {
            int read;
            if (label == "RSA PRIVATE KEY") ((RSA)key).ImportRSAPrivateKey(der, out read);
            else if (label == "RSA PUBLIC KEY") ((RSA)key).ImportRSAPublicKey(der, out read);
            else if (label == "EC PRIVATE KEY") ((ECDsa)key).ImportECPrivateKey(der, out read);
            else if (secret) key.ImportPkcs8PrivateKey(der, out read);
            else key.ImportSubjectPublicKeyInfo(der, out read);
            if (read != der.Length) throw new CryptographicException("Trailing key data");
            return new(kind, name, key);
        }
        catch { key.Dispose(); throw; }
    }

    private static void RequirePrivate(KeyObjectHandle key)
    {
        if (key.Kind != "private")
            throw new ArgumentException("ERR_CRYPTO_INVALID_KEY_OBJECT_TYPE: Expected private key");
    }

    public static byte[] diffieHellmanNative(KeyObjectHandle local, KeyObjectHandle peer)
    {
        RequirePrivate(local);
        if (local.Native != null && peer.Native != null) return CryptoEvp.Derive(local.Native, peer.Native);
        if (local.Managed is not ECDsa mine || peer.Managed is not ECDsa theirs)
            throw new ArgumentException("ERR_CRYPTO_INCOMPATIBLE_KEY: Expected agreement keys");
        var parameters = mine.ExportParameters(true);
        try
        {
            using var agreement = ECDiffieHellman.Create(parameters);
            using var remote = ECDiffieHellman.Create(theirs.ExportParameters(false));
            using var pub = remote.PublicKey;
            return agreement.DeriveRawSecretAgreement(pub);
        }
        finally { CryptographicOperations.ZeroMemory(parameters.D!); }
    }

    private static KeyObjectHandle Generate(string name, uint? bits, string? curve)
    {
        switch (name)
        {
            case "rsa":
                if (bits == null) throw new ArgumentException("ERR_INVALID_ARG_TYPE: Expected a modulus length");
                if (bits < 512) throw new ArgumentException("ERR_OSSL_KEY_SIZE_TOO_SMALL: Key size too small");
                if (bits > int.MaxValue) throw new ArgumentException("ERR_OUT_OF_RANGE: Invalid modulus length");
                return new("private", name, RSA.Create((int)bits));
            case "ec":
                ECCurve parameters = curve switch
                {
                    null => throw new ArgumentException("ERR_INVALID_ARG_TYPE: Expected a named curve"),
                    "prime256v1" or "secp256r1" or "P-256" => ECCurve.NamedCurves.nistP256,
                    "secp384r1" or "P-384" => ECCurve.NamedCurves.nistP384,
                    "secp521r1" or "P-521" => ECCurve.NamedCurves.nistP521,
                    _ => ECCurve.CreateFromFriendlyName(curve)
                };
                return new("private", name, ECDsa.Create(parameters));
            case "ed25519" or "x25519" or "ed448" or "x448":
                return new("private", name, CryptoEvp.Generate(name, 0, []));
            default: throw new ArgumentException("ERR_INVALID_ARG_VALUE: Unsupported key type");
        }
    }

    public static Pair pair(string type, uint? modulusLength, string? namedCurve)
    {
        using var key = Generate(type, modulusLength, namedCurve);
        string pub = PemEncoding.WriteString("PUBLIC KEY", key.Encode(false)) + "\n";
        byte[] priv = key.Encode(true);
        try { return new Pair(pub, PemEncoding.WriteString("PRIVATE KEY", priv) + "\n"); }
        finally { CryptographicOperations.ZeroMemory(priv); }
    }

    public static Task<Pair> pairTask(string type, uint? modulusLength, string? namedCurve) =>
        Task.Run(() => pair(type, modulusLength, namedCurve));
}
