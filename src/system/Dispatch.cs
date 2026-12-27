namespace tsonic.node_csharp;
using System;
using System.Threading;

internal static class ProgramDispatch
{
    internal static SynchronizationContext Current => SynchronizationContext.Current
        ?? throw new InvalidOperationException("Operation requires the program loop");

    internal static CancellationToken End(SynchronizationContext loop) =>
        (CancellationToken)((IServiceProvider)loop).GetService(typeof(CancellationToken))!;

    internal static void Release(Delegate callback) => (callback.Target as IDisposable)?.Dispose();
}
