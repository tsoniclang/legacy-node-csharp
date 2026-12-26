namespace tsonic.node_csharp;
using System;
using System.Net.Security;
using System.Net.Sockets;
using System.IO;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using static network_context;
using static network_socket;

public static class network_tls
{
    public sealed class NativeSession : IDisposable
    {
        internal readonly NativeContext Context;
        internal readonly SslStream Stream;
        private readonly Socket transport;
        internal readonly TaskCompletionSource<string> Offered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<SslServerAuthenticationOptions> Selected =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task? Handshake;
        internal bool Authorized;
        private string? rejection;
        private CipherSuitesPolicy? suites;
        private SslProtocols versions;
        internal ReadOnlyMemory<byte> Pending;
        internal string Identity = "";
        internal string Name = "";
        internal readonly bool Pause;
        internal NativeSession(NativeContext context, NativeSocket socket, bool pause)
        {
            versions = context.SessionVersions();
            suites = context.Ciphers;
            Context = context;
            Pause = pause;
            var raw = transport = socket.Raw;
            // NetworkStream requires blocking mode. All transport reads and writes use async socket I/O.
            raw.Blocking = true;
            Stream = new SslStream(new System.Net.Sockets.NetworkStream(raw, ownsSocket: false), false);
            socket.Transport = this;
        }

        public void Dispose()
        {
            Selected.TrySetCanceled();
            Stream.Dispose();
        }

        private bool Validate(object sender, X509Certificate? cert, X509Chain? chain, SslPolicyErrors errors)
        {
            if (!Context.Server && cert != null && Identity != Name)
            {
                var peer = (X509Certificate2)cert;
                if (peer.MatchesHostname(Identity)) errors &= ~SslPolicyErrors.RemoteCertificateNameMismatch;
                else errors |= SslPolicyErrors.RemoteCertificateNameMismatch;
            }
            Authorized = cert != null && errors == SslPolicyErrors.None;
            if (Authorized || !Context.Strict || (Context.Server && !Context.Request)) return true;
            // Capture the provider verdict while the callback still owns the chain.
            rejection = CertificateFailure(chain, errors);
            return false;
        }

        private static string? CertificateFailure(X509Chain? chain, SslPolicyErrors errors)
        {
            if (chain != null && errors.HasFlag(SslPolicyErrors.RemoteCertificateChainErrors))
            {
                var elements = chain.ChainElements;
                foreach (var status in chain.ChainStatus)
                {
                    if (status.Status.HasFlag(X509ChainStatusFlags.UntrustedRoot))
                        return elements.Count == 1 ? "DEPTH_ZERO_SELF_SIGNED_CERT" : "SELF_SIGNED_CERT_IN_CHAIN";
                    if (status.Status.HasFlag(X509ChainStatusFlags.PartialChain))
                        return elements.Count == 1 ? "UNABLE_TO_VERIFY_LEAF_SIGNATURE" : "UNABLE_TO_GET_ISSUER_CERT_LOCALLY";
                }
                foreach (X509ChainElement element in elements)
                    foreach (var status in element.ChainElementStatus)
                        if (status.Status.HasFlag(X509ChainStatusFlags.NotTimeValid))
                            return element.Certificate.NotBefore > DateTime.Now ? "CERT_NOT_YET_VALID" : "CERT_HAS_EXPIRED";
                return null;
            }
            return errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch) ? "ERR_TLS_CERT_ALTNAME_INVALID" : null;
        }

        internal SslServerAuthenticationOptions ServerOptions(NativeContext selected)
        {
            // The listener owns client authentication even when SNI changes the local certificate.
            versions = selected.SessionVersions();
            suites = selected.Ciphers;
            var result = new SslServerAuthenticationOptions
            {
                ServerCertificateContext = selected.Certificate() ??
                    throw new AuthenticationException("ERR_TLS_INVALID_CONTEXT: No server certificate"),
                EnabledSslProtocols = versions,
                ApplicationProtocols = Context.Protocols,
                ClientCertificateRequired = Context.Request,
                AllowTlsResume = !Context.Request && !Pause,
                RemoteCertificateValidationCallback = Validate,
                CertificateChainPolicy = Context.Trust()
            };
            if (suites != null) result.CipherSuitesPolicy = suites;
            return result;
        }

        internal async Task Start()
        {
            try { await Authenticate().ConfigureAwait(false); }
            catch (Exception error) when (OperatingSystem.IsMacOS() && versions == SslProtocols.Tls13 &&
                error is PlatformNotSupportedException or AuthenticationException { InnerException: PlatformNotSupportedException })
            {
                throw new AuthenticationException(
                    "ERR_TLS_INVALID_PROTOCOL_VERSION: TLS 1.3 is unavailable with this macOS TLS provider", error);
            }
            catch (AuthenticationException error) when (rejection != null)
            {
                throw new AuthenticationException(rejection + ": " + error.Message, error);
            }
            catch (IOException error) when (error.InnerException is SocketException cause)
            {
                throw HostError.Socket(cause);
            }
            catch (IOException error) when (error.InnerException == null &&
                transport.Poll(0, SelectMode.SelectRead) && transport.Available == 0)
            {
                throw new IOException("ECONNRESET: Peer closed during TLS handshake", error);
            }

            // Some providers accept a suite policy but negotiate outside it.
            // Check the actual handshake, including a resumed or SNI-selected one.
            if ((versions & Stream.SslProtocol) == 0)
                throw new AuthenticationException("ERR_TLS_INVALID_PROTOCOL_VERSION: Negotiated protocol outside requested range");
            if (suites != null && (OperatingSystem.IsWindows() ||
                !System.Linq.Enumerable.Contains(suites.AllowedCipherSuites, Stream.NegotiatedCipherSuite)))
                throw new AuthenticationException("ERR_SSL_NO_CIPHER_MATCH: Negotiated cipher outside requested suites");
        }

        private Task Authenticate()
        {
            if (Context.Server)
                return Pause ? Stream.AuthenticateAsServerAsync(Select, null, CancellationToken.None)
                    : Stream.AuthenticateAsServerAsync(ServerOptions(Context));
            var options = new SslClientAuthenticationOptions
            {
                TargetHost = Name,
                ClientCertificateContext = Context.Certificate(),
                EnabledSslProtocols = versions,
                ApplicationProtocols = Context.Protocols,
                CertificateChainPolicy = Context.Trust(),
                RemoteCertificateValidationCallback = Validate,
                AllowTlsResume = Context.Strict && Context.SystemRoots && Context.Certificates.Count == 0
                    && Name == Identity
            };
            if (suites != null) options.CipherSuitesPolicy = suites;
            return Stream.AuthenticateAsClientAsync(options);
        }

        private ValueTask<SslServerAuthenticationOptions> Select(SslStream stream, SslClientHelloInfo hello,
            object? state, CancellationToken stop)
        {
            Offered.TrySetResult(hello.ServerName);
            return new(Selected.Task.WaitAsync(stop));
        }
    }

    public static NativeSession tlsSession(NativeContext context, NativeSocket socket, bool pause) =>
        new(context, socket, pause);

    public static void tlsName(NativeSession session, string identity, string sni)
    {
        session.Identity = identity;
        session.Name = sni;
    }

    public static async Task<string?> tlsHandshake(NativeSession session)
    {
        session.Handshake = session.Start();
        if (session.Context.Server && session.Pause &&
            await Task.WhenAny(session.Handshake, session.Offered.Task).ConfigureAwait(false) == session.Offered.Task)
            return await session.Offered.Task.ConfigureAwait(false);
        await session.Handshake.ConfigureAwait(false);
        return null;
    }

    public static Task tlsSelect(NativeSession session, NativeContext context)
    {
        session.Selected.TrySetResult(session.ServerOptions(context));
        return session.Handshake!;
    }

    public static void tlsReject(NativeSession session) => session.Selected.TrySetCanceled();
    public static async Task<byte[]?> tlsRead(NativeSession session, uint size)
    {
        int requested = checked((int)size);
        if (requested == 0) return [];
        // Read a whole plaintext record. A short application read keeps only
        // the unconsumed part, so a full final record still permits reuse.
        if (session.Pending.IsEmpty)
        {
            var buffer = GC.AllocateUninitializedArray<byte>(16384);
            int count = await session.Stream.ReadAsync(buffer).ConfigureAwait(false);
            if (count == 0) return null;
            if (count == buffer.Length && requested >= count) return buffer;
            session.Pending = buffer.AsMemory(0, count);
        }
        int take = Math.Min(requested, session.Pending.Length);
        byte[] result = session.Pending.Span[..take].ToArray();
        session.Pending = take == session.Pending.Length ? default : session.Pending[take..];
        return result;
    }

    public static Task tlsWrite(NativeSession session, byte[] data) => session.Stream.WriteAsync(data).AsTask();
    public static Task tlsShutdown(NativeSession session) => session.Stream.ShutdownAsync();
    public static void tlsNotify(NativeSession session)
    {
        var close = session.Stream.ShutdownAsync();
        if (close.IsCompleted) close.GetAwaiter().GetResult();
        else _ = close.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
    }

    public static bool tlsIdle(NativeSession session) => session.Stream.IsAuthenticated && session.Pending.IsEmpty;
    public static bool tlsAuthorized(NativeSession session) => session.Authorized;
    public static string tlsAlpn(NativeSession session) => session.Stream.NegotiatedApplicationProtocol.ToString();
}
