namespace tsonic.node_csharp;
using System;
using System.Threading;
using static network_pool;
using static network_socket;

internal sealed class Pool : SynchronizationContext, IServiceProvider
{
    private readonly CancellationTokenSource stop = new();
    public object GetService(Type type) => stop.Token;
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference ForgetAgent(NativeSocket socket, uint timeout)
    {
        var agent = http_pool.newAgent(1, 1, timeout, true);
        http_pool.track(agent, socket);
        http_pool.untrack(agent, socket);
        saveIdle(http_pool.idlePool(agent), "idle", socket, null);
        return new WeakReference(agent);
    }

    private static void CheckAgent(uint timeout)
    {
        using var socket = socketOpen(4, false);
        var weak = ForgetAgent(socket, timeout);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        if (weak.IsAlive || !socketClosed(socket)) throw new Exception("custom agent retained");
    }

    internal static void Probe()
    {
        var loop = new Pool();
        SetSynchronizationContext(loop);
        try
        {
            CheckAgent(0);
            CheckAgent(60000);
            var idle = new NativePool(1, 2, 0, false, true);
            using var a = socketOpen(4, false);
            using var b = socketOpen(4, false);
            using var c = socketOpen(4, false);
            saveIdle(idle, "a", a, null);
            saveIdle(idle, "a", b, null);
            saveIdle(idle, "c", c, null);
            if (!socketClosed(a) || socketClosed(b)) throw new Exception("pool per-key limit");
            makeRoom(idle, 1);
            if (!socketClosed(b) || socketClosed(c)) throw new Exception("pool total limit");
            if (idleSocket(takeIdle(idle, "c")!) != c) throw new Exception("pool checkout");
            saveIdle(idle, "c", c, null);
            using var active = socketOpen(4, false);
            var agent = http_pool.globalPool(false);
            if (agent == http_pool.globalPool(true)) throw new Exception("agent separation");
            http_pool.track(agent, active);
            if (!DateTimeOffset.TryParseExact(http_clock.httpDate(), "R",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _)) throw new Exception("HTTP date");
            loop.stop.Cancel();
            if (!socketClosed(active) || http_pool.generation(agent) != 1) throw new Exception("agent shutdown");
            if (!socketClosed(c)) throw new Exception("pool shutdown");
        }
        finally { loop.stop.Dispose(); SetSynchronizationContext(null); }
    }
}
