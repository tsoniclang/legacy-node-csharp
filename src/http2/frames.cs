namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

internal static class Http2Frames
{
    [StructLayout(LayoutKind.Sequential)] internal struct Header { internal nuint Length; internal int Stream; internal byte Kind, Flags, Reserved; }
    [StructLayout(LayoutKind.Sequential)] internal struct Goaway { internal Header Header; internal int Last; internal uint Code; internal unsafe byte* Data; internal nuint Length; internal byte Reserved; }
    internal sealed class Event(uint kind, int stream, uint code = 0)
    {
        internal readonly uint Kind = kind, Code = code;
        internal readonly int Stream = stream;
        internal byte[] Data = [];
        internal string[] Fields = [];
    }
    internal sealed class Body(byte[] bytes) { internal readonly byte[] Bytes = bytes; internal int Offset; }
    internal sealed class Context(uint limit)
    {
        internal readonly Queue<Event> Events = new();
        internal readonly List<string> Fields = [];
        internal readonly Dictionary<int, Body> Bodies = [];
        internal readonly uint Limit = limit;
        internal long Weight, Received;
    }
    internal static Context Get(nint state) => (Context)GCHandle.FromIntPtr(state).Target!;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal unsafe static int Begin(nint session, Header* frame, nint user)
    {
        try { var c = Get(user); c.Fields.Clear(); c.Weight = 0; return frame->Kind == 5 ? -521 : 0; } catch { return -902; }
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal unsafe static int Field(nint session, Header* frame, byte* name, nuint nl, byte* value, nuint vl, byte flags, nint user)
    {
        try { var c = Get(user); c.Weight += checked((long)nl + (long)vl + 32); if (c.Weight > c.Limit) return -521;
            c.Fields.Add(Encoding.UTF8.GetString(new ReadOnlySpan<byte>(name, checked((int)nl))));
            c.Fields.Add(Encoding.UTF8.GetString(new ReadOnlySpan<byte>(value, checked((int)vl)))); return 0; } catch { return -902; }
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal unsafe static int Data(nint session, byte flags, int id, byte* data, nuint size, nint user)
    {
        try { if (size != 0) { var c = Get(user); c.Received += checked((long)size); c.Events.Enqueue(new Event(0, id) { Data = new ReadOnlySpan<byte>(data, checked((int)size)).ToArray() }); } return 0; } catch { return -902; }
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal unsafe static int Receive(nint session, Header* frame, nint user)
    {
        try {
            var c = Get(user); int id = frame->Stream; byte kind = frame->Kind; bool bit = (frame->Flags & 1) != 0;
            if (kind == 1) { c.Events.Enqueue(new Event(1,id) { Fields = c.Fields.ToArray() }); c.Fields.Clear(); }
            if (kind <= 1 && bit) c.Events.Enqueue(new Event(2,id));
            else if (kind == 4 && !bit) c.Events.Enqueue(new Event(4,id));
            else if (kind == 6 && bit) c.Events.Enqueue(new Event(5,id) { Data = new ReadOnlySpan<byte>((byte*)(frame + 1),8).ToArray() });
            else if (kind == 7) { var go = (Goaway*)frame; c.Events.Enqueue(new Event(6,go->Last,go->Code) { Data = new ReadOnlySpan<byte>(go->Data,checked((int)go->Length)).ToArray() }); }
            return 0;
        } catch { return -902; }
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Closed(nint session, int id, uint code, nint user)
    { try { var c = Get(user); c.Bodies.Remove(id); c.Events.Enqueue(new Event(3,id,code)); return 0; } catch { return -902; } }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal unsafe static int Sent(nint session, Header* frame, nint user)
    { try { var c = Get(user); if (frame->Kind == 1) c.Events.Enqueue(new Event(7,frame->Stream)); else if (frame->Kind == 7) { uint code = ((Goaway*)frame)->Code; c.Events.Enqueue(new Event(code == 0 ? 9U : 8U,0,code)); } return 0; } catch { return -902; } }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal unsafe static int Unsent(nint session, Header* frame, int reason, nint user)
    { try { if (frame->Kind == 1) Get(user).Events.Enqueue(new Event(3,frame->Stream,7)); return 0; } catch { return -902; } }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal unsafe static nint Read(nint session, int id, byte* output, nuint size, uint* flags, nint source, nint user)
    {
        try { var c = Get(user); if (!c.Bodies.TryGetValue(id,out var body)) return -902;
            int count = (int)Math.Min((ulong)size, (ulong)(body.Bytes.Length-body.Offset));
            body.Bytes.AsSpan(body.Offset,count).CopyTo(new Span<byte>(output,count)); body.Offset += count;
            if (body.Offset == body.Bytes.Length) { *flags |= 1; c.Bodies.Remove(id); c.Events.Enqueue(new Event(10,id)); }
            return count;
        } catch { return -902; }
    }
}
