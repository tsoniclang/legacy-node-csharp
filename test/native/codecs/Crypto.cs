namespace tsonic.node_csharp;
using System;
using System.Security.Cryptography;
using System.Text;
using static crypto_native;

internal static class Crypto
{
    public static void Main()
    {
        CheckErrors();
        foreach (string type in new[] { "ec", "rsa", "ed25519", "ed448", "x25519", "x448" }) Keys(type);
        foreach (string mode in new[] { "aes-256-gcm", "aes-256-cbc", "chacha20-poly1305" }) Cipher(mode);
    }

    private static void Expect(string code, Action action)
    {
        try { action(); }
        catch (Exception error) when (error.Message.StartsWith(code + ":", StringComparison.Ordinal)) { return; }
        throw new Exception("Expected " + code);
    }

    private static void CheckErrors()
    {
        const string digest = "ERR_CRYPTO_INVALID_DIGEST";
        Expect(digest, () => createHmacNative("invalid", [1]).Dispose());
        Expect(digest, () => createSignNative("invalid").Dispose());
        Expect(digest, () => createVerifyNative("invalid").Dispose());
        Expect(digest, () => hkdfSyncNative("invalid", [1], [1], [1], 16));
        Expect("ERR_CRYPTO_INVALID_SCRYPT_PARAMS", () => scryptBytes([1], [1], 16, new(3, null, null, null)));
        Expect("ERR_OUT_OF_RANGE", () => pbkdf2SyncNative([1], [1], 1, 2147483648, "sha256"));
        Expect("ERR_OSSL_XOF_DIGESTS_NOT_ALLOWED", () => pbkdf2Native([1], [2], 1, 1, "shake128").GetAwaiter().GetResult());
        Expect("ERR_OSSL_UNSUPPORTED", () => createPublicKeyPemNative("invalid").Dispose());
        using var signer = createSignNative("sha256");
        using var verifier = createVerifyNative("sha256");
        Expect("ERR_INVALID_ARG_VALUE", () => signUpdateTextNative(signer, "0", "hex"));
        Expect("ERR_INVALID_ARG_VALUE", () => verifyUpdateTextNative(verifier, "0", "hex"));
        Expect("ERR_OSSL_UNSUPPORTED", () => signBytesWithKey(signer, "invalid"u8));
        Expect("ERR_OSSL_UNSUPPORTED", () => verifyBytesWithKey(verifier, "invalid"u8, [1]));
    }

    private static void Keys(string type)
    {
        using var material = pair(type, 2048, "prime256v1");
        using var mine = createPrivateKeyNative(material.privatePem());
        using var pub = createPublicKeyFromKeyNative(mine);
        if (keyObjectTypeNative(pub) != "public" || keyObjectAsymmetricTypeNative(mine) != type)
            throw new Exception("key type " + type);
        if (type is "ec" or "x25519" or "x448")
        {
            var other = pair(type, null, "prime256v1");
            using var remote = createPublicKeyPemNative(other.publicPem());
            using var peer = createPrivateKeyNative(other.privatePem());
            if (!nodeTimingSafeEqual(diffieHellmanNative(mine, remote), diffieHellmanNative(peer, pub)))
                throw new Exception("agreement");
            if (type != "ec") return;
        }
        string? digest = type is "rsa" or "ec" ? "sha256" : null;
        byte[] message = [1, 7, 9];
        var signature = signDataKeyNative(digest, message, mine);
        if (!verifyDataKeyNative(digest, message, pub, signature)) throw new Exception("verification");
        if (verifyDataKeyNative(digest, [2], pub, signature)) throw new Exception("wrong message");
        if (digest == null) return;
        foreach (string name in new[] { "sha256", "sha224" })
        {
            using var signer = createSignNative(name);
            signUpdateDataNative(signer, message);
            byte[] sig = signBytesWithKey(signer, Encoding.UTF8.GetBytes(material.privatePem()));
            using var verifier = createVerifyNative(name);
            verifyUpdateDataNative(verifier, message);
            if (!verifyBytesWithKey(verifier, Encoding.UTF8.GetBytes(material.publicPem()), sig))
                throw new Exception("stream signature");
        }
    }

    private static void Cipher(string mode)
    {
        bool auth = !mode.EndsWith("cbc", StringComparison.Ordinal);
        byte[] key = RandomNumberGenerator.GetBytes(32);
        byte[] iv = RandomNumberGenerator.GetBytes(auth ? 12 : 16);
        byte[] plain = RandomNumberGenerator.GetBytes(73);
        using var sender = cipher(mode, key, iv);
        if (auth) cipherSetAADNative(sender, [1]);
        byte[] encoded = [..cipherUpdateDataNative(sender, plain), ..cipherFinalNative(sender)];
        try { cipherUpdateDataNative(sender, plain); throw new Exception("update after final succeeded"); }
        catch (InvalidOperationException e) when (e.Message == "Trying to add data in unsupported state") { }
        foreach (bool bad in auth ? new[] { false, true } : new[] { false })
        {
            using var receiver = decipher(mode, key, iv);
            if (auth) decipherSetAADNative(receiver, [1]);
            byte[] part = decipherUpdateDataNative(receiver, encoded);
            if (auth)
            {
                if (part.Length != plain.Length) throw new Exception("missing streaming output");
                byte[] tag = cipherGetAuthTagNative(sender);
                if (bad) tag[0] ^= 1;
                decipherSetAuthTagNative(receiver, tag);
            }
            try
            {
                byte[] result = [..part, ..decipherFinalNative(receiver)];
                if (bad || !nodeTimingSafeEqual(plain, result)) throw new Exception("wrong decryption");
            }
            catch (CryptographicException e) when (bad && e.Message == "Unsupported state or unable to authenticate data") { }
            Expect("ERR_CRYPTO_INVALID_STATE", () => decipherFinalNative(receiver));
        }
        if (auth)
        {
            using var noTag = decipher(mode, key, iv);
            try { decipherFinalNative(noTag); throw new Exception("accepted missing tag"); }
            catch (CryptographicException e) when (e.Message == "Unsupported state or unable to authenticate data") { }
            Expect("ERR_CRYPTO_INVALID_STATE", () => decipherFinalNative(noTag));
        }
    }
}
