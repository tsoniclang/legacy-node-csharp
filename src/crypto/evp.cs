namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using static CryptoEvpNative;

internal static partial class CryptoEvp
{
    internal sealed class Key : SafeHandle
    {
        internal Key(nint pointer) : base(IntPtr.Zero, true)
        {
            SetHandle(pointer);
        }

        public override bool IsInvalid => handle == IntPtr.Zero;

        protected override bool ReleaseHandle()
        {
            EVP_PKEY_free(handle);
            return true;
        }
    }

    private sealed class Context : SafeHandle
    {
        internal Context(nint pointer) : base(IntPtr.Zero, true)
        {
            SetHandle(pointer);
        }

        public override bool IsInvalid => handle == IntPtr.Zero;

        protected override bool ReleaseHandle()
        {
            EVP_PKEY_CTX_free(handle);
            return true;
        }
    }

    private sealed class Digest : SafeHandle
    {
        internal Digest(nint pointer) : base(IntPtr.Zero, true)
        {
            SetHandle(pointer);
        }

        public override bool IsInvalid => handle == IntPtr.Zero;

        protected override bool ReleaseHandle()
        {
            EVP_MD_CTX_free(handle);
            return true;
        }
    }

    internal static void Start([System.Runtime.CompilerServices.CallerMemberName] string operation = "")
    {
        try
        {
            if (OperatingSystem.IsMacOS()) Bundled.Require(Library, operation);
            ERR_clear_error();
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new PlatformNotSupportedException($"{operation} requires OpenSSL 3 ({Library})", error);
        }
    }

    internal static CryptographicException Error(string function)
    {
        ulong code = ERR_get_error();
        ERR_clear_error();
        // Keep the public error code first. Native detail belongs after the message.
        string message = function.StartsWith("ERR_", StringComparison.Ordinal)
            ? function : $"{Library}: {function} failed";
        return new CryptographicException(code == 0 ? message : $"{message} (OpenSSL error 0x{code:x})");
    }

    internal static void Check(int code, string function)
    {
        if (code <= 0)
            throw Error(function);
    }

    internal static byte[] Name(string name)
    {
        if (name.Contains('\0'))
            throw new ArgumentException("NUL in algorithm name");
        return Encoding.ASCII.GetBytes(name + '\0');
    }

    private static Key Accept(nint pointer, bool secret)
    {
        var key = new Key(pointer);
        try
        {
            using var context = NewContext(key);
            Check(EVP_PKEY_public_check(context.DangerousGetHandle()), "EVP_PKEY_public_check");
            if (secret)
                Check(EVP_PKEY_pairwise_check(context.DangerousGetHandle()), "EVP_PKEY_pairwise_check");
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    private static Context NewContext(Key key)
    {
        bool acquired = false;
        try
        {
            key.DangerousAddRef(ref acquired);
            nint p = EVP_PKEY_CTX_new(key.DangerousGetHandle(), 0);
            if (p == 0)
                throw Error("EVP_PKEY_CTX_new");
            return new(p);
        }
        finally
        {
            if (acquired)
                key.DangerousRelease();
        }
    }

    internal static Key Generate(string name, int bits, ReadOnlySpan<byte> exponent)
    {
        Start();
        byte[] algorithm = Name(name);
        nint ctx;
        ctx = EVP_PKEY_CTX_new_from_name(0, algorithm, 0);
        if (ctx == 0)
            throw Error("EVP_PKEY_CTX_new_from_name");
        using var context = new Context(ctx);
        Check(EVP_PKEY_keygen_init(ctx), "EVP_PKEY_keygen_init");
        if (name == "RSA")
        {
            Check(EVP_PKEY_CTX_set_rsa_keygen_bits(ctx, bits), "EVP_PKEY_CTX_set_rsa_keygen_bits");
            nint number;
            number = BN_bin2bn(exponent, exponent.Length, 0);
            if (number == 0)
                throw Error("BN_bin2bn");
            try
            {
                Check(EVP_PKEY_CTX_set1_rsa_keygen_pubexp(ctx, number), "EVP_PKEY_CTX_set1_rsa_keygen_pubexp");
            }
            finally
            {
                BN_clear_free(number);
            }
        }

        // EVP_PKEY_generate reads the initial null to select allocation.
        nint key = 0;
        Check(EVP_PKEY_generate(ctx, ref key), "EVP_PKEY_generate");
        return new(key);
    }

    internal static Key ImportRaw(string name, ReadOnlySpan<byte> data, bool isPrivate)
    {
        Start();
        byte[] algorithm = Name(name);
        nint key;
        key = isPrivate ? EVP_PKEY_new_raw_private_key_ex(0, algorithm, 0, data, (nuint)data.Length) : EVP_PKEY_new_raw_public_key_ex(0, algorithm, 0, data, (nuint)data.Length);
        if (key == 0)
            throw Error(isPrivate ? "EVP_PKEY_new_raw_private_key_ex" : "EVP_PKEY_new_raw_public_key_ex");
        return Accept(key, isPrivate);
    }

    internal static byte[] ExportRaw(Key key, bool isPrivate)
    {
        Start();
        bool acquired = false;
        try
        {
            key.DangerousAddRef(ref acquired);
            nint p = key.DangerousGetHandle();
            nuint n = 0;
            unsafe { Check(isPrivate ? EVP_PKEY_get_raw_private_key(p, null, ref n) : EVP_PKEY_get_raw_public_key(p, null, ref n), "EVP_PKEY_get_raw_key"); }
            byte[] output = new byte[checked((int)n)];
            try
            {
                unsafe
                {
                    fixed (byte* bytes = output)
                        Check(isPrivate ? EVP_PKEY_get_raw_private_key(p, bytes, ref n) : EVP_PKEY_get_raw_public_key(p, bytes, ref n), "EVP_PKEY_get_raw_key");
                }
                return output;
            }
            catch
            {
                CryptographicOperations.ZeroMemory(output);
                throw;
            }
        }
        finally
        {
            if (acquired)
                key.DangerousRelease();
        }
    }

    internal static byte[] Derive(Key key, Key peer)
    {
        Start();
        using var context = NewContext(key);
        nint ctx = context.DangerousGetHandle();
        bool acquired = false;
        try
        {
            peer.DangerousAddRef(ref acquired);
            Check(EVP_PKEY_derive_init(ctx), "EVP_PKEY_derive_init");
            Check(EVP_PKEY_derive_set_peer(ctx, peer.DangerousGetHandle()), "EVP_PKEY_derive_set_peer");
            nuint length = 0;
            unsafe { Check(EVP_PKEY_derive(ctx, null, ref length), "EVP_PKEY_derive"); }
            byte[] output = new byte[checked((int)length)];
            try
            {
                unsafe
                {
                    fixed (byte* p = output)
                        Check(EVP_PKEY_derive(ctx, p, ref length), "EVP_PKEY_derive");
                }
                return output;
            }
            catch
            {
                CryptographicOperations.ZeroMemory(output);
                throw;
            }
        }
        finally
        {
            if (acquired)
                peer.DangerousRelease();
        }
    }

    internal static byte[] Sign(Key key, ReadOnlySpan<byte> data, string? digest, int? salt)
    {
        Start();
        nint h = EVP_MD_CTX_new();
        if (h == 0)
            throw Error("EVP_MD_CTX_new");
        using var owner = new Digest(h);
        bool acquired = false;
        byte[] name = Name(digest ?? "");
        try
        {
            key.DangerousAddRef(ref acquired);
            nint pctx = 0;
            unsafe
            {
                fixed (byte* hash = name)
                    Check(EVP_DigestSignInit_ex(h, out pctx, digest is null ? null : hash, 0, 0, key.DangerousGetHandle(), 0), "EVP_DigestSignInit_ex");
            }
            if (salt.HasValue)
            {
                Check(EVP_PKEY_CTX_set_rsa_padding(pctx, 6), "EVP_PKEY_CTX_set_rsa_padding");
                Check(EVP_PKEY_CTX_set_rsa_pss_saltlen(pctx, salt.Value), "EVP_PKEY_CTX_set_rsa_pss_saltlen");
            }

            nuint size = 0;
            unsafe { Check(EVP_DigestSign(h, null, ref size, data, (nuint)data.Length), "EVP_DigestSign"); }
            byte[] signature = new byte[checked((int)size)];
            unsafe
            {
                fixed (byte* output = signature)
                    Check(EVP_DigestSign(h, output, ref size, data, (nuint)data.Length), "EVP_DigestSign");
            }
            if ((int)size != signature.Length)
                Array.Resize(ref signature, (int)size);
            return signature;
        }
        finally
        {
            if (acquired)
                key.DangerousRelease();
        }
    }

    internal static bool Verify(Key key, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature, string? digest, int? salt)
    {
        Start();
        nint h = EVP_MD_CTX_new();
        if (h == 0)
            throw Error("EVP_MD_CTX_new");
        using var owner = new Digest(h);
        bool acquired = false;
        byte[] name = Name(digest ?? "");
        try
        {
            key.DangerousAddRef(ref acquired);
            nint pctx = 0;
            unsafe
            {
                fixed (byte* hash = name)
                    Check(EVP_DigestVerifyInit_ex(h, out pctx, digest is null ? null : hash, 0, 0, key.DangerousGetHandle(), 0), "EVP_DigestVerifyInit_ex");
            }
            if (salt.HasValue)
            {
                Check(EVP_PKEY_CTX_set_rsa_padding(pctx, 6), "EVP_PKEY_CTX_set_rsa_padding");
                Check(EVP_PKEY_CTX_set_rsa_pss_saltlen(pctx, salt.Value), "EVP_PKEY_CTX_set_rsa_pss_saltlen");
            }

            int status = EVP_DigestVerify(h, signature, (nuint)signature.Length, data, (nuint)data.Length);
            if (status < 0)
                throw Error("EVP_DigestVerify");
            if (status == 0)
                ERR_clear_error();
            return status == 1;
        }
        finally
        {
            if (acquired)
                key.DangerousRelease();
        }
    }

    internal static Key ImportDer(ReadOnlySpan<byte> data, bool isPrivate)
    {
        Start();
        nint key;
        unsafe
        {
            fixed (byte* source = data)
            {
                byte* cursor = source;
                if (isPrivate)
                {
                    nint info = d2i_PKCS8_PRIV_KEY_INFO(0, &cursor, data.Length);
                    if (info == 0)
                        throw Error("d2i_PKCS8_PRIV_KEY_INFO");
                    try
                    {
                        key = EVP_PKCS82PKEY(info);
                    }
                    finally
                    {
                        PKCS8_PRIV_KEY_INFO_free(info);
                    }
                }
                else
                    key = d2i_PUBKEY(0, &cursor, data.Length);
                if (key == 0)
                    throw Error("EVP_PKCS82PKEY or d2i_PUBKEY");
                if (cursor - source != data.Length)
                {
                    EVP_PKEY_free(key);
                    throw new CryptographicException("Trailing key data");
                }
            }
        }

        return Accept(key, isPrivate);
    }

    internal static byte[] ExportDer(Key key, bool isPrivate)
    {
        Start();
        bool held = false;
        nint info = 0;
        try
        {
            key.DangerousAddRef(ref held);
            nint p = key.DangerousGetHandle();
            if (isPrivate)
            {
                info = EVP_PKEY2PKCS8(p);
                if (info == 0)
                    throw Error("EVP_PKEY2PKCS8");
            }

            unsafe
            {
                int size = isPrivate ? i2d_PKCS8_PRIV_KEY_INFO(info, null) : i2d_PUBKEY(p, null);
                if (size <= 0)
                    throw Error("i2d key");
                byte[] output = new byte[size];
                try
                {
                    fixed (byte* bytes = output)
                    {
                        byte* cursor = bytes;
                        int written = isPrivate ? i2d_PKCS8_PRIV_KEY_INFO(info, &cursor) : i2d_PUBKEY(p, &cursor);
                        if (written != size)
                            throw Error("i2d key");
                    }

                    return output;
                }
                catch
                {
                    CryptographicOperations.ZeroMemory(output);
                    throw;
                }
            }
        }
        finally
        {
            if (info != 0)
                PKCS8_PRIV_KEY_INFO_free(info);
            if (held)
                key.DangerousRelease();
        }
    }

    internal static byte[] Oaep(Key key, ReadOnlySpan<byte> input, ReadOnlySpan<byte> label, string digest, bool encrypt)
    {
        Start();
        using var context = NewContext(key);
        nint p = context.DangerousGetHandle();
        Check(encrypt ? EVP_PKEY_encrypt_init(p) : EVP_PKEY_decrypt_init(p), encrypt ? "EVP_PKEY_encrypt_init" : "EVP_PKEY_decrypt_init");
        Check(EVP_PKEY_CTX_set_rsa_padding(p, 4), "EVP_PKEY_CTX_set_rsa_padding");
        byte[] algorithm = Name(digest);
        Check(EVP_PKEY_CTX_set_rsa_oaep_md_name(p, algorithm, 0), "EVP_PKEY_CTX_set_rsa_oaep_md_name");
        Check(EVP_PKEY_CTX_set_rsa_mgf1_md_name(p, algorithm, 0), "EVP_PKEY_CTX_set_rsa_mgf1_md_name");

        if (!label.IsEmpty)
        {
            nint allocation = CRYPTO_malloc((nuint)label.Length, 0, 0);
            if (allocation == 0)
                throw Error("CRYPTO_malloc");
            unsafe { label.CopyTo(new Span<byte>((void*)allocation, label.Length)); }
            if (EVP_PKEY_CTX_set0_rsa_oaep_label(p, allocation, label.Length) <= 0)
            {
                unsafe { CryptographicOperations.ZeroMemory(new Span<byte>((void*)allocation, label.Length)); }
                CRYPTO_free(allocation, 0, 0);
                throw Error("EVP_PKEY_CTX_set0_rsa_oaep_label");
            }
        }

        nuint n = 0;
        unsafe { Check(encrypt ? EVP_PKEY_encrypt(p, null, ref n, input, (nuint)input.Length) : EVP_PKEY_decrypt(p, null, ref n, input, (nuint)input.Length), "EVP_PKEY_encrypt or EVP_PKEY_decrypt"); }
        byte[] output = new byte[checked((int)n)];
        try
        {
            unsafe
            {
                fixed (byte* target = output)
                    Check(encrypt ? EVP_PKEY_encrypt(p, target, ref n, input, (nuint)input.Length) : EVP_PKEY_decrypt(p, target, ref n, input, (nuint)input.Length), "EVP_PKEY_encrypt or EVP_PKEY_decrypt");
            }
            if (n != (nuint)output.Length)
            {
                byte[] exact = output.AsSpan(0, checked((int)n)).ToArray();
                if (!encrypt)
                    CryptographicOperations.ZeroMemory(output);
                return exact;
            }

            return output;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(output);
            throw;
        }
    }

    private static nint FetchAes(int size, string mode)
    {
        if (size is not (16 or 24 or 32)) throw new ArgumentException("Invalid AES key length");
        byte[] name = Name(FormattableString.Invariant($"AES-{size * 8}-{mode}"));
        nint cipher = EVP_CIPHER_fetch(0, name, 0);
        if (cipher == 0) throw Error("EVP_CIPHER_fetch");
        return cipher;
    }

    internal static byte[] Gcm(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> aad, ReadOnlySpan<byte> data, (int TagSize, bool Encrypt) mode)
    {
        var (tagSize, encrypt) = mode;
        Start();
        if (tagSize is not (4 or 8 or 12 or 13 or 14 or 15 or 16))
            throw new ArgumentException("Invalid GCM tag size");
        if (!encrypt && data.Length < tagSize)
            throw new CryptographicException("Invalid authentication tag");
        nint cipher = FetchAes(key.Length, "GCM");
        nint ctx = 0;
        byte[]? output = null;
        try
        {
            ctx = EVP_CIPHER_CTX_new();
            if (ctx == 0) throw Error("EVP_CIPHER_CTX_new");
            int plainLength = encrypt ? data.Length : data.Length - tagSize;
            output = new byte[encrypt ? checked(plainLength + tagSize) : plainLength];
            unsafe { Check(EVP_CipherInit_ex(ctx, cipher, 0, null, null, encrypt ? 1 : 0), "EVP_CipherInit_ex"); }
            Check(EVP_CIPHER_CTX_ctrl(ctx, 9, iv.Length, 0), "EVP_CIPHER_CTX_ctrl IV length");
            unsafe
            {
                fixed (byte* k = key, v = iv)
                    Check(EVP_CipherInit_ex(ctx, 0, 0, k, v, encrypt ? 1 : 0), "EVP_CipherInit_ex");
            }
            int ignored = 0;
            if (!aad.IsEmpty)
                Check(EVP_CipherUpdate(ctx, default, out ignored, aad, aad.Length), "EVP_CipherUpdate AAD");
            unsafe
            {
                fixed (byte* source = data, target = output)
                {
                    if (!encrypt)
                        Check(EVP_CIPHER_CTX_ctrl(ctx, 0x11, tagSize, (nint)(source + plainLength)), "EVP_CIPHER_CTX_ctrl set tag");
                    int count = 0, tail = 0;
                    Span<byte> final = stackalloc byte[16];
                    if (plainLength != 0)
                        Check(EVP_CipherUpdate(ctx, output, out count, data, plainLength), "EVP_CipherUpdate");
                    Check(EVP_CipherFinal_ex(ctx, final, out tail), "EVP_CipherFinal_ex");
                    if (count + tail != plainLength)
                        throw new CryptographicException("Unexpected GCM output length");
                    if (encrypt)
                        Check(EVP_CIPHER_CTX_ctrl(ctx, 0x10, tagSize, (nint)(target + plainLength)), "EVP_CIPHER_CTX_ctrl get tag");
                }
            }

            return output;
        }
        catch
        {
            if (output is not null)
                CryptographicOperations.ZeroMemory(output);
            throw;
        }
        finally
        {
            if (ctx != 0) EVP_CIPHER_CTX_free(ctx);
            EVP_CIPHER_free(cipher);
        }
    }

    internal static bool IsA(Key key, string algorithm)
    {
        Start();
        bool acquired = false;
        byte[] name = Name(algorithm);
        try
        {
            key.DangerousAddRef(ref acquired);
            return EVP_PKEY_is_a(key.DangerousGetHandle(), name) == 1;
        }
        finally
        {
            if (acquired)
                key.DangerousRelease();
        }
    }
}
