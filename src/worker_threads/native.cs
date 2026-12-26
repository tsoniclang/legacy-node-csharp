namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using Child = child_process_system.NativeChild;
using Plan = child_process_system.NativePlan;
using Stream = stream_native.NativeStream;

public static partial class @worker_threads_native
{
    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial int poll(DescriptorWait.Interest* fds, nuint count, int timeout);
    public sealed class MessagePortHandle
    {
        internal readonly WorkerEndpoint Wire;
        internal MessagePortHandle? Attached;
        internal MessagePortHandle(WorkerEndpoint wire)
        {
            Wire = wire;
        }
    }

    public sealed class BroadcastChannelHandle
    {
        internal readonly MessagePortHandle Reader, Writer;
        internal readonly string Name;
        internal BroadcastChannelHandle(MessagePortHandle reader, MessagePortHandle writer, string name)
        {
            Reader = reader;
            Writer = writer;
            Name = name;
        }
    }

    private sealed class Service
    {
        internal WorkerIncoming? Initial;
        internal MessagePortHandle? Parent;
        internal readonly List<BroadcastChannelHandle> Rooms = [];
        internal readonly ConditionalWeakTable<WorkerEndpoint, object> Ports = new();
        internal Service(SynchronizationContext loop)
        {
            ProgramDispatch.End(loop).UnsafeRegister(static state => ((Service)state!).End(), this);
        }

        private void End()
        {
            foreach (var item in Ports) item.Key.Dispose();
            Ports.Clear();
            Initial?.Dispose();
            Initial = null;
            Parent = null;
            Rooms.Clear();
        }
    }

    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly ConditionalWeakTable<SynchronizationContext, Service> Services = new();
    private static Service Current() => Services.GetValue(ProgramDispatch.Current, static loop => new Service(loop));
    // Loop shutdown closes live endpoints, but must not keep an unused channel alive.
    internal static void Observe(WorkerEndpoint endpoint)
    {
        var service = Current();
        service.Ports.Add(endpoint, service);
    }

    public static unsafe MessagePortHandle? parentHandle(int fd, long key)
    {
        var owner = Current();
        if (fd < 0)
            return owner.Parent;
        var socket = new SafeFileHandle(fd, true);
        var endpoint = new WorkerEndpoint(socket, key);
        var packet = new WorkerIncoming();
        try
        {
            while (true)
            {
                int result = packet.Receive(socket);
                if (result == 1)
                    break;
                if (result < 0)
                    throw new IOException("ERR_WORKER_NOT_RUNNING: Worker data is missing");
                DescriptorWait.Interest item = new()
                {
                    Fd = fd,
                    Events = 1
                };
                while (poll(&item, 1, -1) < 0)
                {
                    int code = Marshal.GetLastPInvokeError();
                    if (code != 4)
                        throw HostError.Failure(code, "poll");
                }
            }

            if (packet.Rights.Count != 0)
                throw WorkerTransport.Invalid("Worker data cannot carry ports");
            owner.Initial?.Dispose();
            owner.Initial = packet;
            owner.Parent = new MessagePortHandle(endpoint);
            return owner.Parent;
        }
        catch
        {
            packet.Dispose();
            endpoint.Dispose();
            throw;
        }
    }

    public static int dataKind() => Current().Initial?.Tag ?? 0;
    public static string dataText() => Current().Initial is { } initial ? Utf8.GetString(initial.Data) : "";
    public static byte[] dataBytes() => Current().Initial is { } initial ? initial.Data.ToArray() : [];
    public static MessagePortHandle pair(long left, long right)
    {
        var(a, b) = WorkerTransport.Pair();
        WorkerEndpoint? first = null;
        try
        {
            first = new WorkerEndpoint(a, left);
            return new MessagePortHandle(first)
            {
                Attached = new MessagePortHandle(new WorkerEndpoint(b, right))
            };
        }
        catch
        {
            first?.Dispose();
            a.Dispose();
            b.Dispose();
            throw;
        }
    }

    public static MessagePortHandle partner(MessagePortHandle first)
    {
        var endpoint = first.Attached ?? throw new IOException("ERR_CLOSED_MESSAGE_PORT: Missing partner");
        first.Attached = null;
        return endpoint;
    }

    public static void inherited(Plan plan, MessagePortHandle sender)
    {
        plan.Channel = WorkerTransport.Number(sender.Wire.Open());
        var env = plan.Environment is null ? ProcessEnvironment.Snapshot().Select(x => x.Key + "=" + x.Value).ToList() : new List<string>(plan.Environment);
        env.Add("TSONIC_PARENT_PID=" + Environment.ProcessId);
        env.Add("TSONIC_PARENT_FD=" + plan.Channel);
        plan.Environment = env.ToArray();
    }

    public static Stream streamFor(Child child, int index) => child_process_system.childPipe(child, index) ?? new Stream
    {
        Eof = true
    };
    public static void endWorker(Child child)
    {
        if (child.Monitor is not null)
        {
            _ = child_process_system.sendSignal(child, 9);
            child_process_system.waitStatus(child);
        }
    }

    public static long keyOf(MessagePortHandle h) => h.Wire.Key;
    public static bool portIsClosed(MessagePortHandle h) => h.Wire.Closing;
    public static bool beginReading(MessagePortHandle h)
    {
        if (h.Wire.Started || h.Wire.Closing)
            return false;
        h.Wire.Started = true;
        return true;
    }

    public static void finishPort(MessagePortHandle h) => h.Wire.Finish();
    public static int receive(MessagePortHandle h)
    {
        if (!h.Wire.Started)
            return 0;
        if (h.Wire.Closing)
            return -1;
        return h.Wire.Incoming.Receive(h.Wire.Open());
    }

    public static Task readReady(MessagePortHandle h) => h.Wire.Wait(1);
    public static Task writeReady(MessagePortHandle h) => h.Wire.Wait(4);
    public static void nextFrame(MessagePortHandle h)
    {
        h.Wire.Incoming.Dispose();
        h.Wire.Incoming = new();
        h.Attached = null;
    }

    private static WorkerIncoming Delivered(MessagePortHandle handle)
    {
        var frame = handle.Wire.Incoming;
        frame.Delivered = true;
        return frame;
    }

    public static bool byteMessage(MessagePortHandle h) => h.Wire.Incoming.Tag == 2;
    public static string readText(MessagePortHandle h) => Utf8.GetString(Delivered(h).Data);
    public static byte[] readBytes(MessagePortHandle h) => Delivered(h).Data.ToArray();
    public static MessagePortHandle? readPort(MessagePortHandle h, long key)
    {
        if (h.Attached == null && Delivered(h).StartWithState(key) is { } wire)
            h.Attached = new MessagePortHandle(wire);
        return h.Attached;
    }

    public static bool resumeWriting(MessagePortHandle h) => h.Wire.Resume();
    private static bool Post(MessagePortHandle h, byte tag, ReadOnlySpan<byte> data, string? text, MessagePortHandle? port)
    {
        h.Wire.Open();
        if (ReferenceEquals(h.Wire, port?.Wire))
            throw WorkerTransport.Invalid("Cannot transfer the sending port");
        port?.Wire.Open();
        var frame = WorkerOutgoing.Create(tag, data, text, port?.Wire);
        bool pending;
        try
        {
            pending = h.Wire.Enqueue(frame);
        }
        catch
        {
            frame.Dispose();
            throw;
        }

        port?.Wire.Dispose();
        return pending;
    }

    public static bool postBytes(MessagePortHandle h, ReadOnlySpan<byte> data, MessagePortHandle? p) => Post(h, 2, data, null, p);
    public static bool postText(MessagePortHandle h, string text, MessagePortHandle? p) => Post(h, 1, [], text, p);
    public static bool postEmpty(MessagePortHandle h) => Post(h, 0, [], null, null);
    public static bool flush(MessagePortHandle h) => h.Wire.Flush();
    public static BroadcastChannelHandle joinRoom(string name, long first, long second)
    {
        var reader = pair(first, second);
        var room = new BroadcastChannelHandle(reader, partner(reader), name);
        Current().Rooms.Add(room);
        return room;
    }

    public static string channelName(BroadcastChannelHandle h) => h.Name;
    public static MessagePortHandle roomReader(BroadcastChannelHandle h) => h.Reader;
    public static uint roomCount() => (uint)Current().Rooms.Count;
    public static MessagePortHandle? roomTarget(BroadcastChannelHandle source, uint index)
    {
        var rooms = Current().Rooms;
        if (index >= rooms.Count)
            return null;
        var peer = rooms[(int)index];
        return ReferenceEquals(source, peer) || source.Name != peer.Name || !peer.Reader.Wire.Started || peer.Reader.Wire.Closing ? null : peer.Writer;
    }

    public static void leaveRoom(BroadcastChannelHandle room)
    {
        if (Current().Rooms.Remove(room))
            finishPort(room.Writer);
    }
}
