namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using static network_socket;
using static network_tls;

public static class network_pool
{
    public sealed class NativeIdle
    {
        internal readonly NativeSocket Socket;
        internal readonly NativeSession? Session;
        internal NativeIdle(NativeSocket socket, NativeSession? session) { Socket = socket; Session = session; }
    }

    private sealed record Entry(string Key, NativeIdle Pair, long Start);

    public sealed class NativePool(uint per, uint total, ulong lifetime, bool newest, bool evict)
    {
        private readonly LinkedList<Entry> entries = new();
        private Timer? timer;
        private CancellationTokenRegistration end;

        private sealed record Alarm(SynchronizationContext Loop, WeakReference<NativePool> Pool)
        {
            internal void Post()
            {
                Loop.Post(static state =>
                {
                    if (((WeakReference<NativePool>)state!).TryGetTarget(out var pool)) pool.Expire();
                }, Pool);
            }
        }

        // Only native resources remain when the last pool reference disappears.
        // Socket disposal is idempotent with the socket's own loop-end action.
        ~NativePool()
        {
            end.Unregister();
            timer?.Dispose();
            foreach (var entry in entries) socketClose(entry.Pair.Socket);
        }

        private void Remove(LinkedListNode<Entry> node)
        {
            entries.Remove(node);
            socketClose(node.Value.Pair.Socket);
        }

        private void Arm()
        {
            if (entries.First == null)
            {
                end.Unregister();
                timer?.Dispose();
                timer = null;
                return;
            }
            if (lifetime == 0 || timer != null) return;
            var alarm = new Alarm(ProgramDispatch.Current, new(this));
            timer = new Timer(static state => ((Alarm)state!).Post(), alarm, Due(), Timeout.Infinite);
        }

        private int Due()
        {
            double elapsed = Stopwatch.GetElapsedTime(entries.First!.Value.Start).TotalNanoseconds;
            return (int)Math.Clamp(Math.Ceiling((lifetime - elapsed) / 1e6), 0, int.MaxValue);
        }

        private void Expire()
        {
            if (lifetime == 0) return;
            while (entries.First != null && Due() == 0) Remove(entries.First);
            if (entries.Count == 0) Arm();
            else timer?.Change(Due(), Timeout.Infinite);
        }

        internal void Room(uint active)
        {
            while (entries.First != null && (ulong)entries.Count + active > total) Remove(entries.First);
            Arm();
        }

        internal void Clear()
        {
            while (entries.First != null) Remove(entries.First);
            Arm();
        }

        internal NativeIdle? Take(string key)
        {
            Expire();
            for (var n = newest ? entries.Last : entries.First; n != null; n = newest ? n.Previous : n.Next)
            {
                if (n.Value.Key != key) continue;
                entries.Remove(n);
                Arm();
                return n.Value.Pair;
            }
            return null;
        }

        private bool Admit(string key)
        {
            if (per == 0 || total == 0) return false;
            uint count = 0;
            for (var n = entries.Last; n != null; n = n.Previous)
            {
                if (n.Value.Key != key || ++count < per) continue;
                if (!evict) return false;
                Remove(n);
                break;
            }
            if (entries.Count < total) return true;
            if (!evict) return false;
            Remove(entries.First!);
            return true;
        }

        internal void Save(string key, NativeSocket socket, NativeSession? session)
        {
            Expire();
            if (!Admit(key)) { socketClose(socket); return; }
            if (entries.Count == 0)
            {
                end.Unregister();
                var token = ProgramDispatch.End(ProgramDispatch.Current);
                if (token.IsCancellationRequested) { socketClose(socket); return; }
                end = token.UnsafeRegister(static state =>
                {
                    if (((WeakReference<NativePool>)state!).TryGetTarget(out var pool)) pool.Clear();
                }, new WeakReference<NativePool>(this));
            }
            entries.AddLast(new Entry(key, new NativeIdle(socket, session), Stopwatch.GetTimestamp()));
            Arm();
        }
    }

    public static NativeSocket idleSocket(NativeIdle pair) => pair.Socket;
    public static NativeSession? idleSession(NativeIdle pair) => pair.Session;
    public static void makeRoom(NativePool pool, uint active) => pool.Room(active);
    public static void clearIdle(NativePool pool) => pool.Clear();
    public static NativeIdle? takeIdle(NativePool pool, string key) => pool.Take(key);
    public static void saveIdle(NativePool pool, string key, NativeSocket socket, NativeSession? session) =>
        pool.Save(key, socket, session);
}
