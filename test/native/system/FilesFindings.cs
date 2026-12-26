namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using H = fs_handle.FileHandleHandle;
using S = stream_native;

internal sealed class Loop : System.Threading.SynchronizationContext, IServiceProvider
{
    public object GetService(Type type) => System.Threading.CancellationToken.None;
}
internal static partial class FilesFindings
{
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int mkfifo(string path, uint mode);
    private static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    private static void Error(Action action, string prefix)
    { try { action(); throw new Exception("expected " + prefix); } catch (IOException e) when (e.Message.StartsWith(prefix, StringComparison.Ordinal)) { } }
    public static async Task Main()
    {
        string root = Directory.CreateTempSubdirectory("files-findings-").FullName;
        try
        {
            string path = Path.Combine(root, "file"); File.WriteAllText(path, "abc");
            using (var f = H.open(path, "a+", false, 0))
            { Check(f.write(new byte[] { (byte)'d' }, null) == 1, "append count"); Check(f.read(null, new byte[8]) == 0, "append cursor"); }
            using (var f = H.open(path, "r", false, 0))
            {
                Error(() => f.write(new byte[] { 1 }, null), "EBADF:");
                try { await f.truncateAsync(1); throw new Exception("ftruncate accepted"); }
                catch (IOException e) when (e.Message.StartsWith("EINVAL:", StringComparison.Ordinal)) { }
            }
            using (var f = H.open(Path.Combine(root, "mode"), "w", true, 0x81a4))
                Error(() => f.read(null, new byte[2]), "EBADF:");
            Error(() => fs_inotify.watchOpen("", "", false), "ENOENT:");
            var absent = Path.Combine(root, "dangling");
            File.CreateSymbolicLink(absent, "no-file");
            Error(() => fs_inotify.watchOpen(absent, "dangling", false), "ENOENT:");
            string link = Path.Combine(root, "link"); File.CreateSymbolicLink(link, path);
            var policy = new fs_copy.CopyPolicy(false, false, true, false, new fs_copy.CopyLinks(true, false));
            Error(() => fs.cpNative(path, link, policy), "ERR_FS_CP_EINVAL:");
            string fifo = Path.Combine(root, "fifo"); Check(mkfifo(fifo, 0x1b6) == 0, "mkfifo");
            var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var writer = Task.Run(() => { using var f = new FileStream(fifo, FileMode.Open, FileAccess.Write); f.Write("xyz"u8); written.SetResult(); });
            using (var reader = await H.openTask(fifo, "r", false, 0)) { await written.Task; Error(() => reader.read(0, new byte[3]), "ESPIPE:"); Check((await reader.readAsync(null, 1)) is [120], "failed read consumed data"); }
            await writer;
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var receiver = Task.Run(() => { using var f = new FileStream(fifo, FileMode.Open, FileAccess.Read); ready.SetResult(); return f.ReadByte(); });
            using (var send = await H.openTask(fifo, "w", false, 0))
            { await ready.Task; Error(() => send.write(new byte[] { 120 }, 0), "ESPIPE:"); }
            Check(await receiver == -1, "positioned FIFO write consumed bytes");
            File.WriteAllText(path, "abcdef"); var source = S.fileRequest(path, "r", 438, true); S.fileRange(source, 1, 3, 1); var port = S.adopt(source, true);
            Check(!S.startRead(port, false), "opening"); var waiter = S.waitRead(port);
            System.Threading.SynchronizationContext.SetSynchronizationContext(new Loop());
            S.opened(port, await S.openFile(port));
            await waiter.WaitAsync(TimeSpan.FromSeconds(1)); Check(S.startRead(port, false), "read retry");
            S.deliver(port, await S.readFileChunk(port), null); Check(S.takeBytes(port) is [98], "first byte"); S.closePort(port);
        }
        finally { Directory.Delete(root, true); }
    }
}
