namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Threading.Tasks;

internal sealed class Standard : System.Threading.SynchronizationContext, IServiceProvider
{
    public object GetService(Type type) => type == typeof(System.Threading.CancellationToken)
        ? System.Threading.CancellationToken.None : throw new Exception(type.FullName);

    public static async Task Main()
    {
        var path = Path.Join(".temp", "stream-" + Guid.NewGuid().ToString("N"));
        ConsoleProbe.Check();
        ProcessProbe.Check();
        int original = Environment.ExitCode;
        var thread = new System.Threading.Thread(() =>
        {
            process.setProgramStatus(17);
            if (process.programStatus() != 17) throw new Exception("worker exit");
        });
        thread.Start();
        thread.Join();
        if (Environment.ExitCode != original) throw new Exception("process code changed by worker");
        ProcessStreamProbe.Check();
        ProcessMetricsProbe.Check();
        ProcessTitleProbe.Check();
        HostProbe.Check();
        if (process.accountName(process.userNumber(false)).Length == 0 ||
            process.accountNumber(process.accountName(process.userNumber(false)), true) != process.userNumber(false) ||
            process.groupNumbers().Length < 1 || process.processAge() < 0 ||
            process.memoryNumbers()[0] <= 0 || process.availableBytes() < 0) throw new Exception("process metrics");
        StreamMarksProbe.Check();
        SetSynchronizationContext(new Standard());
        await StreamFileProbe.Check(path);
        File.Delete(path);
    }
}

internal static class ConsoleProbe
{
    internal static void Check()
    {
        var a = console_state.defaultState();
        var b = console_state.defaultState();
        if (!ReferenceEquals(a, b) || a.count("label") is not null) throw new Exception("console state");
        a.setCount("label", 4);
        a.setStart("clock", 23);
        if (b.count("label") != 4 || b.start("clock") != 23) throw new Exception("console values");
        a.setStart("clock", null);
        if (b.start("clock") is not null) throw new Exception("console removal");
    }
}

internal static class ProcessProbe
{
    internal static void Check()
    {
        if (process.processNumber() != Environment.ProcessId || process.parentNumber() <= 0)
            throw new Exception("Incorrect process identity");
        process.setVariable("TSONIC_PROCESS_PROBE", "ok");
        if (system_context.variable("TSONIC_PROCESS_PROBE") != "ok")
            throw new Exception("Environment source differs");
        process.unsetVariable("TSONIC_PROCESS_PROBE");
    }
}

internal static class ProcessStreamProbe
{
    internal static void Check()
    {
        var input = new process_native.ReadStreamHandle();
        if (input.decodeWrite(new byte[] { 0xe2, 0x82 }) != "" || input.decodeWrite(new byte[] { 0xac }) != "€")
            throw new Exception("UTF-8 decoder split handling failed");
        if (input.decodeEnd() != "" || process_native.isTerminal(-1))
            throw new Exception("Unexpected decoder or terminal result");
    }
}

internal static class ProcessMetricsProbe
{
    internal static void Check()
    {
        long first = process.monotonicTime();
        if (process.monotonicTime() < first) throw new Exception("Monotonic clock regressed");
        if (process.cpuNumbers(false).Length != 2 || process.resourceNumbers().Length != 16)
            throw new Exception("Incorrect resource shape");
    }
}

internal static class ProcessTitleProbe
{
    internal static void Check()
    {
        string previous = process.currentTitle();
        process.updateTitle("tsonic-probe");
        if (process.currentTitle() != "tsonic-probe") throw new Exception("Title not updated");
        try { process.updateTitle("bad\0name"); throw new Exception("NUL accepted"); }
        catch (ArgumentException) { }
        string longTitle = new string('a', 62) + "😀more";
        process.updateTitle(longTitle);
        if (process.currentTitle() != longTitle) throw new Exception("Logical title truncated");
        process.updateTitle(previous);
    }
}

internal static class StreamMarksProbe
{
    internal static void Check()
    {
        if (stream.hostGetDefaultHighWaterMark(false) != 65536 || stream.hostGetDefaultHighWaterMark(true) != 16)
            throw new Exception("Incorrect stream defaults");
        stream.hostSetDefaultHighWaterMark(false, 8192);
        if (stream.hostGetDefaultHighWaterMark(false) != 8192 || stream.hostGetDefaultHighWaterMark(true) != 16)
            throw new Exception("Stream modes are not independent");
    }
}

internal static class StreamFileProbe
{
    internal static async Task Check(string path)
    {
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });
        var request = stream_native.fileRequest(path, "r", 0x1b6, true);
        stream_native.fileRange(request, 1, 2, 32);
        var port = stream_native.adopt(request, true);
        var opened = await stream_native.openFile(port);
        stream_native.opened(port, opened);
        if (!stream_native.startRead(port, false)) throw new Exception("Read not started");
        byte[] bytes = await stream_native.readFileChunk(port);
        stream_native.deliver(port, bytes, null);
        var received = stream_native.takeBytes(port);
        if (received is null || received.Length != 2 || received[0] != 2 || received[1] != 3)
            throw new Exception("Wrong stream range");
        stream_native.closePort(port);
    }
}

public static class HostProbe
{
    internal static void Check()
    {
        var rows = system_host.signals();
        bool found = false;
        for (uint i = 0; i < rows.count(); i++) if (rows.name(i) == "SIGINT") { found = true; if (rows.value(i) != 2) throw new Exception("SIGINT"); }
        if (!found || system_host.errors().count() < 50) throw new Exception("host tables");
    }
}
