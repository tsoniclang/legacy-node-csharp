namespace tsonic.node_csharp;
using static network_context;

public static class tls_handles
{
    public sealed class SecureContext(NativeContext handle)
    {
        internal readonly NativeContext Context = handle;
    }
    public static NativeContext prepared(SecureContext context) => context.Context;
}
