namespace tsonic.node_csharp;
using System;

// Registrations and calls belong to the program thread. A nested invocation
// can remove its own registration while an outer invocation is still active.
internal sealed class Kept<T>(T handler) where T : Delegate
{
    private T? target = handler;
    private int active;
    internal bool Ended { get; private set; }

    internal void Call(Action<T> invoke, bool last = false)
        => Call(invoke, static (callback, action) => action(callback), last);

    internal void Call<TState>(TState state, Action<T, TState> invoke, bool last = false)
    {
        if (Ended) return;
        active++;
        if (last) Ended = true;
        try { invoke(target!, state); }
        finally
        {
            active--;
            if (Ended) End();
        }
    }

    internal void End()
    {
        Ended = true;
        if (active != 0 || target == null) return;
        var detached = target;
        target = null;
        ProgramDispatch.Release(detached);
    }
}
