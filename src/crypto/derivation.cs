namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;

internal static partial class CryptoEvpNative
{
    [LibraryImport(Library, EntryPoint = "EVP_PBE_scrypt")]
    internal static partial int Scrypt(ReadOnlySpan<byte> password, nuint passwordLength, ReadOnlySpan<byte> salt, nuint saltLength,
        ulong n, ulong r, ulong p, ulong maxMemory, Span<byte> output, nuint outputLength);
}
public static partial class crypto_native
{
    public sealed class Cost : IDisposable
    {
        public void Dispose() { }
        internal readonly ulong N, R, P, Maximum;
        public Cost(uint? n, uint? r, uint? p, uint? maximum)
        { N = n ?? 16384; R = r ?? 8; P = p ?? 1; Maximum = maximum ?? 33554432; }
    }
    public static byte[] pbkdf2SyncNative(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, uint iterations, uint keylen, string digest)
    {
        if (iterations == 0 || iterations > int.MaxValue)
            throw new ArgumentException("ERR_OUT_OF_RANGE: Invalid iteration count");
        if (keylen > int.MaxValue) throw new ArgumentException("ERR_OUT_OF_RANGE: PBKDF2 result does not fit an int");
        if (HashName(digest) is not { } name || name == HashAlgorithmName.MD5)
            return CryptoEvpNative.Pbkdf(password, salt, (int)iterations, (int)keylen, digest);
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, (int)iterations, name, (int)keylen);
    }
    public static async Task<byte[]> pbkdf2Native(byte[] password, byte[] salt, uint iterations, uint keylen, string digest)
    {
        return await Task.Run(() => { try { return pbkdf2SyncNative(password, salt, iterations, keylen, digest); } finally { CryptographicOperations.ZeroMemory(password); } });
    }
    internal static void CheckHkdfLength(int length, int digestBytes)
    {
        if (digestBytes <= 0 || length > 255L * digestBytes)
            throw new ArgumentException("ERR_CRYPTO_INVALID_KEYLEN: Invalid key length");
    }

    public static byte[] hkdfSyncNative(string digest, ReadOnlySpan<byte> key, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> info, uint length)
    {
        if (info.Length > 1024) throw new ArgumentException("ERR_OUT_OF_RANGE: Invalid HKDF info length");
        if (length > int.MaxValue) throw new ArgumentException("ERR_CRYPTO_INVALID_KEYLEN: Invalid key length");
        if (HashName(digest) is not { } name)
            return CryptoEvpNative.Hkdf(key, salt, info, (int)length, digest);
        int digestBytes = name.Name switch
        {
            "SHA1" => 20, "SHA256" or "SHA3-256" => 32, "SHA384" or "SHA3-384" => 48,
            "SHA512" or "SHA3-512" => 64, "MD5" => 16, _ => throw new ArgumentException("ERR_CRYPTO_INVALID_DIGEST")
        };
        CheckHkdfLength((int)length, digestBytes);
        if (length == 0) return [];
        byte[] output = new byte[(int)length];
        try { HKDF.DeriveKey(name, key, output, salt, info); }
        catch { CryptographicOperations.ZeroMemory(output); throw; }
        return output;
    }
    public static async Task<byte[]> hkdfNative(string digest, byte[] key, byte[] salt, byte[] info, uint length)
    {
        return await Task.Run(() => { try { return hkdfSyncNative(digest, key, salt, info, length); } finally { CryptographicOperations.ZeroMemory(key); } });
    }
    public static byte[] scryptBytes(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, uint keylen, Cost cost)
    {
        using var consumed = cost;
        if (keylen > int.MaxValue) throw new ArgumentException("ERR_OUT_OF_RANGE: Invalid scrypt key length");
        byte[] output = new byte[(int)keylen];
        CryptoEvp.Start("scrypt");
        int result = CryptoEvpNative.Scrypt(password, (nuint)password.Length, salt, (nuint)salt.Length,
            cost.N, cost.R, cost.P, cost.Maximum, output, (nuint)output.Length);
        if (result != 1) { CryptographicOperations.ZeroMemory(output); throw CryptoEvp.Error("ERR_CRYPTO_INVALID_SCRYPT_PARAMS: Invalid scrypt parameters"); }
        return output;
    }
    public static async Task<byte[]> scryptJob(byte[] password, byte[] salt, uint keylen, Cost cost)
    {
        return await Task.Run(() => { try { return scryptBytes(password, salt, keylen, cost); } finally { CryptographicOperations.ZeroMemory(password); } });
    }
}

internal static partial class CryptoEvpNative
{
    [LibraryImport(Library, EntryPoint = "EVP_KDF_fetch")] private static partial nint KdfFetch(nint lib, ReadOnlySpan<byte> name, nint properties);
    [LibraryImport(Library, EntryPoint = "EVP_KDF_free")] private static partial void KdfFree(nint kdf);
    [LibraryImport(Library, EntryPoint = "EVP_KDF_CTX_new")] private static partial nint KdfContext(nint kdf);
    [LibraryImport(Library, EntryPoint = "EVP_KDF_CTX_free")] private static partial void KdfContextFree(nint context);
    [LibraryImport(Library, EntryPoint = "EVP_KDF_derive")] private unsafe static partial int KdfDerive(nint context, Span<byte> output, nuint length, Parameter* options);
    [LibraryImport(Library, EntryPoint = "PKCS5_PBKDF2_HMAC")] private static partial int Pbkdf(ReadOnlySpan<byte> pass, int passlen, ReadOnlySpan<byte> salt, int saltlen, int iterations, nint md, int size, Span<byte> output);
    [LibraryImport(Library)] private static partial ulong EVP_MD_get_flags(nint md);
    private static void RequireFixedDigest(nint md)
    {
        const ulong Xof = 2;
        if ((EVP_MD_get_flags(md) & Xof) != 0)
            throw new CryptographicException("ERR_OSSL_XOF_DIGESTS_NOT_ALLOWED: Variable length digest");
    }
    internal static byte[] Pbkdf(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, int iterations, int size, string digest)
    {
        CryptoEvp.Start();
        if (digest.Contains('\0')) throw new CryptographicException("ERR_CRYPTO_INVALID_DIGEST: Invalid digest");
        byte[] name = System.Text.Encoding.UTF8.GetBytes(digest + '\0');
        byte[] output = new byte[size];
        nint md = EVP_MD_fetch(0, name, 0);
        if (md == 0) throw CryptoEvp.Error("ERR_CRYPTO_INVALID_DIGEST: " + digest);
        try
        {
            RequireFixedDigest(md);
            int result = Pbkdf(password, password.Length, salt, salt.Length, iterations, md, size, output);
            if (result != 1) throw CryptoEvp.Error("ERR_CRYPTO_OPERATION_FAILED: PBKDF2 failed");
            return output;
        }
        catch { CryptographicOperations.ZeroMemory(output); throw; }
        finally { EVP_MD_free(md); }
    }
    internal static byte[] Hkdf(ReadOnlySpan<byte> key, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> info, int size, string digest)
    {
        CryptoEvp.Start();
        if (digest.Contains('\0')) throw new CryptographicException("ERR_CRYPTO_INVALID_DIGEST: Invalid digest");
        byte[] algorithm = System.Text.Encoding.UTF8.GetBytes(digest + '\0');
        byte[] method = "HKDF\0"u8.ToArray(), aName = "digest\0"u8.ToArray(), kName = "key\0"u8.ToArray(), sName = "salt\0"u8.ToArray(), iName = "info\0"u8.ToArray();
        nint md = EVP_MD_fetch(0, algorithm, 0);
        if (md == 0) throw CryptoEvp.Error("ERR_CRYPTO_INVALID_DIGEST: " + digest);
        try
        {
            RequireFixedDigest(md);
            crypto_native.CheckHkdfLength(size, EVP_MD_get_size(md));
        }
        finally { EVP_MD_free(md); }
        if (size == 0) return [];
        byte[] result = new byte[size];
        // The parameter array borrows each name and value through KdfDerive.
        unsafe
        {
            fixed (byte* a = algorithm, an = aName, kn = kName, sn = sName, inn = iName, k = key, s = salt, inf = info)
            {
                nint kdf = KdfFetch(0, method, 0);
                if (kdf == 0) throw CryptoEvp.Error("ERR_CRYPTO_OPERATION_FAILED: HKDF unavailable");
                nint context = 0;
                try
                {
                    context = KdfContext(kdf);
                    if (context == 0) throw CryptoEvp.Error("EVP_KDF_CTX_new");
                    byte empty = 0;
                    Parameter* values = stackalloc Parameter[5];
                    values[0] = new() { Key = an, Type = 4, Data = a, Size = (nuint)(algorithm.Length - 1), Returned = nuint.MaxValue };
                    values[1] = new() { Key = kn, Type = 5, Data = key.Length == 0 ? &empty : k, Size = (nuint)key.Length, Returned = nuint.MaxValue };
                    values[2] = new() { Key = sn, Type = 5, Data = salt.Length == 0 ? &empty : s, Size = (nuint)salt.Length, Returned = nuint.MaxValue };
                    values[3] = new() { Key = inn, Type = 5, Data = info.Length == 0 ? &empty : inf, Size = (nuint)info.Length, Returned = nuint.MaxValue };
                    values[4] = default;
                    int ok = KdfDerive(context, result, (nuint)size, values);
                    if (ok != 1) throw CryptoEvp.Error("ERR_CRYPTO_OPERATION_FAILED: HKDF failed");
                    return result;
                }
                catch { CryptographicOperations.ZeroMemory(result); throw; }
                finally
                {
                    if (context != 0) { KdfContextFree(context); }
                    KdfFree(kdf);
                }
            }
        }
    }
}
