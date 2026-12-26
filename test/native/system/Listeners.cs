namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Threading;
using Hooks = System.Action<System.Action, System.Action, System.Func<System.Exception, bool>, System.Func<System.Exception, bool>>;

internal sealed class Listeners : SynchronizationContext, IServiceProvider
{
    private Action before = null!, exit = null!;
    private Func<Exception, bool> failure = null!, rejection = null!;
    private readonly CancellationTokenSource end = new();
    private readonly Queue<Action> turns = new();
    private readonly List<string> result = [];
    private int pending;

    public override void Post(SendOrPostCallback callback, object? arg) => turns.Enqueue(() => callback(arg));
    public override void OperationStarted() => pending++;
    public override void OperationCompleted() => pending--;
    public object GetService(Type type)
    {
        if (type == typeof(Hooks)) return (Hooks)((a, b, c, d) => (before, exit, failure, rejection) = (a, b, c, d));
        if (type == typeof(CancellationToken)) return end.Token;
        throw new Exception(type.FullName);
    }

    private sealed class Callback : IDisposable
    {
        internal events_registry.Ticket? Ticket;
        internal int Calls, Ends;
        internal void Invoke(int code)
        {
            Calls++;
            events_registry.detach(Ticket!);
            if (Ends != 0) throw new Exception("Self removal released an active listener");
        }
        public void Dispose() => Ends++;
    }

    private static void CloseInsideMessage()
    {
        long key = events_registry.privateKey();
        int messages = 0, closes = 0;
        events_registry.privateListener(key, kind =>
        {
            if (kind != 1) throw new Exception("Active message listener was reentered");
            messages++;
            try { events_registry.dispatchPrivate(key, 2); }
            finally { events_registry.endPrivate(key); }
        });
        events_registry.privateListener(key, kind =>
        {
            if (kind != 2) throw new Exception("Delivery after close");
            closes++;
        });
        events_registry.dispatchPrivate(key, 1);
        events_registry.dispatchPrivate(key, 1);
        if (messages != 1 || closes != 1) throw new Exception("Nested port close");
    }

    private void Run()
    {
        CloseInsideMessage();
        var callback = new Callback();
        long key = events_registry.privateKey();
        callback.Ticket = events_registry.privateListener(key, callback.Invoke);
        events_registry.dispatchPrivate(key, 1);
        events_registry.dispatchPrivate(key, 2);
        if (callback.Calls != 1 || callback.Ends != 1) throw new Exception("private listener");
        var owner = events_registry.eventOwner();
        events_registry.warningListener((message, name, code, detail) => result.Add(message));
        events_registry.endingListener(true, code => result.Add("before"));
        events_registry.endingListener(false, code => result.Add("exit"));
        events_registry.failureListener(false, (msg, _, _, _) => result.Add("fault-" + msg));
        if (!failure(new Exception("a")) || !rejection(new Exception("b"))) throw new Exception("unhandled");
        var turn = events_transport.nativeTurn(() => result.Add("turn"));
        events_transport.nativeRefresh(turn);
        events_transport.nativeRefresh(turn);
        events_warning.reportWarning(owner, "queued", "probe", null, null);
        before();
        while (turns.TryDequeue(out var run)) run();
        foreach (int invalid in new[] { 9, OperatingSystem.IsMacOS() ? 17 : 19 })
        {
            try { events_registry.prepareSignal(invalid); throw new Exception("uncatchable signal"); }
            catch (System.IO.IOException error) when (error.Message.StartsWith("EINVAL:")) { }
        }
        int signal = 28;
        if (!events_registry.prepareSignal(signal) || events_registry.prepareSignal(signal)) throw new Exception("signals");
        var first = events_registry.signalListener(signal, _ => result.Add("removed"));
        var second = events_registry.signalListener(signal, _ => result.Add("signal"));
        var wait = events_registry.waitSignal(first);
        if (wait.IsCompleted || pending != 0) throw new Exception("signal wait prolonged the loop");
        events_registry.detach(first);
        events_registry.dispatchSignal(first, signal);
        events_registry.detach(second);
        if (!wait.IsCompleted || pending != 0 || events_registry.nextSignal(first) != -1) throw new Exception("signal wait");
        exit();
        end.Cancel();
        if (string.Join(" ", result) != "fault-a fault-b queued before turn signal exit")
            throw new Exception(string.Join(" ", result));
    }

    public static void Main()
    {
        var loop = new Listeners();
        SetSynchronizationContext(loop);
        loop.Run();
    }
}
