namespace tsonic.node_csharp;
using System;

public static class network_framing
{
    public static uint asciiRun(ReadOnlySpan<byte> data, byte mark)
    {
        int control = data.IndexOfAnyExceptInRange((byte)32, (byte)126);
        int length = control < 0 ? data.Length : control;
        int stop = data[..length].IndexOf(mark);
        return (uint)(stop < 0 ? length : stop);
    }
}
