#nullable enable
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

public static partial class @fs_handle
{
    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int OpenFile(string path, int flags);
    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    private static unsafe partial nint WriteNative(SafeFileHandle handle, byte* data, nuint length);
    [LibraryImport("libc", EntryPoint = "fstat", SetLastError = true)]
    private static unsafe partial int Fstat(SafeFileHandle handle, ulong* info);

    internal static unsafe (ulong Device, ulong Inode, long[] Stats) Inspect(SafeFileHandle handle, Span<long> times = default)
    {
        ulong* data = stackalloc ulong[18];
        if (Fstat(handle, data) < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "fstat");
        int start = OperatingSystem.IsMacOS() ? 4 : 9;
        for (int i = 0; i < times.Length; i++) times[i] = unchecked((long)data[start + i]);
        if (OperatingSystem.IsMacOS())
            return ((uint)data[0], data[1], [(ushort)(data[0] >> 32), (long)data[12], (long)data[6], (long)data[7]]);
        return (data[0], data[1], [(ushort)data[3], (long)data[6], (long)data[11], (long)data[12]]);
    }

    public sealed class FileHandleHandle : IDisposable
    {
        private sealed class State
        {
            internal readonly FileStream File;
            internal readonly bool Append;
            internal int Users = 1;
            internal readonly TaskCompletionSource<bool> Closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal State(FileStream file, bool append) { File = file; Append = append; }
            internal void Release()
            {
                bool last;
                lock (this) last = --Users == 0;
                if (!last) return;
                try { File.Dispose(); Closed.TrySetResult(true); }
                catch (Exception error) { Closed.TrySetException(error); }
            }
        }
        private State? state;
        private Task? closing;
        private FileHandleHandle(FileStream stream, bool append = false) { state = new State(stream, append); }
        public static FileHandleHandle open(string path, string flags, bool hasMode, uint mode)
        {
            if (path.Contains('\0')) throw new ArgumentException("Invalid path");
            bool read = flags.Contains('+') || flags.StartsWith('r') || flags.StartsWith("sr", StringComparison.Ordinal);
            bool write = flags.Contains('+') || flags.Contains('a') || flags.Contains('w');
            bool valid = flags is "r" or "r+" or "rs" or "sr" or "rs+" or "sr+" or
                "w" or "w+" or "wx" or "wx+" or "xw" or "xw+" or
                "a" or "a+" or "ax" or "ax+" or "xa" or "xa+" or "as" or "as+" or "sa" or "sa+";
            if (!valid) throw new ArgumentException("ERR_INVALID_ARG_VALUE: Invalid flags");
            bool mac = OperatingSystem.IsMacOS();
            bool append = flags.Contains('a');
            bool create = append || flags.Contains('w');
            bool exclusive = flags.Contains('x');
            var options = new FileStreamOptions
            {
                Mode = exclusive ? FileMode.CreateNew : flags.Contains('w') ? FileMode.Create : create ? FileMode.OpenOrCreate : FileMode.Open,
                Access = read && write ? FileAccess.ReadWrite : write ? FileAccess.Write : FileAccess.Read,
                Share = FileShare.ReadWrite | FileShare.Delete,
                Options = flags.Contains('s') ? FileOptions.WriteThrough : FileOptions.None,
                BufferSize = 1
            };
            if (create && !OperatingSystem.IsWindows())
                options.UnixCreateMode = (UnixFileMode)(hasMode ? mode : 0x1b6);
            FileStream stream;
            try { stream = new FileStream(path, options); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw @fs.Translate(e, path); }
            if (!append) return new FileHandleHandle(stream);
            try
            {
                // Open without O_CREAT so no variadic argument is needed. Check both
                // open descriptors before accepting the new append handle.
                string link = mac ? path : "/proc/self/fd/" + stream.SafeFileHandle.DangerousGetHandle();
                int native = (read ? 2 : 1) | (mac ? 8 | 0x1000000 : 0x400 | 0x80000);
                if (flags.Contains('s')) native |= mac ? 0x80 : 0x101000;
                int fd = OpenFile(link, native);
                if (fd < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), path);
                var handle = new SafeFileHandle((nint)fd, true);
                try
                {
                    var before = Inspect(stream.SafeFileHandle);
                    var after = Inspect(handle);
                    if (before.Device != after.Device || before.Inode != after.Inode)
                        throw new IOException("ESTALE: File changed during append open");
                    return new FileHandleHandle(new FileStream(handle, options.Access, 1), true);
                }
                catch { handle.Dispose(); throw; }
            }
            finally { stream.Dispose(); }
        }
        public static async Task<FileHandleHandle> openTask(string path, string flags, bool hasMode, uint mode) =>
            await Task.Run(() => open(path, flags, hasMode, mode));
        public bool isClosed() => System.Threading.Volatile.Read(ref state) is null;
        private State Acquire()
        {
            var s = state ?? throw new IOException("EBADF: The file handle is closed");
            lock (s)
            {
                if (s.Users == 0) throw new IOException("EBADF: The file handle is closed");
                s.Users++;
            }
            return s;
        }
        private static uint Read(State s, long? position, Span<byte> buffer)
        {
            try
            {
                if (position is long at) return (uint)RandomAccess.Read(s.File.SafeFileHandle, buffer, at);
                lock (s.File) return (uint)s.File.Read(buffer);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw @fs.Translate(e, "read"); }
        }
        private static unsafe uint Write(State s, ReadOnlySpan<byte> data, long? position)
        {
            if (s.Append)
            {
                int offset = 0;
                fixed (byte* ptr = data)
                {
                    while (offset < data.Length)
                    {
                        nint n = WriteNative(s.File.SafeFileHandle, ptr + offset, (nuint)(data.Length - offset));
                        if (n > 0) { offset += checked((int)n); continue; }
                        int code = Marshal.GetLastPInvokeError();
                        if (n < 0 && code == 4) continue;
                        throw HostError.Failure(n == 0 ? 5 : code, "write");
                    }
                }
            }
            else
            {
                try
                {
                    if (position is long at) RandomAccess.Write(s.File.SafeFileHandle, data, at);
                    else lock (s.File) s.File.Write(data);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw @fs.Translate(e, "write"); }
            }
            return (uint)data.Length;
        }
        public uint read(long? position, Span<byte> buffer)
        { var s = Acquire(); try { return Read(s, position, buffer); } finally { s.Release(); } }
        public uint write(ReadOnlySpan<byte> data, long? position)
        { var s = Acquire(); try { return Write(s, data, position); } finally { s.Release(); } }
        public uint writeText(string data, long? position) => write(Encoding.UTF8.GetBytes(data), position);
        public async Task<byte[]> readAsync(long? position, uint length)
        {
            var s = Acquire();
            try
            {
                var data = GC.AllocateUninitializedArray<byte>(checked((int)length));
                int count = position is long at
                    ? await RandomAccess.ReadAsync(s.File.SafeFileHandle, data, at).ConfigureAwait(false)
                    : (int)await Task.Run(() => Read(s, null, data)).ConfigureAwait(false);
                Array.Resize(ref data, count);
                return data;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw fs.Translate(e, "read"); }
            finally { s.Release(); }
        }
        public async Task<uint> writeAsync(byte[] data, long? position)
        {
            var s = Acquire();
            try
            {
                if (s.Append || position is not long at)
                    return await Task.Run(() => Write(s, data, position)).ConfigureAwait(false);
                await RandomAccess.WriteAsync(s.File.SafeFileHandle, data, at).ConfigureAwait(false);
                return (uint)data.Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw fs.Translate(e, "write"); }
            finally { s.Release(); }
        }
        public Task<uint> writeTextAsync(string data, long? position) => writeAsync(Encoding.UTF8.GetBytes(data), position);
        public async Task<long[]> statAsync()
        {
            var s = Acquire();
            try { return await Task.Run(() => Inspect(s.File.SafeFileHandle).Stats).ConfigureAwait(false); }
            finally { s.Release(); }
        }
        public async Task truncateAsync(long length)
        { var s = Acquire(); try { await Task.Run(() => RandomAccess.SetLength(s.File.SafeFileHandle, length)).ConfigureAwait(false); } finally { s.Release(); } }
        public async Task syncAsync()
        { var s = Acquire(); try { await Task.Run(() => s.File.Flush(true)).ConfigureAwait(false); } finally { s.Release(); } }
        private Task Close()
        {
            lock (this)
            {
                var current = state;
                if (current == null) return closing ?? Task.CompletedTask;
                state = null;
                closing = current.Closed.Task;
                current.Release();
                return closing;
            }
        }
        public void closeSync()
        {
            var task = Close();
            if (task.IsCompleted) task.GetAwaiter().GetResult();
        }
        public Task closeAsync() => Close();
        public void closeQuietly() { try { closeSync(); } catch (IOException) { } }
        public void Dispose() => closeQuietly();
    }
}
