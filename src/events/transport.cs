namespace tsonic.node_csharp;
using System;
using System.Threading;

public static class events_transport
{
    public sealed class NativeTurn
    {
        private readonly Kept<Action> callback;
        private readonly SynchronizationContext loop = ProgramDispatch.Current;
        private readonly CancellationTokenRegistration close;
        internal NativeTurn(Action handler)
        {
            callback = new(handler);
            close = ProgramDispatch.End(loop).Register(callback.End);
        }
        internal void Queue() => loop.Post(static state => ((NativeTurn)state!).Run(), this);
        internal void Cancel()
        {
            close.Dispose();
            callback.End();
        }
        private void Run()
        {
            close.Dispose();
            callback.Call(static handler => handler(), last: true);
        }
    }

    public static NativeTurn nativeTurn(Action handler) => new(handler);
    public static void nativeRefresh(NativeTurn turn) => turn.Queue();
    public static void nativeCancel(NativeTurn turn) => turn.Cancel();
    public static void uncaught(Exception error) => events_registry.eventOwner().Uncaught(error);
}
