namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using static CryptoEvpNative;

internal static partial class CryptoEvpNative
{
    [LibraryImport(Library)] internal static partial int EVP_CIPHER_get_key_length(nint cipher);
    [LibraryImport(Library)] internal static partial int EVP_CIPHER_get_block_size(nint cipher);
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
    public abstract class Transform : SafeHandle
    {
        private readonly bool encrypt, authenticated;
        private readonly int blockSize;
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
            cipher = EVP_CIPHER_fetch(0, CryptoEvp.Name(name), 0);
            if (cipher == 0) throw CryptoEvp.Error("ERR_CRYPTO_UNKNOWN_CIPHER: " + name);
            try
            {
                if (key.Length != EVP_CIPHER_get_key_length(cipher))
                    throw new ArgumentException("ERR_CRYPTO_INVALID_KEYLEN: Invalid key length");
                blockSize = EVP_CIPHER_get_block_size(cipher);
                if (blockSize < 1 || blockSize > 32) throw new CryptographicException("Invalid cipher block size");
                authenticated = (EVP_CIPHER_get_flags(cipher) & 0x200000UL) != 0;
                if (authenticated ? iv.IsEmpty : iv.Length != EVP_CIPHER_get_iv_length(cipher))
                    throw new ArgumentException("ERR_CRYPTO_INVALID_IV: Invalid initialization vector");
                SetHandle(EVP_CIPHER_CTX_new());
                if (IsInvalid) throw CryptoEvp.Error("EVP_CIPHER_CTX_new");
                int direction = encrypt ? 1 : 0;
                unsafe { CryptoEvp.Check(EVP_CipherInit_ex(handle, cipher, 0, null, null, direction), "EVP_CipherInit_ex"); }
                if (authenticated) Control(9, iv.Length, 0);
                unsafe
                {
                    fixed (byte* k = key, v = iv)
                        CryptoEvp.Check(EVP_CipherInit_ex(handle, 0, 0, k, v, direction), "Cipher key and IV");
                }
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
            CryptoEvp.Check(EVP_CipherUpdate(Active, default, out length, bytes, bytes.Length), "Cipher AAD");
            GC.KeepAlive(this);
        }

        internal void SetTag(ReadOnlySpan<byte> bytes)
        {
            if (!authenticated || encrypt || tagged) throw State();
            if (bytes.Length != 16) throw new ArgumentException("ERR_CRYPTO_INVALID_AUTH_TAG: Expected a 16 byte tag");
            CryptoEvp.Start();
            unsafe { fixed (byte* source = bytes) Control(0x11, bytes.Length, (nint)source); }
            tagged = true;
        }

        internal byte[] GetTag() => tag == null ? throw State() : (byte[])tag.Clone();

        internal byte[] Update(ReadOnlySpan<byte> bytes)
        {
            CryptoEvp.Start();
            if (IsClosed || IsInvalid) throw new InvalidOperationException("Trying to add data in unsupported state");
            int capacity = blockSize == 1 ? bytes.Length : checked(bytes.Length + blockSize);
            byte[] output = GC.AllocateUninitializedArray<byte>(capacity);
            try
            {
                int written;
                // Null output means AAD even when the input is empty.
                Span<byte> destination = output.Length == 0 ? stackalloc byte[1] : output;
                CryptoEvp.Check(EVP_CipherUpdate(Active, destination, out written, bytes, bytes.Length), "Cipher update");
                if (written != output.Length) Array.Resize(ref output, written);
                return output;
            }
            catch
            {
                if (!encrypt) CryptographicOperations.ZeroMemory(output);
                Dispose();
                throw;
            }
            finally { GC.KeepAlive(this); }
        }

        internal byte[] Finish()
        {
            CryptoEvp.Start();
            nint context = Active;
            Span<byte> tail = stackalloc byte[32];
            try
            {
                int length;
                if (authenticated && !encrypt && !tagged) throw new CryptographicException("Unsupported state or unable to authenticate data");
                int status;
                status = EVP_CipherFinal_ex(context, tail, out length);
                if (status <= 0 && authenticated && !encrypt)
                {
                    ERR_clear_error();
                    throw new CryptographicException("Unsupported state or unable to authenticate data");
                }
                CryptoEvp.Check(status, "Cipher finalization");
                if (authenticated && encrypt)
                {
                    var saved = new byte[16];
                    unsafe { fixed (byte* bytes = saved) Control(0x10, saved.Length, (nint)bytes); }
                    tag = saved;
                }
                return tail[..length].ToArray();
            }
            finally { CryptographicOperations.ZeroMemory(tail); Dispose(); }
        }

        protected override bool ReleaseHandle()
        {
            EVP_CIPHER_CTX_free(handle);
            return true;
        }
    }
}
