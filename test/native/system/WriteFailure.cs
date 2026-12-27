namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using S = stream_native;

// Compile with the native sources to observe the underlying file.
internal sealed class WriteFailure : SynchronizationContext, IServiceProvider
{
    public object GetService(Type type) => CancellationToken.None;

    public static async Task Main()
    {
        string sample = Path.GetTempFileName();
        try
        {
            foreach (bool auto in new[] { true, false })
            {
                SetSynchronizationContext(new WriteFailure());
                var request = S.fileRequest(sample, "r", 438, auto);
                var port = S.adopt(request, true);
                S.opened(port, await S.openFile(port));
                var file = request.File!;
                try { await S.writeFileChunk(port, [1]); throw new Exception("missing EBADF"); }
                catch (IOException error) when (error.Message.StartsWith("EBADF:", StringComparison.Ordinal))
                {
                    S.failedFile(port, error.Message);
                    if (file.isClosed() != auto) throw new Exception("autoClose policy");
                    try { S.checkWrite(port); throw new Exception("lost write error"); }
                    catch (IOException second) when (second.Message == error.Message) { }
                }
                S.closePort(port);
                if (!file.isClosed()) throw new Exception("manual close");
            }
        }
        finally { File.Delete(sample); }
    }
}
