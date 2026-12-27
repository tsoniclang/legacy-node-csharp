namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;

internal static partial class CryptoEvpNative
{
#if TSONIC_MACOS
    internal const string Library = "libcrypto.3.dylib";
#else
    internal const string Library = "libcrypto.so.3";
#endif
    [LibraryImport(Library)] internal static partial void ERR_clear_error();
    [LibraryImport(Library)] internal static partial ulong ERR_get_error();
    [LibraryImport(Library)] internal static partial void EVP_PKEY_free(nint key);
    [LibraryImport(Library)] internal static partial void EVP_PKEY_CTX_free(nint ctx);
    [LibraryImport(Library)] internal static partial nint EVP_PKEY_CTX_new_from_name(nint lib, ReadOnlySpan<byte> name, nint prop);
    [LibraryImport(Library)] internal static partial nint EVP_PKEY_CTX_new(nint key, nint engine);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_keygen_init(nint ctx);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_generate(nint ctx, ref nint key);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_CTX_set_rsa_keygen_bits(nint ctx, int bits);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_CTX_set1_rsa_keygen_pubexp(nint ctx, nint exponent);
    [LibraryImport(Library)] internal static partial nint BN_bin2bn(ReadOnlySpan<byte> bytes, int length, nint ret);
    [LibraryImport(Library)] internal static partial void BN_clear_free(nint bn);
    [LibraryImport(Library)] internal static partial nint EVP_PKEY_new_raw_private_key_ex(nint ctx, ReadOnlySpan<byte> name, nint prop, ReadOnlySpan<byte> bytes, nuint length);
    [LibraryImport(Library)] internal static partial nint EVP_PKEY_new_raw_public_key_ex(nint ctx, ReadOnlySpan<byte> name, nint prop, ReadOnlySpan<byte> bytes, nuint length);
    // A null output requests a size. Null digest, key and IV select OpenSSL defaults or reuse.
    [LibraryImport(Library)] internal unsafe static partial int EVP_PKEY_get_raw_private_key(nint key, byte* bytes, ref nuint length);
    [LibraryImport(Library)] internal unsafe static partial int EVP_PKEY_get_raw_public_key(nint key, byte* bytes, ref nuint length);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_derive_init(nint ctx);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_derive_set_peer(nint ctx, nint peer);
    [LibraryImport(Library)] internal unsafe static partial int EVP_PKEY_derive(nint ctx, byte* data, ref nuint length);
    [LibraryImport(Library)] internal static partial nint EVP_MD_CTX_new();
    [LibraryImport(Library)] internal static partial void EVP_MD_CTX_free(nint ctx);
    [LibraryImport(Library)] internal unsafe static partial int EVP_DigestSignInit_ex(nint ctx, out nint pctx, byte* hash, nint lib, nint props, nint key, nint args);
    [LibraryImport(Library)] internal unsafe static partial int EVP_DigestVerifyInit_ex(nint ctx, out nint pctx, byte* hash, nint lib, nint props, nint key, nint args);
    [LibraryImport(Library)] internal unsafe static partial int EVP_DigestSign(nint ctx, byte* sig, ref nuint size, ReadOnlySpan<byte> data, nuint length);
    [LibraryImport(Library)] internal static partial int EVP_DigestVerify(nint ctx, ReadOnlySpan<byte> sig, nuint siglen, ReadOnlySpan<byte> data, nuint length);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_CTX_set_rsa_padding(nint ctx, int padding);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_CTX_set_rsa_pss_saltlen(nint ctx, int length);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_encrypt_init(nint ctx);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_decrypt_init(nint ctx);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_CTX_set_rsa_oaep_md_name(nint ctx, ReadOnlySpan<byte> name, nint props);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_CTX_set_rsa_mgf1_md_name(nint ctx, ReadOnlySpan<byte> name, nint props);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_CTX_set0_rsa_oaep_label(nint ctx, nint label, int length);
    [LibraryImport(Library)] internal unsafe static partial int EVP_PKEY_encrypt(nint ctx, byte* output, ref nuint size, ReadOnlySpan<byte> input, nuint length);
    [LibraryImport(Library)] internal unsafe static partial int EVP_PKEY_decrypt(nint ctx, byte* output, ref nuint size, ReadOnlySpan<byte> input, nuint length);
    [LibraryImport(Library)] internal static partial nint CRYPTO_malloc(nuint size, nint file, int line);
    [LibraryImport(Library)] internal static partial void CRYPTO_free(nint p, nint file, int line);
    [LibraryImport(Library)] internal static partial nint EVP_CIPHER_CTX_new();
    [LibraryImport(Library)] internal static partial void EVP_CIPHER_CTX_free(nint ctx);
    [LibraryImport(Library)] internal static partial nint EVP_CIPHER_fetch(nint lib, ReadOnlySpan<byte> name, nint properties);
    [LibraryImport(Library)] internal static partial void EVP_CIPHER_free(nint cipher);
    [LibraryImport(Library)] internal unsafe static partial int EVP_CipherInit_ex(nint ctx, nint cipher, nint engine, byte* key, byte* iv, int encrypt);
    [LibraryImport(Library)] internal static partial int EVP_CIPHER_CTX_ctrl(nint ctx, int op, int arg, nint ptr);
    [LibraryImport(Library)] internal static partial int EVP_CipherUpdate(nint ctx, Span<byte> output, out int written, ReadOnlySpan<byte> input, int length);
    [LibraryImport(Library)] internal static partial int EVP_CipherFinal_ex(nint ctx, Span<byte> output, out int written);
    // DER converters advance the caller’s pointer.
    [LibraryImport(Library)] internal unsafe static partial nint d2i_PUBKEY(nint key, byte** data, nint len);
    [LibraryImport(Library)] internal unsafe static partial nint d2i_PKCS8_PRIV_KEY_INFO(nint info, byte** data, nint len);
    [LibraryImport(Library)] internal static partial nint EVP_PKCS82PKEY(nint info);
    [LibraryImport(Library)] internal static partial void PKCS8_PRIV_KEY_INFO_free(nint info);
    [LibraryImport(Library)] internal static partial nint EVP_PKEY2PKCS8(nint key);
    [LibraryImport(Library)] internal unsafe static partial int i2d_PUBKEY(nint key, byte** data);
    [LibraryImport(Library)] internal unsafe static partial int i2d_PKCS8_PRIV_KEY_INFO(nint info, byte** data);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_is_a(nint key, ReadOnlySpan<byte> name);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_public_check(nint ctx);
    [LibraryImport(Library)] internal static partial int EVP_PKEY_pairwise_check(nint ctx);
}
