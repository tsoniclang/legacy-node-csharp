namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;
using static CryptoEvpNative;

internal static partial class CryptoEvpNative
{
    [LibraryImport(Library)] internal static partial int EVP_PKEY_sign_init(nint ctx);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_verify_init(nint ctx);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_CTX_set_signature_md(nint ctx, nint md);
    [LibraryImport(Library)] internal unsafe static partial int EVP_PKEY_sign(nint ctx, byte* sig, ref nuint size, ReadOnlySpan<byte> hash, nuint length);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_verify(nint ctx, ReadOnlySpan<byte> sig, nuint size, ReadOnlySpan<byte> hash, nuint length);
}

internal static partial class CryptoEvp
{
    private static void SignatureMode(nint ctx, string name, bool sign)
    {
        Check(sign ? EVP_PKEY_sign_init(ctx) : EVP_PKEY_verify_init(ctx), "Signature initialization");
        nint md = EVP_MD_fetch(0, Name(name), 0);
        if (md == 0) throw Error("ERR_CRYPTO_INVALID_DIGEST");
        try { Check(EVP_PKEY_CTX_set_signature_md(ctx, md), "EVP_PKEY_CTX_set_signature_md"); }
        finally { EVP_MD_free(md); }
    }

    internal static byte[] SignDigest(Key key, string name, ReadOnlySpan<byte> hash)
    {
        Start();
        using var owner = NewContext(key);
        nint ctx = owner.DangerousGetHandle();
        SignatureMode(ctx, name, true);
        // Null output queries the signature size.
        nuint size = 0;
        unsafe { Check(EVP_PKEY_sign(ctx, null, ref size, hash, (nuint)hash.Length), "EVP_PKEY_sign"); }
        byte[] bytes = new byte[checked((int)size)];
        unsafe
        {
            fixed (byte* target = bytes)
                Check(EVP_PKEY_sign(ctx, target, ref size, hash, (nuint)hash.Length), "EVP_PKEY_sign");
        }
        Array.Resize(ref bytes, checked((int)size));
        return bytes;
    }

    internal static bool VerifyDigest(Key key, string name, ReadOnlySpan<byte> hash, ReadOnlySpan<byte> signature)
    {
        Start();
        using var owner = NewContext(key);
        nint ctx = owner.DangerousGetHandle();
        SignatureMode(ctx, name, false);
        int result = EVP_PKEY_verify(ctx, signature, (nuint)signature.Length, hash, (nuint)hash.Length);
        if (result < 0) throw Error("EVP_PKEY_verify");
        if (result == 0) ERR_clear_error();
        return result == 1;
    }
}
