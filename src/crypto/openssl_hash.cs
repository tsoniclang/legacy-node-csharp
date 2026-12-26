namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

internal static partial class CryptoEvpNative
{
    [StructLayout(LayoutKind.Sequential)] internal struct Parameter
    {
        internal unsafe byte* Key;
        internal uint Type;
        internal unsafe void* Data;
        internal nuint Size, Returned;
    }
    [LibraryImport(Library)] internal static partial nint EVP_MD_fetch(nint lib, ReadOnlySpan<byte> name, nint properties);
    [LibraryImport(Library)] internal static partial void EVP_MD_free(nint md);
    [LibraryImport(Library)] internal static partial int EVP_DigestInit_ex(nint ctx, nint md, nint impl);
    [LibraryImport(Library)] internal static partial int EVP_MD_CTX_copy_ex(nint dest, nint source);
    [LibraryImport(Library)] internal static partial int EVP_DigestUpdate(nint ctx, ReadOnlySpan<byte> data, nuint length);
    [LibraryImport(Library)] internal static partial int EVP_DigestFinal_ex(nint ctx, Span<byte> output, out uint length);
    [LibraryImport(Library)] internal static partial nint EVP_MAC_fetch(nint lib, ReadOnlySpan<byte> name, nint props);
    [LibraryImport(Library)] internal static partial void EVP_MAC_free(nint mac);
    [LibraryImport(Library)] internal static partial nint EVP_MAC_CTX_new(nint mac);
    [LibraryImport(Library)] internal static partial void EVP_MAC_CTX_free(nint ctx);
    [LibraryImport(Library)] internal unsafe static partial int EVP_MAC_init(nint ctx, byte* key, nuint length, Parameter* parameters);
    [LibraryImport(Library)] internal static partial int EVP_MAC_update(nint ctx, ReadOnlySpan<byte> data, nuint length);
    [LibraryImport(Library)] internal static partial int EVP_MAC_final(nint ctx, Span<byte> output, out nuint length, nuint size);
    [LibraryImport(Library)] internal static partial nuint EVP_MAC_CTX_get_mac_size(nint ctx);
    [LibraryImport(Library)] internal static partial int OPENSSL_init_crypto(ulong flags, nint settings);
    [LibraryImport(Library)] internal unsafe static partial void OBJ_NAME_do_all_sorted(int type, delegate* unmanaged<nint, nint, void> callback, nint state);
    [LibraryImport(Library)] internal static partial int EVP_MD_get_size(nint md);
}

internal sealed class OpenSslHash : IDisposable
{
    private nint context;
    private readonly int size;
    private readonly bool mac;
    private static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value + '\0');
    private static void Require(int ok) { if (ok != 1) throw CryptoEvp.Error("ERR_CRYPTO_INVALID_DIGEST: OpenSSL digest"); }
    internal OpenSslHash(string name, bool mac, ReadOnlySpan<byte> key)
    {
        CryptoEvp.Start("createHash");
        if (name.Contains('\0')) throw new ArgumentException("ERR_CRYPTO_INVALID_DIGEST: Invalid digest name");
        byte[] algorithm = Utf8(name);
        this.mac = mac;
        if (!mac)
        {
            nint md = CryptoEvpNative.EVP_MD_fetch(0, algorithm, 0);
            if (md == 0) throw CryptoEvp.Error("ERR_CRYPTO_INVALID_DIGEST: " + name);
            try
            {
                size = CryptoEvpNative.EVP_MD_get_size(md);
                if (size <= 0) throw CryptoEvp.Error("EVP_MD_get_size");
                context = CryptoEvpNative.EVP_MD_CTX_new();
                if (context == 0) throw CryptoEvp.Error("OpenSSL allocation");
                Require(CryptoEvpNative.EVP_DigestInit_ex(context, md, 0));
            }
            catch { Dispose(); throw; }
            finally { CryptoEvpNative.EVP_MD_free(md); }
        }
        else
        {
            byte[] hmac = Utf8("HMAC"), digest = Utf8("digest");
            // OSSL_PARAM stores pointers to both labels until MAC initialization returns.
            unsafe
            {
                fixed (byte* label = algorithm, field = digest, secret = key)
                {
                    nint obj = CryptoEvpNative.EVP_MAC_fetch(0, hmac, 0);
                    if (obj == 0) throw CryptoEvp.Error("ERR_CRYPTO_INVALID_DIGEST: " + name);
                    try
                    {
                        context = CryptoEvpNative.EVP_MAC_CTX_new(obj);
                        if (context == 0) throw CryptoEvp.Error("OpenSSL allocation");
                        CryptoEvpNative.Parameter* options = stackalloc CryptoEvpNative.Parameter[2];
                        options[0] = new() { Key = field, Type = 4, Data = label, Size = (nuint)(algorithm.Length - 1), Returned = nuint.MaxValue };
                        options[1] = default;
                        byte placeholder = 0;
                        Require(CryptoEvpNative.EVP_MAC_init(context, key.IsEmpty ? &placeholder : secret, (nuint)key.Length, options));
                    }
                    catch { Dispose(); throw; }
                    finally { CryptoEvpNative.EVP_MAC_free(obj); }
                }
            }
        }
    }
    private OpenSslHash(nint context, int size) { this.context = context; this.size = size; }
    internal OpenSslHash Clone()
    {
        CryptoEvp.Start();
        if (context == 0 || mac) throw new InvalidOperationException("ERR_CRYPTO_HASH_FINALIZED: Digest already called");
        nint copy = CryptoEvpNative.EVP_MD_CTX_new();
        if (copy == 0) throw CryptoEvp.Error("OpenSSL allocation");
        var result = new OpenSslHash(copy, size);
        try { Require(CryptoEvpNative.EVP_MD_CTX_copy_ex(copy, context)); return result; }
        catch { result.Dispose(); throw; }
        finally { GC.KeepAlive(this); }
    }
    internal void Append(ReadOnlySpan<byte> data)
    {
        CryptoEvp.Start();
        if (context == 0) throw new InvalidOperationException("ERR_CRYPTO_HASH_FINALIZED: Digest already called");
        try { Require(mac ? CryptoEvpNative.EVP_MAC_update(context, data, (nuint)data.Length) : CryptoEvpNative.EVP_DigestUpdate(context, data, (nuint)data.Length)); }
        finally { GC.KeepAlive(this); }
    }
    internal byte[] Finish()
    {
        CryptoEvp.Start();
        if (context == 0) throw new InvalidOperationException("ERR_CRYPTO_HASH_FINALIZED: Digest already called");
        try
        {
            int length = mac ? checked((int)CryptoEvpNative.EVP_MAC_CTX_get_mac_size(context)) : size;
            byte[] output = new byte[length];
            if (mac) { nuint n = 0; Require(CryptoEvpNative.EVP_MAC_final(context, output, out n, (nuint)length)); Array.Resize(ref output, checked((int)n)); }
            else { uint n = 0; Require(CryptoEvpNative.EVP_DigestFinal_ex(context, output, out n)); Array.Resize(ref output, checked((int)n)); }
            return output;
        }
        finally { Dispose(); }
    }
    ~OpenSslHash() { Dispose(); }
    public void Dispose()
    {
        GC.SuppressFinalize(this);
        nint value = context; context = 0;
        if (value == 0) return;
        if (mac) CryptoEvpNative.EVP_MAC_CTX_free(value); else CryptoEvpNative.EVP_MD_CTX_free(value);
    }
}

internal static class OpenSslDigests
{
    [StructLayout(LayoutKind.Sequential)] private struct Entry { internal int Type, Alias; internal nint Name, Data; }
    private sealed class Collection : System.Collections.Generic.List<string> { internal Exception? Failure; }
    [UnmanagedCallersOnly]
    private static void Collect(nint item, nint data)
    {
        var list = (Collection)GCHandle.FromIntPtr(data).Target!;
        try
        {
            unsafe
            {
                var row = (Entry*)item;
                string? text = Marshal.PtrToStringUTF8(row->Name);
                if (text is not null) list.Add(text);
            }
        }
        catch (Exception e) { list.Failure = e; }
    }
    internal static string[] Names(bool hashes)
    {
        CryptoEvp.Start(hashes ? "getHashes" : "getCiphers");
        if (CryptoEvpNative.OPENSSL_init_crypto(0x0c, 0) != 1) throw CryptoEvp.Error("ERR_CRYPTO_OPERATION_FAILED: Algorithm registration");
        var labels = new Collection();
        var handle = GCHandle.Alloc(labels);
        try { unsafe { CryptoEvpNative.OBJ_NAME_do_all_sorted(hashes ? 1 : 2, &Collect, GCHandle.ToIntPtr(handle)); } }
        finally { handle.Free(); }
        if (labels.Failure != null) throw labels.Failure;
        var result = new System.Collections.Generic.List<string>();
        foreach (string name in labels)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(name + '\0');
            nint md = hashes ? CryptoEvpNative.EVP_MD_fetch(0, bytes, 0) : CryptoEvpNative.EVP_CIPHER_fetch(0, bytes, 0);
            if (md != 0) { if (hashes) CryptoEvpNative.EVP_MD_free(md); else CryptoEvpNative.EVP_CIPHER_free(md); result.Add(name); }
            else CryptoEvpNative.ERR_clear_error();
        }
        return [.. result];
    }
}

internal sealed class CryptoDigest : IDisposable
{
    private IncrementalHash? managed;
    private OpenSslHash? native;
    internal CryptoDigest(string name)
    {
        if (crypto_native.HashName(name) is { } algorithm) managed = IncrementalHash.CreateHash(algorithm);
        else native = new OpenSslHash(name, false, default);
    }
    internal CryptoDigest(string name, ReadOnlySpan<byte> key)
    {
        if (crypto_native.HashName(name) is { } algorithm) managed = IncrementalHash.CreateHMAC(algorithm, key);
        else native = new OpenSslHash(name, true, key);
    }
    private CryptoDigest(IncrementalHash? managed, OpenSslHash? native) { this.managed = managed; this.native = native; }
    internal CryptoDigest Clone() => new(managed?.Clone(), native?.Clone());
    internal void Append(ReadOnlySpan<byte> data)
    {
        if (managed is not null) managed.AppendData(data);
        else if (native is not null) native.Append(data);
        else throw new InvalidOperationException("ERR_CRYPTO_HASH_FINALIZED: Digest already called");
    }
    internal byte[] Finish()
    {
        try
        {
            if (managed is not null) return managed.GetHashAndReset();
            if (native is not null) return native.Finish();
            throw new InvalidOperationException("ERR_CRYPTO_HASH_FINALIZED: Digest already called");
        }
        finally { Dispose(); }
    }
    public void Dispose() { managed?.Dispose(); native?.Dispose(); managed = null; native = null; }
}
