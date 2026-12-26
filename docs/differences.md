# C# host differences

The TLS implementation uses SslStream and the platform certificate store. The following requests fail with ERR_TLS_UNSUPPORTED_OPTION. The same limits apply to HTTPS.

| Option or method | Host limit |
| --- | --- |
| alpnCallback | Server options expose the requested host name but omit the peer's protocol list. Use alpnProtocols for a fixed list. |
| ticketKeys, getTicketKeys(), setTicketKeys() | The platform owns ticket rotation. |
| sigalgs | SslStream has no per-context signature algorithm list. |
| ecdhCurve other than auto | SslStream has no per-context group list. |
| ciphers with OpenSSL expressions other than DEFAULT | CipherSuitesPolicy accepts individual supported suites. Expressions cannot be translated reliably. |
| getCiphers() | SslStream exposes the negotiated suite and has no query for all enabled suites. |

Sessions use TLS 1.2 or 1.3 within the requested range. The host supplies the default cipher and curve policies. A server requesting client certificates performs a full handshake on reconnect.

Node crypto uses OpenSSL 3 for scrypt, extended digest names, algorithm lists, extra key types and incremental cipher modes. These operations need libcrypto.so.3 on Linux or the bundled libcrypto.3.dylib on macOS. As in Node, authenticated decryption streams provisional bytes from update. Use them only after final has verified the tag.

On C#, the Brotli mode has no effect. .NET does not offer it.

## Worker ports on macOS

If delivery of a transferred port matters, wait for a reply before exiting because the system can reclaim an unreceived port when the sender exits.
