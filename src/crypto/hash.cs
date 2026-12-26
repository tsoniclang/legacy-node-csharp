namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Security.Cryptography;

public static partial class crypto_state
{
    public sealed class HashHandle : IDisposable
    {
        internal CryptoDigest? Value;
        internal HashHandle(CryptoDigest value) => Value = value;
        internal CryptoDigest Active() => Value ?? throw new InvalidOperationException("ERR_CRYPTO_HASH_FINALIZED: Digest already called");
        public void Dispose() { Value?.Dispose(); Value = null; }
    }
    public sealed class HmacHandle : IDisposable
    {
        internal CryptoDigest? Value;
        internal HmacHandle(CryptoDigest value) => Value = value;
        internal CryptoDigest Active() => Value ?? throw new InvalidOperationException("ERR_CRYPTO_HASH_FINALIZED: Digest already called");
        public void Dispose() { Value?.Dispose(); Value = null; }
    }
}
public static partial class crypto_native
{
    internal static HashAlgorithmName? HashName(string name) => name.ToLowerInvariant().Replace("-", "") switch
    {
        "sha1" or "rsasha1" => HashAlgorithmName.SHA1,
        "sha256" or "rsasha256" => HashAlgorithmName.SHA256,
        "sha384" or "rsasha384" => HashAlgorithmName.SHA384,
        "sha512" or "rsasha512" => HashAlgorithmName.SHA512,
        "md5" => HashAlgorithmName.MD5,
        "sha3256" when SHA3_256.IsSupported => HashAlgorithmName.SHA3_256,
        "sha3384" when SHA3_384.IsSupported => HashAlgorithmName.SHA3_384,
        "sha3512" when SHA3_512.IsSupported => HashAlgorithmName.SHA3_512,
        _ => null
    };
    internal static string EncodeDigest(byte[] bytes, string encoding)
    {
        using var decoder = new string_decoder.NativeDecoder(encoding);
        return decoder.read(bytes, true);
    }
    public static crypto_state.HashHandle createHashNative(string algorithm) => new(new CryptoDigest(algorithm, null));
    public static void hashUpdateNative(crypto_state.HashHandle h, ReadOnlySpan<byte> data) => h.Active().Append(data);
    public static void hashUpdateTextNative(crypto_state.HashHandle h, string data, string encoding) => hashUpdateNative(h, DecodeInput(data, encoding));
    public static crypto_state.HashHandle hashCopyNative(crypto_state.HashHandle h) => new(h.Active().Clone());
    public static byte[] hashDigestNative(crypto_state.HashHandle h)
    {
        try { return h.Active().Finish(); }
        finally { h.Dispose(); }
    }
    public static string hashDigestTextNative(crypto_state.HashHandle h, string encoding) => EncodeDigest(hashDigestNative(h), encoding);
    public static crypto_state.HmacHandle createHmacNative(string algorithm, ReadOnlySpan<byte> key) => new(new CryptoDigest(algorithm, key.ToArray()));
    public static void hmacUpdateNative(crypto_state.HmacHandle h, ReadOnlySpan<byte> data) => h.Active().Append(data);
    public static void hmacUpdateTextNative(crypto_state.HmacHandle h, string data, string encoding) => hmacUpdateNative(h, DecodeInput(data, encoding));
    public static byte[] hmacDigestNative(crypto_state.HmacHandle h)
    {
        if (h.Value is null) return [];
        try { return h.Value.Finish(); }
        finally { h.Dispose(); }
    }
    public static string hmacDigestTextNative(crypto_state.HmacHandle h, string encoding) => EncodeDigest(hmacDigestNative(h), encoding);
    public static string digestBytes(string algorithm, ReadOnlySpan<byte> data)
    {
        using var hash = new CryptoDigest(algorithm, null);
        hash.Append(data);
        return Convert.ToHexStringLower(hash.Finish());
    }
    public static string[] nodeGetHashes() => OpenSslDigests.Names(true);
    public static string[] nodeGetCiphers() => OpenSslDigests.Names(false);
    public static string digestText(string algorithm, string data) => digestBytes(algorithm, System.Text.Encoding.UTF8.GetBytes(data));
}
