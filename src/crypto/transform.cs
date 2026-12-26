using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using static CryptoEvpNative;

internal static unsafe partial class CryptoEvpNative
{
    [LibraryImport(Library)] internal static partial int EVP_CIPHER_get_key_length(nint cipher);
    [LibraryImport(Library)] internal static partial int EVP_CIPHER_get_iv_length(nint cipher);
    [LibraryImport(Library)] internal static partial ulong EVP_CIPHER_get_flags(nint cipher);
    [LibraryImport(Library)] internal static partial int EVP_CIPHER_CTX_set_padding(nint ctx, int pad);
}

public static partial class crypto_state
{
    public sealed class CipherHandle : Transform
    {
        internal CipherHandle(string name, ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) : base(name, key, iv, true) { }
    }

    public sealed class DecipherHandle : Transform
    {
        internal DecipherHandle(string name, ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) : base(name, key, iv, false) { }
    }

    // Node permits changing padding after update, setting AAD separately and
    // supplying the expected tag at the end. These require a live cipher context.
    public abstract unsafe class Transform : SafeHandle
    {
        private readonly bool encrypt, authenticated;
        private readonly List<byte[]> pending = [];
        private int total;
        private byte[]? tag;
        private bool tagged;
        public override bool IsInvalid => handle == IntPtr.Zero;
        private static Exception State() => new InvalidOperationException("ERR_CRYPTO_INVALID_STATE: Invalid state");
        private nint Active => IsClosed || IsInvalid ? throw State() : handle;

        internal Transform(string name, ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv, bool encrypt)
            : base(IntPtr.Zero, true)
        {
            CryptoEvp.Start("createCipheriv");
            this.encrypt = encrypt;
            nint cipher;
            fixed (byte* label = CryptoEvp.Name(name)) cipher = EVP_CIPHER_fetch(0, label, 0);
            if (cipher == 0) throw CryptoEvp.Error("ERR_CRYPTO_UNKNOWN_CIPHER: " + name);
            try
            {
                if (key.Length != EVP_CIPHER_get_key_length(cipher))
                    throw new ArgumentException("ERR_CRYPTO_INVALID_KEYLEN: Invalid key length");
                authenticated = (EVP_CIPHER_get_flags(cipher) & 0x200000UL) != 0;
                if (authenticated ? iv.IsEmpty : iv.Length != EVP_CIPHER_get_iv_length(cipher))
                    throw new ArgumentException("ERR_CRYPTO_INVALID_IV: Invalid initialization vector");
                SetHandle(EVP_CIPHER_CTX_new());
                if (IsInvalid) throw CryptoEvp.Error("EVP_CIPHER_CTX_new");
                int direction = encrypt ? 1 : 0;
                CryptoEvp.Check(EVP_CipherInit_ex(handle, cipher, 0, null, null, direction), "EVP_CipherInit_ex");
                if (authenticated) Control(9, iv.Length, 0);
                fixed (byte* k = key, v = iv)
                    CryptoEvp.Check(EVP_CipherInit_ex(handle, 0, 0, k, v, direction), "Cipher key and IV");
            }
            catch { Dispose(); throw; }
            finally { EVP_CIPHER_free(cipher); }
        }

        private void Control(int op, int size, nint value) =>
            CryptoEvp.Check(EVP_CIPHER_CTX_ctrl(Active, op, size, value), "EVP_CIPHER_CTX_ctrl");

        internal void Padding(bool enabled)
        {
            CryptoEvp.Start();
            CryptoEvp.Check(EVP_CIPHER_CTX_set_padding(Active, enabled ? 1 : 0), "Cipher padding");
            GC.KeepAlive(this);
        }

        internal void Aad(ReadOnlySpan<byte> bytes)
        {
            if (!authenticated) throw State();
            CryptoEvp.Start();
            int length;
            fixed (byte* source = bytes)
                CryptoEvp.Check(EVP_CipherUpdate(Active, null, &length, source, bytes.Length), "Cipher AAD");
            GC.KeepAlive(this);
        }

        internal void SetTag(ReadOnlySpan<byte> bytes)
        {
            if (!authenticated || encrypt || tagged) throw State();
            if (bytes.Length != 16) throw new ArgumentException("ERR_CRYPTO_INVALID_AUTH_TAG: Expected a 16 byte tag");
            CryptoEvp.Start();
            fixed (byte* source = bytes) Control(0x11, bytes.Length, (nint)source);
            tagged = true;
        }

        internal byte[] GetTag() => tag == null ? throw State() : (byte[])tag.Clone();

        internal byte[] Update(ReadOnlySpan<byte> bytes)
        {
            CryptoEvp.Start();
            byte[] output = new byte[checked(bytes.Length + 32)];
            try
            {
                int written;
                fixed (byte* src = bytes, dest = output)
                    CryptoEvp.Check(EVP_CipherUpdate(Active, dest, &written, src, bytes.Length), "Cipher update");
                var chunk = output.AsSpan(0, written);
                if (authenticated && !encrypt)
                {
                    total = checked(total + written);
                    if (written > 0) pending.Add(chunk.ToArray());
                    return [];
                }
                return chunk.ToArray();
            }
            catch { Dispose(); throw; }
            finally { CryptographicOperations.ZeroMemory(output); GC.KeepAlive(this); }
        }

        internal byte[] Finish()
        {
            CryptoEvp.Start();
            Span<byte> tail = stackalloc byte[32];
            try
            {
                int length;
                if (authenticated && !encrypt && !tagged) throw new CryptographicException("Unsupported state or unable to authenticate data");
                fixed (byte* dest = tail)
                    CryptoEvp.Check(EVP_CipherFinal_ex(Active, dest, &length), authenticated && !encrypt
                        ? "Unsupported state or unable to authenticate data" : "Cipher finalization");
                if (authenticated && encrypt)
                {
                    var saved = new byte[16];
                    fixed (byte* bytes = saved) Control(0x10, saved.Length, (nint)bytes);
                    tag = saved;
                }
                byte[] result = new byte[checked(total + length)];
                int offset = 0;
                foreach (byte[] chunk in pending)
                {
                    chunk.CopyTo(result, offset);
                    offset += chunk.Length;
                }
                tail[..length].CopyTo(result.AsSpan(total));
                return result;
            }
            finally { CryptographicOperations.ZeroMemory(tail); Dispose(); }
        }

        protected override bool ReleaseHandle()
        {
            foreach (byte[] chunk in pending) CryptographicOperations.ZeroMemory(chunk);
            pending.Clear();
            EVP_CIPHER_CTX_free(handle);
            return true;
        }
    }
}
