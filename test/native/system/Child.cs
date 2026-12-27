namespace tsonic.node_csharp;
using System;
using System.Text;
using System.Threading;
using P = child_process_system;
internal sealed class ProbeProgram : SynchronizationContext, IServiceProvider, IDisposable
{
    private readonly CancellationTokenSource ending = new();
    public object GetService(Type type) => type == typeof(CancellationToken) ? ending.Token : throw new InvalidOperationException();
    public void Dispose() { ending.Cancel(); ending.Dispose(); }
}
public static class ChildProbe
{
    public static void Main()
    {
        using var loop = new ProbeProgram(); SynchronizationContext.SetSynchronizationContext(loop);
        var plan = P.prepare("/bin/sh", new[] { "-c", "printf out; printf err >&2; exit 7" }, null);
        P.configure(plan, "ignore", "pipe", "pipe", false);
        var child = P.startChild(plan, "/bin:/usr/bin", 4096, 15);
        P.collectSync(child, Array.Empty<byte>(), 3000);
        if (P.problem(child) is not null || P.status(child) != 7) throw new Exception("status");
        if (Encoding.UTF8.GetString(P.collect(child, 1)) != "out" || Encoding.UTF8.GetString(P.collect(child, 2)) != "err") throw new Exception("output");
        var full = P.startChild(P.prepare("cat", [], null), "/bin:/usr/bin", 1000000, 15);
        byte[] payload = new byte[280000];
        new Random(22).NextBytes(payload);
        P.collectSync(full, payload, 3000);
        if (P.status(full) != 0 || !P.collect(full, 1).AsSpan().SequenceEqual(payload)) throw new Exception("duplex pipe");
        var limited = P.startChild(P.prepare("/bin/sh", ["-c", "printf 1234567890"], null), "", 5, 15);
        P.collectSync(limited, [], 3000);
        if (P.problem(limited) != "ENOBUFS" || P.collect(limited, 1).Length != 5) throw new Exception("output limit");
        var blocked = P.startChild(P.prepare("/bin/sleep", ["3"], null), "", 100, 15);
        long start = Environment.TickCount64;
        P.collectSync(blocked, payload, 60);
        if (Environment.TickCount64 - start > 2000 || P.status(blocked) != -15) throw new Exception("blocked input deadline");
        CheckDescendants();
        CheckPaths();
        var missing = P.startChild(P.prepare("/no-such-program", Array.Empty<string>(), null), "/bin", 128, 15);
        if (P.processId(missing) is not null || P.problem(missing) != "ENOENT") throw new Exception("missing executable");
    }

    private static void CheckDescendants()
    {
        foreach (var (script, limit) in new[] {
            ("sleep 1 & printf ok; exec sleep 2", 100u),
            ("sleep 1 & printf ok; exit 0", 100u),
            ("sleep 1 & printf 123456; exec sleep 2", 3u) })
        {
            var child = P.startChild(P.prepare("/bin/sh", ["-c", script], null), "/bin", limit, 15);
            long began = Environment.TickCount64;
            P.collectSync(child, [], limit == 3 ? 3000u : 90u);
            if (Environment.TickCount64 - began > 800) throw new Exception("descendant held a pipe open");
            if (P.collect(child, 1).Length != (limit == 3 ? 3 : 2)) throw new Exception("output lost");
        }
    }

    private static void CheckPaths()
    {
        string regular = System.IO.Path.GetTempFileName();
        try
        {
            var plan = P.prepare("/bin/echo", [], regular);
            var child = P.startChild(plan, "/bin", 100, 15);
            if (P.problem(child) != "ENOTDIR") throw new Exception("cwd was a file");
            var search = P.prepare("missing-csharp-child", [], "/");
            var absent = P.startChild(search, regular + ":/bin", 100, 15);
            if (P.problem(absent) != "ENOENT") throw new Exception("non-directory in PATH");
            try { process.changeDirectory(regular); throw new Exception("chdir"); }
            catch (System.IO.IOException error) when (error.Message.StartsWith("ENOTDIR:", StringComparison.Ordinal)) { }
            try { P.prepare("echo", ["a\0b"], null); throw new Exception("NUL"); }
            catch (ArgumentException error) when (error.Message.StartsWith("ERR_INVALID_ARG_VALUE:", StringComparison.Ordinal)) { }
        }
        finally { System.IO.File.Delete(regular); }
    }
}
