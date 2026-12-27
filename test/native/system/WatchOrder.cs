namespace tsonic.node_csharp;
using System;
using System.IO;
using W = fs_inotify;

// Compile beside the native sources so event order is deterministic.
internal static class WatchOrder
{
    public static void Main()
    {
        var watch = new W.NativeWatch();
        var waiting = W.watchReady(watch);
        watch.Push("change", "a");
        var failure = new IOException("overflow");
        watch.Fail(failure);
        watch.Push("change", "b");
        if (!waiting.IsCompletedSuccessfully || W.watchNext(watch) != "change" || W.watchName(watch) != "a")
            throw new Exception("A pending error overtook the accepted change");
        try { W.watchNext(watch); throw new Exception("Missing terminal error"); }
        catch (IOException e) when (ReferenceEquals(e, failure)) { }
        W.watchClose(watch);
        if (W.watchNext(watch) != null || !W.watchReady(watch).IsCompletedSuccessfully)
            throw new Exception("Event after close");
    }
}
