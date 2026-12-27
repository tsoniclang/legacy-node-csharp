namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Threading;
using Port = worker_threads_native.MessagePortHandle;
using W = worker_threads_native;
using P = child_process_system;

internal sealed class WorkerProbe : SynchronizationContext, IServiceProvider
{
    private readonly CancellationTokenSource end = new();
    public object GetService(Type type) => end.Token;
    private static readonly byte[] Large = new byte[4194304];
    private static void Require(bool ok, string why)
    {
        if (!ok)
            throw new Exception(why);
    }

    private static void Receive(Port reader, Port? writer = null)
    {
        W.beginReading(reader);
        long deadline = Environment.TickCount64 + 5000;
        while (true)
        {
            int result = W.receive(reader);
            if (result == 1)
                return;
            Require(result == 0 && Environment.TickCount64 < deadline, "missing frame");
            if (writer != null)
                W.flush(writer);
            else
                Thread.Yield();
        }
    }

    private static void Expect(Port reader, string text, Port? writer = null)
    {
        Receive(reader, writer);
        Require(W.readText(reader) == text, "wrong message");
        W.nextFrame(reader);
    }

    private static Port Transfer(Port send)
    {
        var a = W.pair(10, 20);
        var b = W.partner(a);
        W.postText(a, "λ", send);
        Require(W.portIsClosed(send) && W.flush(send), "old writer still live");
        Receive(b, a);
        var owned = W.readPort(b, 30) ?? throw new Exception("missing port");
        W.resumeWriting(owned);
        Require(W.readText(b) == "λ" && ReferenceEquals(owned, W.readPort(b, 40)), "second listener");
        Require(!W.resumeWriting(owned), "second writer");
        W.nextFrame(b);
        W.finishPort(a);
        W.finishPort(b);
        return owned;
    }

    private static void Output()
    {
        var a = W.pair(1, 2);
        var b = W.partner(a);
        var nested = W.pair(3, 4);
        var other = W.partner(nested);
        Require(W.postBytes(a, Large, null), "expected backpressure");
        W.postText(a, "second", nested);
        var writer = Transfer(Transfer(a));
        W.postText(writer, "third", null);
        Receive(b, writer);
        Require(W.readBytes(b).AsSpan().SequenceEqual(Large), "lost queued output");
        W.nextFrame(b);
        Receive(b, writer);
        Require(W.readText(b) == "second", "wrong second message");
        var restored = W.readPort(b, 5)!;
        W.postText(restored, "carried", null);
        Expect(other, "carried");
        W.nextFrame(b);
        Expect(b, "third", writer);
        W.finishPort(restored);
        W.finishPort(other);
        W.finishPort(writer);
        W.finishPort(b);
    }

    private static void Input(bool nested, bool complete)
    {
        var a = W.pair(1, 2);
        var b = W.partner(a);
        var extra = W.pair(3, 4);
        var peer = W.partner(extra);
        Require(W.postBytes(a, Large, nested ? extra : null), "short input setup");
        W.postText(a, "last", null);
        W.beginReading(b);
        Require(W.receive(b) == 0, "expected partial read");
        if (complete)
            Receive(b, a);
        var reader = Transfer(Transfer(b));
        Receive(reader, a);
        var data = W.readBytes(reader);
        Require(W.byteMessage(reader) && data.AsSpan().SequenceEqual(Large), "lost input");
        data[0] = 0;
        Require(W.readBytes(reader)[0] == 120, "aliased byte listener");
        var restored = W.readPort(reader, 5);
        Require(nested == (restored != null), "wrong nested transfer");
        if (restored != null)
        {
            W.postText(restored, "ack", null);
            Expect(peer, "ack");
            W.finishPort(restored);
        }

        W.nextFrame(reader);
        Expect(reader, "last", a);
        W.finishPort(reader);
        W.finishPort(a);
        W.finishPort(extra);
        W.finishPort(peer);
    }

    private static void DuringDispatch()
    {
        var a = W.pair(1, 2);
        var b = W.partner(a);
        W.postText(a, "current", null);
        W.postText(a, "next", null);
        ExpectCurrent(b);
        var reader = Transfer(b);
        ExpectCurrent(b);
        W.nextFrame(b);
        Expect(reader, "next");
        W.finishPort(reader);
        W.finishPort(a);
        static void ExpectCurrent(Port port)
        {
            if (!W.portIsClosed(port))
                Receive(port);
            Require(W.readText(port) == "current", "lost dispatch payload");
        }
    }

    private static void Cancellation()
    {
        var a = W.pair(1, 2);
        var b = W.partner(a);
        var nested = W.pair(3, 4);
        var peer = W.partner(nested);
        Require(W.postBytes(a, Large, nested) && W.postBytes(b, Large, null), "bidirectional pressure");
        W.beginReading(b);
        Require(W.receive(b) == 0, "incomplete nested input");
        W.finishPort(b);
        W.beginReading(peer);
        long deadline = Environment.TickCount64 + 5000;
        int result;
        while ((result = W.receive(peer)) == 0 && Environment.TickCount64 < deadline) Thread.Yield();
        Require(result == -1, "nested reader held during close");
        Receive(a, b);
        W.nextFrame(a);
        W.finishPort(a);
        W.finishPort(peer);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static Port ForgetPartner()
    {
        var first = W.pair(1, 2);
        return W.partner(first);
    }

    private static void Reclaim()
    {
        var peer = ForgetPartner();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        W.beginReading(peer);
        Require(W.receive(peer) == -1, "dispatcher retained abandoned port");
        W.finishPort(peer);
    }

    private static void ClosedSender()
    {
        var a = W.pair(1, 2);
        var b = W.partner(a);
        var dead = W.pair(3, 4);
        W.finishPort(W.partner(dead));
        W.finishPort(dead);
        try
        {
            W.postText(dead, "x", a);
            throw new Exception("accepted closed sender");
        }
        catch (IOException e)when (e.Message.StartsWith("ERR_CLOSED_MESSAGE_PORT"))
        {
        }

        W.postText(a, "usable", null);
        Expect(b, "usable");
        W.finishPort(a);
        W.finishPort(b);
    }

    private static void Broadcast()
    {
        var a = W.joinRoom("room", 1, 2);
        var b = W.joinRoom("room", 3, 4);
        var port = W.roomReader(b);
        W.beginReading(port);
        Require(W.roomTarget(a, 0) == null && W.roomCount() == 2, "broadcast self");
        W.postText(W.roomTarget(a, 1)!, "room", null);
        Expect(port, "room");
        W.leaveRoom(b);
        W.leaveRoom(a);
        W.finishPort(port);
        W.finishPort(W.roomReader(a));
        Require(W.roomCount() == 0, "rooms retained");
    }

    private static void WorkerEnvironment()
    {
        var args = process.programArguments();
        Require(args.Length == 5 && args[0] == args[2] && args[1] == args[3], "worker argv");
        Require(process.executablePath() == args[0], "worker executable");
        var expected = args[4];
        if (expected == "inherit") return;
        string? root = expected == "absent" ? null : expected;
        Require(system_context.variable("DOTNET_ROOT") == root, "worker runtime root");
        Require(process.environmentNames().Length == (root is null ? 0 : 1), "worker environment");

        var plan = P.prepare("/usr/bin/env", [], null);
        P.configure(plan, "ignore", "pipe", "pipe", false);
        var child = P.startChild(plan, "", 4096, 9);
        P.collectSync(child, [], 5000);
        Require(P.status(child) == 0, "worker child failed");
        var output = System.Text.Encoding.UTF8.GetString(P.collect(child, 1));
        Require(output == (root is null ? "" : "DOTNET_ROOT=" + root + "\n"), "worker child env " + output);
        if (expected == "absent") Child("nested");
    }

    private static void Child(string root)
    {
        var sender = W.pair(8, 9);
        var inherited = W.partner(sender);
        var file = process.programArguments()[1];
        var plan = P.prepare(file, [process.executablePath(), file, root], null);
        if (root != "inherit")
            P.useEnvironment(plan, root == "absent" ? [] : ["DOTNET_ROOT=" + root]);
        P.configure(plan, "ignore", "inherit", "inherit", false);
        W.inherited(plan, inherited);
        var child = P.startChild(plan, "", 0, 9);
        W.finishPort(inherited);
        Require(P.problem(child) == null, "spawn failed " + P.problem(child));
        byte[] data = [0, 10, 20, 30];
        W.postBytes(sender, data.AsSpan(1, 2), null);
        P.collectSync(child, [], 5000);
        Require(P.status(child) == 0, "child exit " + P.status(child));
        Expect(sender, "ready");
        W.finishPort(sender);
    }

    public static void Main()
    {
        var loop = new WorkerProbe();
        SetSynchronizationContext(loop);
        try
        {
            if (system_context.workerIdentity() != 0)
            {
                WorkerEnvironment();
                var port = W.parentHandle(system_context.takeWorkerChannel(), 10)!;
                Require(W.dataKind() == 2 && W.dataBytes().AsSpan().SequenceEqual(new byte[] { 10, 20 }), "worker data");
                Require(W.parentHandle(system_context.takeWorkerChannel(), 11) == port, "second parent");
                W.postText(port, "ready", null);
                W.finishPort(port);
                return;
            }

            Array.Fill(Large, (byte)120);
            Output();
            Input(false, false);
            Input(true, false);
            Input(true, true);
            DuringDispatch();
            Cancellation();
            Reclaim();
            ClosedSender();
            Broadcast();
            Child("inherit");
            Child("absent");
            Child("");
            Child("/requested/root");
            Console.WriteLine("worker ports passed");
        }
        finally
        {
            loop.end.Cancel();
            loop.end.Dispose();
            SetSynchronizationContext(null);
        }
    }
}
