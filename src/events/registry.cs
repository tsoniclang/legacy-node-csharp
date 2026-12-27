namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Threading;
using Notice = System.Action<string, string, string?, string?>;
using Hooks = System.Action<System.Action, System.Action, System.Func<System.Exception, bool>, System.Func<System.Exception, bool>>;

public static partial class events_registry
{
    internal enum Kind { Ending, Failure, Warning, Stream, Signal, Private }
    internal readonly record struct Key(Kind Kind, long Id = 0, bool Flag = false);

    public sealed class Ticket
    {
        internal readonly Owner Source;
        internal readonly Key Key;
        internal readonly Kept<Action<int>>? Number;
        internal readonly Kept<Notice>? Message;
        internal bool Active;
        internal Ticket(Owner source, Key key, Delegate callback)
        {
            Source = source;
            Key = key;
            if (callback is Action<int> number) Number = new(number);
            else Message = new((Notice)callback);
        }
    }

    public sealed class Owner
    {
        internal readonly SynchronizationContext Loop = ProgramDispatch.Current;
        internal readonly List<Ticket> List = [];
        internal readonly Queue<events_warning.Warning> Warnings = [];
        internal readonly Signals Signals;
        internal ulong[]? Original;
        internal Owner()
        {
            Signals = new(Loop);
            var register = (Hooks)((IServiceProvider)Loop).GetService(typeof(Hooks))!;
            register(Before, Exit, error => Failure(false, error), error => Failure(true, error));
            ProgramDispatch.End(Loop).Register(Cleanup);
        }

        private void Before()
        {
            events_warning.Flush(this);
            Numbers(new(Kind.Ending, Flag: true), @process.EndingStatus);
        }

        private void Exit()
        {
            try { Numbers(new(Kind.Ending), @process.EndingStatus); }
            finally { Restore(this); }
        }

        private void Cleanup()
        {
            if (ReferenceEquals(current, this)) current = null;
            Restore(this);
            foreach (var ticket in List.ToArray()) detach(ticket);
            Signals.Dispose();
            Warnings.Clear();
        }

        internal bool Failure(bool task, Exception error) =>
            (task && Notices(new(Kind.Failure, Flag: true), error.Message))
                || Notices(new(Kind.Failure), error.Message);

        internal void Uncaught(Exception error)
        {
            if (!Failure(false, error)) ExceptionDispatchInfo.Throw(error);
        }

        private bool Deliver(Key key, Action<Ticket> call)
        {
            bool delivered = false;
            foreach (var ticket in List.ToArray())
            {
                if (ticket.Key != key || ticket.Number?.Ended == true || ticket.Message?.Ended == true) continue;
                // A private message listener can close its port. Only the other
                // registrations can handle that nested close notification.
                if (ticket.Active && key.Kind == Kind.Private) continue;
                if (ticket.Active) throw new InvalidOperationException("Recursive listener invocation");
                ticket.Active = true;
                try { call(ticket); }
                finally { ticket.Active = false; }
                delivered = true;
            }
            return delivered;
        }

        internal void Numbers(Key key, int n) =>
            Deliver(key, ticket => ticket.Number!.Call(n, static (listen, value) => listen(value)));

        internal bool Notices(Key key, string message, string name = "", string? code = null, string? detail = null) =>
            Deliver(key, ticket => ticket.Message!.Call(listen => listen(message, name, code, detail)));
    }

    [ThreadStatic] private static Owner? current;
    private static long sequence;
    public static Owner eventOwner() => current ??= new Owner();

    private static Ticket Add(Key key, Delegate callback)
    {
        var source = eventOwner();
        var ticket = new Ticket(source, key, callback);
        source.List.Add(ticket);
        return ticket;
    }

    public static Ticket endingListener(bool before, Action<int> listener) =>
        Add(new(Kind.Ending, Flag: before), listener);
    public static Ticket failureListener(bool task, Notice listener) => Add(new(Kind.Failure, Flag: task), listener);
    public static Ticket warningListener(Notice listener) => Add(new(Kind.Warning), listener);
    public static Ticket streamListener(int fd, bool drain, Notice listener) => Add(new(Kind.Stream, fd, drain), listener);
    public static Ticket signalListener(int? number, Action<int> listener) => Add(new(Kind.Signal, number ?? 0), listener);
    public static Ticket privateListener(long key, Action<int> listener) => Add(new(Kind.Private, key), listener);

    public static void detach(Ticket ticket)
    {
        if (!ticket.Source.List.Remove(ticket)) return;
        if (ticket.Key.Kind == Kind.Signal && ticket.Key.Id != 0)
            ticket.Source.Signals.Release((int)ticket.Key.Id);
        ticket.Number?.End();
        ticket.Message?.End();
    }

    public static void reportStream(int fd, bool drain, string message)
    {
        var owner = eventOwner();
        try { owner.Notices(new(Kind.Stream, fd, drain), message); }
        catch (Exception error) { owner.Uncaught(error); }
    }

    public static long privateKey() => Interlocked.Increment(ref sequence);
    public static void dispatchPrivate(long key, int code)
    {
        var owner = eventOwner();
        try { owner.Numbers(new(Kind.Private, key), code); }
        catch (Exception error) { owner.Uncaught(error); }
    }
    public static void endPrivate(long key)
    {
        if (current is not { } owner) return;
        foreach (var ticket in owner.List.ToArray())
            if (ticket.Key == new Key(Kind.Private, key)) detach(ticket);
    }

    [DoesNotReturn]
    public static void endProgram(int code)
    {
        if (current is { } owner) Restore(owner);
        var service = (IServiceProvider)ProgramDispatch.Current;
        ((Action<int>)service.GetService(typeof(Action<int>))!)(code);
        throw new InvalidOperationException("Exit returned");
    }
}
