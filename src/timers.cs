namespace tsonic.node_csharp;
using System;
using static timers_tokens;

public static class @timers
{
    public static TimeoutHandle setTimeoutNative(Action callback, uint delay, bool repeat) =>
        new(new timers_handles.NativeTimer(callback, delay, repeat));
    public static ImmediateHandle setImmediateNative(Action callback) =>
        new(new timers_handles.NativeTimer(callback, 0, false));
    public static void clearTimeoutNative(TimeoutHandle timer) => timer.Timer.Cancel();
    public static void clearImmediateNative(ImmediateHandle timer) => timer.Timer.Cancel();
    public static void refreshNativeTimer(TimeoutHandle timer) => timer.Timer.Refresh();
    public static void refTimeoutNative(TimeoutHandle timer) => timer.Timer.SetRef(true);
    public static void unrefTimeoutNative(TimeoutHandle timer) => timer.Timer.SetRef(false);
    public static bool hasRefTimeoutNative(TimeoutHandle timer) => timer.Timer.HasRef;
    public static bool isClosedTimeoutNative(TimeoutHandle timer) => timer.Timer.Closed;
    public static void refImmediateNative(ImmediateHandle timer) => timer.Timer.SetRef(true);
    public static void unrefImmediateNative(ImmediateHandle timer) => timer.Timer.SetRef(false);
    public static bool hasRefImmediateNative(ImmediateHandle timer) => timer.Timer.HasRef;
    public static bool isClosedImmediateNative(ImmediateHandle timer) => timer.Timer.Closed;
}
