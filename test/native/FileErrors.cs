namespace tsonic.node_csharp;
using System;
using System.IO;
using F = fs_handle.FileHandleHandle;

internal static class FileErrors
{
    private static void Expect(string name, Action run)
    {
        try { run(); }
        catch (IOException failure) when (failure.Message.StartsWith(name + ":", StringComparison.Ordinal)) { return; }
        throw new Exception(name + " was missing");
    }

    public static async System.Threading.Tasks.Task Main()
    {
        string root = fs.makeTemporary(Path.Join(".temp", "fs-errors-"));
        string file = Path.Join(root, "a"), missing = Path.Join(root, "absent");
        try
        {
            fs.writeText(file, "a", false);
            DateTime then = DateTime.UnixEpoch.AddDays(2020);
            File.SetLastWriteTimeUtc(file, then);
            fs.makeHardLink(file, file + ".hard");
            fs.makeLink("a", file + ".link");
            foreach (string name in new[] { file, file + ".hard", file + ".link" }) fs.copyContents(file, name);
            if (File.GetLastWriteTimeUtc(file) != then || fs.readText(file, "utf8") != "a")
                throw new Exception("copy onto same file");
            fs.copyContents(file, file + ".copy");
            if (File.GetLastWriteTimeUtc(file + ".copy") == then) throw new Exception("copy kept mtime");
            var policy = new fs_copy.CopyPolicy(false, true, false, true, new fs_copy.CopyLinks(false, false));
            fs.cpNative(file, file + ".preserved", policy);
            if (File.GetLastWriteTimeUtc(file + ".preserved") != then) throw new Exception("cp dropped mtime");
            using (var descriptor = F.open(file, "a+", false, 0))
            {
                descriptor.write([98], 0);
                await descriptor.writeAsync([99], 0);
            }
            if (fs.readText(file, "utf8") != "abc") throw new Exception("append overwrote the beginning");
            Expect("ENOENT", () => fs.readBytes(missing));
            Expect("EISDIR", () => fs.readBytes(root));
            Expect("EISDIR", () => F.open(root, "r", false, 0).Dispose());
            Expect("ENOENT", () => F.open(missing, "r", false, 0).Dispose());
            Expect("EEXIST", () => fs.makeLink(missing, file));
            Expect("ENOTEMPTY", () => fs.removeFolder(root));
            Expect("ENOENT", () => fs_inotify.watchClose(fs_inotify.watchOpen(missing, "", false)));
        }
        finally { fs.removeEntry(root, false, true); }
    }
}
