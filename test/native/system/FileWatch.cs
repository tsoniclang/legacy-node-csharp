namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using W = fs_inotify;
internal sealed class WatchLoop : SynchronizationContext, IServiceProvider, IDisposable
{
    private readonly CancellationTokenSource ending = new();
    public object GetService(Type type) => type == typeof(CancellationToken) ? ending.Token : throw new InvalidOperationException();
    public void Dispose() { ending.Cancel(); ending.Dispose(); }
}
public static class FileWatchProbe
{
    public static void Main()
    {
        using var loop = new WatchLoop(); SynchronizationContext.SetSynchronizationContext(loop);
        string root = Directory.CreateTempSubdirectory("watch-finding-").FullName;
        string path = Path.Combine(root, "a"), moved = Path.Combine(root, "moved");
        File.WriteAllText(path, "original");
        var watch = W.watchOpen(path, "a", false);
        try
        {
            File.Move(path, moved); W.watchReady(watch).WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            bool rename = false; string? eventType;
            while ((eventType = W.watchNext(watch)) is not null) { if (eventType == "rename" && W.watchName(watch) == "a") rename = true; }
            if (!rename) throw new Exception("missing original rename");
            File.WriteAllText(path, "replacement");
            Thread.Sleep(100);
            if (W.watchNext(watch) is not null) throw new Exception("replacement triggered event");
            File.AppendAllText(moved, " changed"); W.watchReady(watch).WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            bool changed = false;
            while ((eventType = W.watchNext(watch)) is not null) { if (eventType == "change" && W.watchName(watch) == "a") changed = true; }
            if (!changed) throw new Exception("original lost identity");
        }
        finally { W.watchClose(watch); Directory.Delete(root, true); }
    }
}
