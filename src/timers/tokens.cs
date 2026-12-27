namespace tsonic.node_csharp;
using NativeTimer = timers_handles.NativeTimer;

public static class timers_tokens
{
    public sealed class TimeoutHandle
    {
        internal readonly NativeTimer Timer;
        internal TimeoutHandle(NativeTimer timer) => Timer = timer;
    }

    public sealed class ImmediateHandle
    {
        internal readonly NativeTimer Timer;
        internal ImmediateHandle(NativeTimer timer) => Timer = timer;
    }
}
