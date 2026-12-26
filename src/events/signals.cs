namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

public static partial class events_registry
{
    internal sealed class Signals(SynchronizationContext loop) : IDisposable
    {
        private sealed class Entry
        {
            internal PosixSignalRegistration? Registration;
            internal int Listeners = 1;
        }

        private readonly Dictionary<int, Entry> active = [];
        private readonly Queue<(int Number, Entry Source)> pending = [];
        private TaskCompletionSource? waiter;

        internal bool Prepare(int number)
        {
            // Some .NET hosts accept a registration even for uncatchable signals.
            if (number == system_host.Stop || number == system_host.Kill)
                throw HostError.Failure(22, "sigaction");
            if (active.TryGetValue(number, out var entry))
            {
                entry.Listeners++;
                return false;
            }
            entry = new();
            entry.Registration = PosixSignalRegistration.Create((PosixSignal)number, signal =>
            {
                signal.Cancel = true;
                loop.Post(_ =>
                {
                    if (active.GetValueOrDefault(number) != entry) return;
                    pending.Enqueue((number, entry));
                    Wake();
                }, null);
            });
            active.Add(number, entry);
            return active.Count == 1;
        }

        internal void Release(int number)
        {
            if (!active.TryGetValue(number, out var entry) || --entry.Listeners > 0) return;
            active.Remove(number);
            entry.Registration!.Dispose();
            if (active.Count == 0) Wake();
        }

        internal int Next()
        {
            while (pending.TryDequeue(out var item))
                if (active.GetValueOrDefault(item.Number) == item.Source) return item.Number;
            return active.Count == 0 ? -1 : 0;
        }

        internal Task Wait()
        {
            if (active.Count == 0 || pending.Count > 0) return Task.CompletedTask;
            if (waiter == null)
            {
                waiter = new(TaskCreationOptions.RunContinuationsAsynchronously);
                loop.OperationStarted();
            }
            return waiter.Task;
        }

        private void Wake()
        {
            if (waiter == null) return;
            var change = waiter;
            waiter = null;
            change.SetResult();
            loop.OperationCompleted();
        }

        public void Dispose()
        {
            foreach (var entry in active.Values) entry.Registration!.Dispose();
            active.Clear();
            pending.Clear();
            Wake();
        }
    }

    public static bool prepareSignal(int number) => eventOwner().Signals.Prepare(number);
    public static int nextSignal(Ticket ticket) => ticket.Source.Signals.Next();
    public static Task waitSignal(Ticket ticket) => ticket.Source.Signals.Wait();
    public static void dispatchSignal(Ticket ticket, int number)
    {
        try { ticket.Source.Numbers(new(Kind.Signal, number), number); }
        catch (Exception error) { ticket.Source.Uncaught(error); }
    }
}
