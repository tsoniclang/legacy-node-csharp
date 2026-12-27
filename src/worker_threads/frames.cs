namespace tsonic.node_csharp;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using static WorkerTransport;

internal sealed class WorkerIncoming : IDisposable
{
    private enum Stage
    {
        Header,
        Input,
        Output,
        Table,
        Body,
        Done
    }

    private Stage stage;
    private byte[] bytes = new byte[5];
    private int target = 5, filled, payload, input, output, table;
    internal readonly List<SafeFileHandle> Rights = [];
    internal bool Delivered;
    internal int Tag => bytes[0];
    internal ReadOnlySpan<byte> Data => bytes.AsSpan(payload, filled - payload);
    internal ReadOnlySpan<byte> Prefix => Delivered ? [] : bytes.AsSpan(0, filled);

    private uint Word(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));
    private void Need(long size, Stage next)
    {
        if (size > Array.MaxLength)
            throw new IOException("ERR_OUT_OF_RANGE: Worker message too large");
        target = (int)size;
        stage = next;
    }

    // Read no bytes of the next frame. A restored prefix can cross several stages.
    private void Advance()
    {
        while (filled >= target && stage != Stage.Done)
        {
            switch (stage)
            {
                case Stage.Header:
                    if (Tag > 2)
                        throw new IOException("ERR_INVALID_ARG_VALUE: Unknown worker message");
                    if (Rights.Count == 0)
                        Need(5L + Word(1), Stage.Body);
                    else
                        Need(9, Stage.Input);
                    break;
                case Stage.Input:
                    input = checked((int)Word(5));
                    Need(13L + input, Stage.Output);
                    break;
                case Stage.Output:
                    output = checked((int)Word(9 + input));
                    Need(17L + input + output, Stage.Table);
                    break;
                case Stage.Table:
                    table = target;
                    if (Word(table - 4) != Rights.Count - 1)
                        throw Invalid("Descriptor count mismatch");
                    Need(table + (Rights.Count - 1) * 4L + Word(1), Stage.Body);
                    break;
                case Stage.Body:
                    payload = target - (int)Word(1);
                    if (filled != target)
                        throw Invalid("Extra input beyond the transferred frame");
                    if (Rights.Count != 0)
                        CheckOffsets();
                    stage = Stage.Done;
                    break;
            }
        }
    }

    private uint Offset(int item) => Word(table + (item - 1) * 4);
    private void CheckOffsets()
    {
        long last = -1;
        for (int i = 1; i < Rights.Count; ++i)
        {
            uint at = Offset(i);
            if (at == uint.MaxValue)
            {
                if (last >= 0 || input == 0)
                    throw Invalid("Misplaced input descriptor");
                continue;
            }

            if (at >= output || at < last)
                throw Invalid("Output descriptor offset out of bounds");
            last = at;
        }
    }

    private void Restore(ReadOnlySpan<byte> prefix)
    {
        if (prefix.IsEmpty)
            return;
        bytes = prefix.ToArray();
        filled = bytes.Length;
    }

    internal WorkerEndpoint? StartWithState(long key)
    {
        if (Rights.Count == 0)
            return null;
        var wire = new WorkerEndpoint(Rights[0], key);
        try
        {
            int i = 1;
            while (i < Rights.Count && Offset(i) == uint.MaxValue)
                wire.Incoming.Rights.Add(Rights[i++]);
            wire.Incoming.Restore(bytes.AsSpan(9, input));
            int start = 0;
            while (start < output)
            {
                var group = new List<SafeFileHandle>();
                while (i < Rights.Count && Offset(i) == start)
                    group.Add(Rights[i++]);
                int end = i == Rights.Count ? output : (int)Offset(i);
                wire.Output.Enqueue(new WorkerOutgoing(bytes.AsMemory(13 + input + start, end - start), group));
                start = end;
            }

            Rights.Clear();
            return wire;
        }
        catch
        {
            wire.Dispose();
            throw;
        }
    }

    internal int Receive(SafeFileHandle socket)
    {
        int fd = Number(socket);
        try
        {
            Advance();
            while (stage != Stage.Done)
            {
                int size = Math.Min(65536, target - filled);
                if (bytes.Length < filled + size)
                    Array.Resize(ref bytes, Math.Min(target, Math.Max(filled + size, (int)Math.Min(2L * bytes.Length, Array.MaxLength))));
                nint n = WorkerTransport.Receive(fd, bytes.AsSpan(filled, size), filled == 0 ? Rights : null);
                if (n > 0)
                {
                    filled += (int)n;
                    Advance();
                    continue;
                }

                if (n < 0)
                {
                    int code = Marshal.GetLastPInvokeError();
                    if (code == 4)
                        continue;
                    if (code == (OperatingSystem.IsMacOS() ? 35 : 11))
                        return 0;
                    if (code != (OperatingSystem.IsMacOS() ? 54 : 104))
                        throw HostError.Failure(code, "recvmsg");
                }

                if (filled == 0)
                    return -1;
                throw new IOException("ERR_MESSAGE_PORT_CLOSED: Incomplete worker message");
            }

            return 1;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (var handle in Rights)
            handle.Dispose();
        Rights.Clear();
    }
}

internal sealed class WorkerOutgoing(ReadOnlyMemory<byte> bytes, List<SafeFileHandle> rights) : IDisposable
{
    private ReadOnlyMemory<byte> pending = bytes;
    private static void Word(Span<byte> span, int offset, uint number) => BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(offset), number);
    private static int CheckSize(long size) => size <= Array.MaxLength ? (int)size : throw new IOException("ERR_OUT_OF_RANGE: Worker message too large");
    private static SafeFileHandle Copy(SafeFileHandle fd) => new(Descriptors.Duplicate(Number(fd)), true);
    internal static WorkerOutgoing Create(byte tag, ReadOnlySpan<byte> data, string? text, WorkerEndpoint? wire)
    {
        int length = text == null ? data.Length : Encoding.UTF8.GetByteCount(text);
        var handles = new List<SafeFileHandle>();
        try
        {
            byte[] frame = wire == null ? GC.AllocateUninitializedArray<byte>(CheckSize(5L + length)) : TakeState(wire, length, handles);
            frame[0] = tag;
            Word(frame, 1, (uint)length);
            Span<byte> payload = frame.AsSpan(frame.Length - length);
            if (text == null)
                data.CopyTo(payload);
            else
                Encoding.UTF8.GetBytes(text, payload);
            return new(frame, handles);
        }
        catch
        {
            foreach (var handle in handles)
                handle.Dispose();
            throw;
        }
    }

    private readonly List<SafeFileHandle> attachments = rights;
    private static byte[] TakeState(WorkerEndpoint wire, int length, List<SafeFileHandle> handles)
    {
        var incoming = wire.Incoming;
        var input = incoming.Prefix;
        int count = incoming.Delivered ? 0 : incoming.Rights.Count;
        long output = 0;
        foreach (var item in wire.Output)
        {
            output += item.pending.Length;
            count += item.attachments.Count;
            if (count >= Limit)
                throw Invalid("Too many transferred descriptors");
        }

        if (count >= Limit)
            throw Invalid("Too many transferred descriptors");
        int header = CheckSize(17L + input.Length + output + count * 4);
        var frame = GC.AllocateUninitializedArray<byte>(CheckSize((long)header + length));
        Word(frame, 5, (uint)input.Length);
        input.CopyTo(frame.AsSpan(9));
        Word(frame, 9 + input.Length, (uint)output);
        int body = 13 + input.Length;
        int table = body + (int)output;
        Word(frame, table, (uint)count);
        handles.Add(Copy(wire.Open()));
        if (!incoming.Delivered)
        {
            foreach (var descriptor in incoming.Rights)
            {
                Word(frame, table += 4, uint.MaxValue);
                handles.Add(Copy(descriptor));
            }
        }

        int offset = 0;
        foreach (var item in wire.Output)
        {
            foreach (var descriptor in item.attachments)
            {
                Word(frame, table += 4, (uint)offset);
                handles.Add(Copy(descriptor));
            }

            item.pending.Span.CopyTo(frame.AsSpan(body + offset));
            offset += item.pending.Length;
        }

        return frame;
    }

    internal int Flush(SafeFileHandle socket)
    {
        while (!pending.IsEmpty)
        {
            nint n = Send(Number(socket), pending.Span, attachments);
            if (n > 0)
            {
                pending = pending.Slice((int)n);
                Dispose();
                continue;
            }

            if (n == 0)
                throw new IOException("EIO: sendmsg returned zero");
            int code = Marshal.GetLastPInvokeError();
            if (code == 4)
                continue;
            if (code == (OperatingSystem.IsMacOS() ? 35 : 11))
                return 0;
            if (code == 32 || code == (OperatingSystem.IsMacOS() ? 54 : 104))
                return -1;
            throw HostError.Failure(code, "sendmsg");
        }

        return 1;
    }

    public void Dispose()
    {
        foreach (var handle in attachments)
            handle.Dispose();
        attachments.Clear();
    }
}
