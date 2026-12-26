namespace tsonic.node_csharp;
using System;
using System.Text;
internal static class CryptoHashProbe
{
    internal static void Main()
    {
        byte[] abc = Encoding.ASCII.GetBytes("abc");
        var original = crypto_native.createHashNative("sha256");
        crypto_native.hashUpdateNative(original, abc);
        var copy = crypto_native.hashCopyNative(original);
        if (!crypto_native.hashDigestNative(original).AsSpan().SequenceEqual(crypto_native.hashDigestNative(copy)))
            throw new Exception("Hash clone differs");
        if (crypto_native.digestBytes("sha256", abc) != "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")
            throw new Exception("SHA256 digest");
        var mac = crypto_native.createHmacNative("sha256", Encoding.ASCII.GetBytes("key"));
        crypto_native.hmacUpdateNative(mac, abc);
        if (crypto_native.hmacDigestNative(mac).Length != 32) throw new Exception("HMAC digest");
        if (crypto_native.hmacDigestNative(mac).Length != 0 || crypto_native.hmacDigestTextNative(mac, "hex") != "")
            throw new Exception("Repeated HMAC digest");
        try { crypto_native.hmacUpdateNative(mac, abc); throw new Exception("Repeated HMAC update"); }
        catch (InvalidOperationException error) when (error.Message.StartsWith("ERR_CRYPTO_HASH_FINALIZED:")) { }
        try { crypto_native.hashDigestNative(original); throw new Exception("Repeated hash digest"); }
        catch (InvalidOperationException error) when (error.Message.StartsWith("ERR_CRYPTO_HASH_FINALIZED:")) { }
        if (!crypto_native.nodeTimingSafeEqual(abc, abc) || crypto_native.nodeTimingSafeEqual(abc, new byte[3]))
            throw new Exception("Comparison");
        using var extra = crypto_native.createHashNative("sha224");
        crypto_native.hashUpdateNative(extra, abc);
        if (crypto_native.hashDigestNative(crypto_native.hashCopyNative(extra)).Length != 28) throw new Exception("EVP clone");
        if (crypto_native.nodeGetCiphers().Length == 0) throw new Exception("Ciphers");
        if (crypto_native.scryptBytes(abc, abc, 13, new(1024, 8, 1, null)).Length != 13) throw new Exception("scrypt");
        foreach (string hash in new[] { "sha256", "sha224" })
        {
            try
            {
                crypto_native.hkdfSyncNative(hash, abc, abc, abc, hash == "sha256" ? 8161u : 7141u);
                throw new Exception("HKDF length");
            }
            catch (ArgumentException e) when (e.Message.StartsWith("ERR_CRYPTO_INVALID_KEYLEN:")) { }
            byte[] password = (byte[])abc.Clone();
            byte[] derived = crypto_native.pbkdf2Native(password, abc, 2, 17, hash).GetAwaiter().GetResult();
            if (derived.Length != 17 || password is not [0, 0, 0]) throw new Exception("PBKDF2");
            if (crypto_native.hkdfSyncNative(hash, abc, abc, abc, 10).Length != 10) throw new Exception("HKDF");
        }
        if (crypto_native.nodeGetHashes().Length == 0) throw new Exception("Digest enumeration");
    }
}
