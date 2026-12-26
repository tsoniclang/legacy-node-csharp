namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Threading;
using static network_pool;
using static network_socket;

public static class http_pool
{
    public sealed class NativeAgent
    {
        internal readonly NativePool Idle;
        internal readonly List<NativeSocket> Active = [];
        internal ulong Generation;
        internal CancellationTokenRegistration End;
        internal SynchronizationContext? Owner;
        internal NativeAgent(uint free, uint total, uint timeout, bool newest) => Idle = new(free, total, (ulong)timeout * 1_000_000, newest, false);
        internal void Arm()
        {
            var loop = ProgramDispatch.Current;
            if (Owner == loop) return;
            End.Unregister(); Owner = loop;
            End = ProgramDispatch.End(loop).UnsafeRegister(static state => destroy((NativeAgent)state!), this);
        }
    }
    [ThreadStatic] private static NativeAgent? plain;
    [ThreadStatic] private static NativeAgent? secure;
    public static NativeAgent newAgent(uint free, uint total, uint timeout, bool newest) => new(free, total, timeout, newest);
    public static NativeAgent globalPool(bool tls)
    {
        NativeAgent agent = tls ? secure ??= new(256, uint.MaxValue, 5000, true) : plain ??= new(256, uint.MaxValue, 5000, true);
        agent.Arm(); return agent;
    }
    public static NativePool idlePool(NativeAgent agent) { agent.Arm(); return agent.Idle; }
    public static ulong generation(NativeAgent agent) => agent.Generation;
    public static void track(NativeAgent agent, NativeSocket socket) { agent.Arm(); agent.Active.Add(socket); }
    public static void untrack(NativeAgent agent, NativeSocket socket) => agent.Active.Remove(socket);
    public static void destroy(NativeAgent agent)
    {
        agent.Generation++; clearIdle(agent.Idle);
        while (agent.Active.Count > 0)
        {
            var socket = agent.Active[^1];
            agent.Active.RemoveAt(agent.Active.Count - 1);
            socketClose(socket);
        }
        agent.End.Unregister();
        agent.Owner = null;
    }
}
