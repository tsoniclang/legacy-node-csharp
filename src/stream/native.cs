using System;
using System.ComponentModel;
using System.IO;
using FileHandle = fs_handle.FileHandleHandle;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

public static partial class stream_native
{
    public sealed class NativeStream
    {
        internal string? Path;
        internal string Flags = "r";
        internal uint Mode;
        internal bool Auto;
        internal FileHandle? File;
        internal CancellationTokenRegistration OpeningCleanup;
        internal int? Descriptor;
        internal long? Position;
        internal long? End;
        internal uint Count = 65536;
        internal bool Reading, Closed, Eof, WriteEnded;
        internal byte[]? Ready;
        internal string? Error;
        internal TaskCompletionSource Changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    public sealed class Adoption
    {
        internal readonly NativeStream State;
        internal readonly bool Owns;
        internal bool Paused, Closed;
        internal Adoption(NativeStream state, bool owns) { State = state; Owns = owns; }
    }
    [StructLayout(LayoutKind.Sequential)] private struct PollFd { internal int Fd; internal short Events, Returned; }
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial int poll(PollFd* fds, nuint count, int timeout);
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial nint read(int fd, void* buffer, nuint count);
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial nint write(int fd, void* buffer, nuint count);
    internal static NativeStream standard(int fd) => new() { Descriptor = fd };
    public static NativeStream fileRequest(string path, string flags, uint mode, bool autoClose) =>
        new() { Path = path, Flags = flags, Mode = mode, Auto = autoClose };
    public static void fileRange(NativeStream file, long? start, long? end, uint count)
    {
        file.Position = start ?? (end.HasValue ? 0 : null);
        file.End = end;
        file.Count = Math.Max(1, count);
    }
    public static Adoption adopt(NativeStream stream, bool owns) => new(stream, owns);
    public static int? standardDescriptor(Adoption port) => port.State.Descriptor;
    public static bool regular(Adoption port) => !port.State.Descriptor.HasValue;
    public static bool opening(Adoption port) => port.State.Path is not null;
    private static void Notify(NativeStream s)
    {
        var old = s.Changed;
        s.Changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        old.TrySetResult();
    }
    private static IOException Closed() => new("ERR_STREAM_DESTROYED: stream closed");
    public static async Task<NativeStream> openFile(Adoption port)
    {
        var request = port.State;
        string path = request.Path ?? throw Closed();
        string flags = request.Flags;
        uint mode = request.Mode;
        var ending = ProgramDispatch.End(ProgramDispatch.Current);
        return await Task.Run(() =>
        {
            var file = FileHandle.open(path, flags, true, mode);
            var result = new NativeStream { File = file };
            result.OpeningCleanup = ending.UnsafeRegister(static state => ((FileHandle)state!).closeQuietly(), file);
            if (ending.IsCancellationRequested) { result.OpeningCleanup.Unregister(); throw new OperationCanceledException(ending); }
            return result;
        });
    }
    public static void opened(Adoption port, NativeStream stream)
    {
        var s = port.State; s.Path = null;
        stream.OpeningCleanup.Unregister();
        if (s.Closed || port.Closed) stream.File?.Dispose();
        else s.File = stream.File;
        Notify(s);
    }
    public static void failedFile(Adoption port, string error)
    {
        var s = port.State; s.Path = null; s.Error = error; Notify(s);
    }
    private static async Task Until(NativeStream s, Func<NativeStream, bool> ready)
    {
        while (true)
        {
            if (s.Error is not null) throw new IOException(s.Error);
            if (s.Closed || ready(s)) return;
            await s.Changed.Task;
        }
    }
    public static Task waitOpen(Adoption port) => Until(port.State, static s => s.Path is null);
    public static bool ended(Adoption port) => port.State.Eof || port.State.Closed || port.Closed;
    public static void pause(Adoption port, bool paused) { port.Paused = paused; if (!paused) Notify(port.State); }
    public static void detach(Adoption port) { Notify(port.State); }
    public static bool startRead(Adoption port, bool ahead)
    {
        var s = port.State;
        if (s.Reading || ended(port) || s.Ready != null || s.Error != null || port.Paused || opening(port)) return false;
        if (!regular(port) || ahead && (!port.Owns || s.End < s.Position)) return false;
        s.Reading = true; return true;
    }
    public static async Task<byte[]> readFileChunk(Adoption port)
    {
        await waitOpen(port);
        var s = port.State;
        var file = s.File ?? throw Closed();
        long size = s.Count;
        if (s.End is long end)
        {
            long remaining = end - (s.Position ?? 0);
            if (remaining < size) size = Math.Max(0, remaining + 1);
        }
        return await file.readAsync(s.Position, checked((uint)size));
    }
    public static void deliver(Adoption port, byte[] data, string? error)
    {
        var s = port.State; s.Reading = false;
        if (s.Closed) return;
        s.Error = error;
        if (data.Length == 0) { s.Eof = true; if (s.Auto) { s.File?.closeQuietly(); s.File = null; } }
        else { if (s.Position.HasValue) s.Position += data.Length; s.Ready = data; }
        Notify(s);
    }
    private static unsafe bool Ready(int fd, short events, int timeout)
    {
        PollFd item = new() { Fd = fd, Events = events };
        while (true)
        {
            if (poll(&item, 1, timeout) >= 0) return item.Returned != 0;
            int error = Marshal.GetLastPInvokeError();
            if (error != 4) throw HostError.Failure(error, "stream");
        }
    }
    public static unsafe byte[]? takeBytes(Adoption port)
    {
        var s = port.State;
        if (s.Error is not null) throw new IOException(s.Error);
        if (port.Closed || port.Paused || s.Closed || s.Eof) return null;
        if (s.Descriptor == 0 && Ready(0, 1, 0))
        {
            var data = new byte[checked((int)s.Count)];
            fixed (byte* p = data)
            {
                nint n;
                do { n = read(0, p, (nuint)data.Length); } while (n < 0 && Marshal.GetLastPInvokeError() == 4);
                if (n < 0)
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error == (OperatingSystem.IsMacOS() ? 35 : 11)) return null;
                    throw HostError.Failure(error, "stream");
                }
                if (n == 0) { s.Eof = true; return null; }
                Array.Resize(ref data, checked((int)n));
                return data;
            }
        }
        var result = s.Ready; s.Ready = null; return result;
    }
    private static async Task PollAsync(Adoption port, short events)
    {
        var loop = ProgramDispatch.Current;
        var ending = ProgramDispatch.End(loop);
        while (!ending.IsCancellationRequested && !ended(port))
        {
            if (port.Paused)
            {
                await Until(port.State, s => port.Closed || !port.Paused);
                continue;
            }
            int fd = port.State.Descriptor ?? throw Closed();
            if (await Task.Run(() => Ready(fd, events, 100), ending)) return;
        }
        ending.ThrowIfCancellationRequested();
    }
    public static Task waitRead(Adoption port) => port.State.Descriptor.HasValue
        ? PollAsync(port, 1) : Until(port.State, s => port.Closed || s.Eof || !port.Paused && s.Ready is not null);
    public static void checkWrite(Adoption port)
    {
        if (port.State.Error is string error) throw new IOException(error);
        if (port.Closed || port.State.Closed) throw Closed();
        if (port.State.WriteEnded) throw new IOException("ERR_STREAM_WRITE_AFTER_END: Write after end");
    }
    public static async Task writeFileChunk(Adoption port, byte[] data)
    {
        var file = port.State.File ?? throw Closed();
        int offset = 0;
        while (offset < data.Length)
        {
            byte[] part = offset == 0 ? data : data.AsSpan(offset).ToArray();
            long? position = port.State.Position is long pos ? checked(pos + offset) : null;
            uint written = await file.writeAsync(part, position);
            if (written == 0) throw new IOException("write returned zero");
            offset += checked((int)written);
        }
    }
    public static void wroteFile(Adoption port, uint count)
    {
        if (port.State.Position.HasValue) port.State.Position += count;
    }
    public static unsafe uint writeSome(Adoption port, ReadOnlySpan<byte> data, uint offset)
    {
        int fd = port.State.Descriptor ?? throw Closed();
        if (offset > data.Length) throw Closed();
        if (!Ready(fd, 4, 0)) return 0;
        var part = data[(int)offset..];
        if (part.Length > 4096) part = part[..4096];
        fixed (byte* p = part)
        {
            nint n;
            do { n = write(fd, p, (nuint)part.Length); } while (n < 0 && Marshal.GetLastPInvokeError() == 4);
            if (n < 0)
            {
                int error = Marshal.GetLastPInvokeError();
                if (error == (OperatingSystem.IsMacOS() ? 35 : 11)) return 0;
                throw HostError.Failure(error, "stream");
            }
            return checked((uint)n);
        }
    }
    public static async Task waitWrite(Adoption port) { await PollAsync(port, 4); checkWrite(port); }
    public static void endWriting(Adoption port)
    {
        checkWrite(port);
        if (port.State.Descriptor is int fd && fd is 1 or 2)
        {
            var output = fd == 1 ? Console.OpenStandardOutput() : Console.OpenStandardError();
            output.Flush();
        }
        port.State.WriteEnded = true;
        if (port.State.Auto) closePort(port);
    }
    public static void closePort(Adoption port)
    {
        var s = port.State;
        port.Closed = true;
        if (!port.Owns) { Notify(s); return; }
        s.Closed = true;
        s.File?.closeQuietly(); s.File = null; s.Ready = null; s.Path = null;
        Notify(s);
    }
}
