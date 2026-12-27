namespace tsonic.node_csharp;
using System;
using System.IO;
using F = fs_handle.FileHandleHandle;

public static class FileProbe
{
    private static async System.Threading.Tasks.Task CheckOrder(string root)
    {
        string longName = new string('z', 160);
        fs.writeText(Path.Combine(root, "\U00010000"), "", false);
        fs.writeText(Path.Combine(root, longName + "b"), "", false);
        fs.writeText(Path.Combine(root, longName), "", false);
        fs.writeText(Path.Combine(root, "\ue000"), "", false);
        // UTF-16 puts the surrogate pair first. The host sorts by original UTF-8 bytes.
        string[] expected = ["link", "one", longName, longName + "b", "\ue000", "\U00010000"];
        using var page = await fs_promises.directoryTask(root);
        if (!fs.listFolder(root).AsSpan().SequenceEqual(expected) || !page.takeNames().AsSpan().SequenceEqual(expected)
            || page.takeKinds() is not [10, 8, 8, 8, 8, 8]) throw new Exception("UTF-8 directory order");
    }
    public static async System.Threading.Tasks.Task Main()
    {
        string root = fs.makeTemporary(Path.Join(".temp", "tsonic-fs-"));
        try
        {
            string file = Path.Combine(root, "one");
            fs.writeText(file, "hello", false);
            using (var fd = F.open(file, "r+", false, 0))
            {
                var data = new byte[2];
                if (fd.read(null, data.AsSpan(2)) != 0 || fd.write(data.AsSpan(2), null) != 0) throw new Exception("empty transfer");
                if (fd.read(1, data) != 2 || data[0] != 'e' || data[1] != 'l') throw new Exception("position read");
                var write = fd.writeAsync(new byte[] { 88 }, 1);
                await fd.closeAsync();
                if (await write != 1 || !fd.isClosed()) throw new Exception("pending close");
            }
            if (fs.readText(file, "utf8") != "hXllo") throw new Exception("write");
            var policy = new fs_copy.CopyPolicy(true, true, false, false, new fs_copy.CopyLinks(false, false));
            string copy = Path.Combine(root, "copy");
            fs.cpNative(file, copy, policy);
            if (fs.readText(copy, "utf8") != "hXllo") throw new Exception("copy");
            await fs_promises.removeEntryTask(copy, false, false);
            using (var append = F.open(file, "a+", false, 0))
            {
                append.write([33], null);
                if ((await append.statAsync())[1] != 6) throw new Exception("append");
            }
            if (fs.readText(file, "hex") != "68586c6c6f21") throw new Exception("hex read");
            fs.makeLink("one", Path.Combine(root, "link"));
            using var page = await fs_promises.directoryTask(root);
            if (page.takeNames() is not ["link", "one"] || page.takeKinds() is not [10, 8])
                throw new Exception("directory page");
            await CheckOrder(root);
            var watch = fs_inotify.watchOpen(root, "", false);
            try
            {
                fs.writeText(file, "watch", true);
                // Darwin can still deliver changes for the names created by CheckOrder.
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                while (true)
                {
                    var remaining = TimeSpan.FromSeconds(3) - elapsed.Elapsed;
                    if (remaining <= TimeSpan.Zero) throw new TimeoutException("No watch event for one");
                    await fs_inotify.watchReady(watch).WaitAsync(remaining);
                    if (fs_inotify.watchNext(watch) != null && fs_inotify.watchName(watch) == "one") break;
                }
            }
            finally { fs_inotify.watchClose(watch); }
            fs.makeLink(".", Path.Combine(root, "loop"));
            if (fs.fileSystemNumbers(root)[1] <= 0) throw new Exception("statfs");
        }
        finally { fs.removeEntry(root, true, true); }
    }
}
