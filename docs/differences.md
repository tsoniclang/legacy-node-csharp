# C# host differences

The TLS implementation uses SslStream and the platform certificate store. The following requests fail with ERR_TLS_UNSUPPORTED_OPTION. The same limits apply to HTTPS.

| Option or method | Host limit |
| --- | --- |
| alpnCallback | Server options expose the requested host name but omit the peer's protocol list. Use alpnProtocols for a fixed list. |
| ticketKeys, getTicketKeys(), setTicketKeys() | The platform owns ticket rotation. |
| sigalgs | SslStream has no per-context signature algorithm list. |
| ecdhCurve | SslStream has no per-context group list. |
| ciphers with OpenSSL expressions | CipherSuitesPolicy accepts individual supported suites. Expressions cannot be translated reliably. |
| getCiphers() | SslStream exposes the negotiated suite and has no query for all enabled suites. |

Actual protocol versions and available suites depend on host policy. A server requesting client certificates performs a full handshake on reconnect.
