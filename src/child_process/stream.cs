namespace tsonic.node_csharp;
using Microsoft.Win32.SafeHandles;

public static partial class @stream_native
{
    internal static void endChildUnread(NativeStream stream)
    {
        stream.Eof = true;
        Notify(stream);
        stream.OwnedFd?.Dispose();
        stream.OwnedFd = null;
    }
}
