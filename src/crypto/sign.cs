namespace tsonic.node_csharp;
using System;
using System.Security.Cryptography;
using System.Text;
using static crypto_state;

public static partial class crypto_native
{
    public static SignHandle createSignNative(string algorithm) => new(algorithm);
    public static VerifyHandle createVerifyNative(string algorithm) => new(algorithm);
    public static void signUpdateDataNative(SignHandle h, ReadOnlySpan<byte> bytes) => h.Append(bytes);
    public static void verifyUpdateDataNative(VerifyHandle h, ReadOnlySpan<byte> bytes) => h.Append(bytes);
    public static void signUpdateTextNative(SignHandle h, string s, string enc) => h.Append(buffer.encodeText(s, enc));
    public static void verifyUpdateTextNative(VerifyHandle h, string s, string enc) => h.Append(buffer.encodeText(s, enc));

    private static byte[] SignDigest(string name, byte[] hash, KeyObjectHandle key)
    {
        RequirePrivate(key);
        if (HashName(name) is { } digest)
        {
            if (key.Managed is RSA rsa) return rsa.SignHash(hash, digest, RSASignaturePadding.Pkcs1);
            if (key.Managed is ECDsa ec) return ec.SignHash(hash, DSASignatureFormat.Rfc3279DerSequence);
            if (key.Managed is DSA dsa) return dsa.CreateSignature(hash, DSASignatureFormat.Rfc3279DerSequence);
        }
        using var native = key.CopyToProvider(true);
        return CryptoEvp.SignDigest(native, name, hash);
    }

    private static bool VerifyDigest(string name, byte[] hash, KeyObjectHandle key, ReadOnlySpan<byte> signature)
    {
        if (HashName(name) is { } digest)
        {
            if (key.Managed is RSA rsa) return rsa.VerifyHash(hash, signature, digest, RSASignaturePadding.Pkcs1);
            if (key.Managed is ECDsa ec) return ec.VerifyHash(hash, signature, DSASignatureFormat.Rfc3279DerSequence);
            if (key.Managed is DSA dsa) return dsa.VerifySignature(hash, signature, DSASignatureFormat.Rfc3279DerSequence);
        }
        using var native = key.CopyToProvider(false);
        return CryptoEvp.VerifyDigest(native, name, hash, signature);
    }

    public static byte[] signDataKeyNative(string? name, ReadOnlySpan<byte> data, KeyObjectHandle key)
    {
        RequirePrivate(key);
        if (key.Native != null) return CryptoEvp.Sign(key.Native, data, name, null);
        name ??= "sha256";
        using var hash = new CryptoDigest(name, null);
        hash.Append(data);
        return SignDigest(name, hash.Finish(), key);
    }

    public static bool verifyDataKeyNative(string? name, ReadOnlySpan<byte> data, KeyObjectHandle key, ReadOnlySpan<byte> signature)
    {
        if (key.Native != null) return CryptoEvp.Verify(key.Native, data, signature, name, null);
        name ??= "sha256";
        using var hash = new CryptoDigest(name, null);
        hash.Append(data);
        return VerifyDigest(name, hash.Finish(), key, signature);
    }

    public static byte[] signBytesWithKey(SignHandle h, ReadOnlySpan<byte> pem)
    {
        char[] text = new char[Encoding.UTF8.GetCharCount(pem)];
        try
        {
            Encoding.UTF8.GetChars(pem, text);
            using var key = Import(text, true);
            return SignDigest(h.Name, h.Finish(), key);
        }
        finally { text.AsSpan().Clear(); }
    }
    public static string signTextWithKey(SignHandle h, ReadOnlySpan<byte> pem, string encoding) =>
        EncodeDigest(signBytesWithKey(h, pem), encoding);

    public static bool verifyBytesWithKey(VerifyHandle h, ReadOnlySpan<byte> pem, ReadOnlySpan<byte> signature)
    {
        char[] text = new char[Encoding.UTF8.GetCharCount(pem)];
        try
        {
            Encoding.UTF8.GetChars(pem, text);
            using var key = Import(text, false);
            return VerifyDigest(h.Name, h.Finish(), key, signature);
        }
        finally { text.AsSpan().Clear(); }
    }
    public static bool verifyTextWithKey(VerifyHandle h, ReadOnlySpan<byte> pem, string sig, string encoding) =>
        verifyBytesWithKey(h, pem, buffer.encodeText(sig, encoding));
}
