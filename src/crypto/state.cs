namespace tsonic.node_csharp;
using System;
using System.Security.Cryptography;

public static partial class crypto_state
{
    public sealed class KeyObjectHandle : IDisposable
    {
        internal readonly string Kind;
        internal readonly string? Algorithm;
        internal readonly AsymmetricAlgorithm? Managed;
        internal readonly CryptoEvp.Key? Native;
        internal readonly byte[]? Secret;
        internal KeyObjectHandle(ReadOnlySpan<byte> secret)
        {
            Secret = secret.ToArray();
            Kind = "secret";
        }
        internal KeyObjectHandle(string kind, string algorithm, AsymmetricAlgorithm key)
        {
            Kind = kind;
            Algorithm = algorithm;
            Managed = key;
        }
        internal KeyObjectHandle(string kind, string algorithm, CryptoEvp.Key key)
        {
            Kind = kind;
            Algorithm = algorithm;
            Native = key;
        }

        internal byte[] Encode(bool secret)
        {
            if (Native != null) return CryptoEvp.ExportDer(Native, secret);
            if (Managed == null) throw new ArgumentException("ERR_CRYPTO_INVALID_KEY_OBJECT_TYPE: Expected asymmetric key");
            return secret ? Managed.ExportPkcs8PrivateKey() : Managed.ExportSubjectPublicKeyInfo();
        }

        internal CryptoEvp.Key CopyToProvider(bool secret)
        {
            byte[] bytes = Encode(secret);
            try { return CryptoEvp.ImportDer(bytes, secret); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }

        ~KeyObjectHandle()
        {
            if (Secret != null) CryptographicOperations.ZeroMemory(Secret);
        }

        public void Dispose()
        {
            if (Secret != null) CryptographicOperations.ZeroMemory(Secret);
            Managed?.Dispose();
            Native?.Dispose();
            GC.SuppressFinalize(this);
        }
    }

    public abstract class Signature : IDisposable
    {
        internal readonly string Name;
        private CryptoDigest? digest;
        internal Signature(string name)
        {
            Name = name;
            digest = new(name, null);
        }
        private CryptoDigest Active => digest ?? throw new InvalidOperationException("ERR_CRYPTO_INVALID_STATE: Signature finalized");
        internal void Append(ReadOnlySpan<byte> bytes) => Active.Append(bytes);
        internal byte[] Finish()
        {
            var input = Active;
            digest = null;
            return input.Finish();
        }
        public void Dispose() { digest?.Dispose(); digest = null; }
    }

    public sealed class SignHandle : Signature { internal SignHandle(string name) : base(name) { } }
    public sealed class VerifyHandle : Signature { internal VerifyHandle(string name) : base(name) { } }
}
