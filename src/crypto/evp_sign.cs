namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;
using static CryptoEvpNative;

internal static unsafe partial class CryptoEvpNative
{
    [LibraryImport(Library)] internal static partial int EVP_PKEY_sign_init(nint ctx);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_verify_init(nint ctx);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_CTX_set_signature_md(nint ctx, nint md);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_sign(nint ctx, byte* sig, nuint* size, byte* hash, nuint length);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_verify(nint ctx, byte* sig, nuint size, byte* hash, nuint length);
}

internal static unsafe partial class CryptoEvp
{
    private static void SignatureMode(nint ctx, string name, bool sign)
    {
        Check(sign ? EVP_PKEY_sign_init(ctx) : EVP_PKEY_verify_init(ctx), "Signature initialization");
        fixed (byte* n = Name(name))
        {
            nint md = EVP_MD_fetch(0, n, 0);
            if (md == 0) throw Error("ERR_CRYPTO_INVALID_DIGEST");
            try { Check(EVP_PKEY_CTX_set_signature_md(ctx, md), "EVP_PKEY_CTX_set_signature_md"); }
            finally { EVP_MD_free(md); }
        }
    }

    internal static byte[] SignDigest(Key key, string name, ReadOnlySpan<byte> hash)
    {
        Start();
        using var owner = NewContext(key);
        nint ctx = owner.DangerousGetHandle();
        SignatureMode(ctx, name, true);
        fixed (byte* data = hash)
        {
            nuint size;
            Check(EVP_PKEY_sign(ctx, null, &size, data, (nuint)hash.Length), "EVP_PKEY_sign");
            byte[] bytes = new byte[checked((int)size)];
            fixed (byte* target = bytes)
                Check(EVP_PKEY_sign(ctx, target, &size, data, (nuint)hash.Length), "EVP_PKEY_sign");
            Array.Resize(ref bytes, checked((int)size));
            return bytes;
        }
    }

    internal static bool VerifyDigest(Key key, string name, ReadOnlySpan<byte> hash, ReadOnlySpan<byte> signature)
    {
        Start();
        using var owner = NewContext(key);
        nint ctx = owner.DangerousGetHandle();
        SignatureMode(ctx, name, false);
        fixed (byte* data = hash, sig = signature)
        {
            int result = EVP_PKEY_verify(ctx, sig, (nuint)signature.Length, data, (nuint)hash.Length);
            if (result < 0) throw Error("EVP_PKEY_verify");
            if (result == 0) ERR_clear_error();
            return result == 1;
        }
    }
}
