namespace tsonic.node_csharp;
using System;
using System.IO;

internal sealed class CodecInput
{
    internal byte[] Data = [];
    internal int Offset;
    internal bool Final, Pending, Ended;
    internal string? Failure;
    internal void Begin(byte[] data, bool finish)
    {
        if (Failure is not null) throw new InvalidDataException(Failure);
        if (Pending) throw new InvalidOperationException("Still processing the previous input");
        if (Ended)
        {
            if (data.Length != 0) { Fail("Unexpected bytes after compressed data"); throw new InvalidDataException(Failure); }
            return;
        }
        Data = data; Offset = 0; Final = finish; Pending = finish || data.Length > 0;
    }
    internal void Consumed(bool ended) { Pending = false; Ended = ended; Data = []; }
    internal void Fail(string text) { Failure = text; Consumed(true); }
}
