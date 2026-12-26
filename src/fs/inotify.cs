namespace tsonic.node_csharp;
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using System.Runtime.InteropServices;
using System.Buffers.Binary;
using Microsoft.Win32.SafeHandles;

public static partial class @fs_inotify
{
    public sealed class NativeWatch
    {
        internal readonly object Gate = new();
        internal readonly Queue<(string Kind, string Name)> Events = new();
        internal readonly List<FileSystemWatcher> Sources = new();
        internal TaskCompletionSource? Waiter;
        internal Exception? Error;
        internal bool Closed;
        internal CancellationTokenRegistration Cleanup;
        internal string Last = "";
        internal string FileName = "";
        internal SafeFileHandle? FileWatch, Target;
        internal byte[] Input = [];
        internal int At, End;
        internal readonly HashSet<DescriptorWait> Waits = [];
        internal void Push(string kind, string name)
        {
            TaskCompletionSource? waiter;
            lock (Gate)
            {
                if (Closed || Error != null) return;
                Events.Enqueue((kind, name.Replace(Path.DirectorySeparatorChar, '/')));
                waiter = Waiter; Waiter = null;
            }
            waiter?.TrySetResult();
        }
        internal void Fail(Exception error)
        {
            TaskCompletionSource? waiter;
            lock (Gate) { if (Closed) return; Error ??= error; waiter = Waiter; Waiter = null; }
            waiter?.TrySetResult();
        }
    }
    public static NativeWatch watchOpen(string path, string basename, bool recursive)
    {
        if (string.IsNullOrEmpty(path)) throw HostError.Failure(2, path);
        string full = Path.GetFullPath(path);
        bool folder = (@fs.statNumbers(full, true)[0] & 0xf000) == 0x4000;
        var watch = new NativeWatch();
        try
        {
            if (!folder && OperatingSystem.IsMacOS())
            {
                // O_EVTONLY | O_CLOEXEC. No mode argument is passed.
                int fd = open(full, 0x01008000);
                if (fd < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "open");
                watch.Target = new SafeFileHandle((nint)fd, true);
                watch.FileWatch = DarwinQueue.Open();
                DarwinQueue.Register(watch.FileWatch, fd, false);
                watch.FileName = basename.Length == 0 ? Path.GetFileName(full) : basename;
            }
            else if (!folder)
            {
                int fd = inotify_init1(0x80800);
                if (fd < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "inotify_init1");
                watch.Input = new byte[4096];
                watch.FileWatch = new SafeFileHandle((nint)fd, true);
                if (inotify_add_watch(fd, full, 0xfc6) < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "inotify_add_watch");
                watch.FileName = basename.Length == 0 ? Path.GetFileName(full) : basename;
            }
            else
            {
                Attach(watch, full, recursive, false, basename);
                string? parent = Path.GetDirectoryName(full);
                if (parent is not null) Attach(watch, parent, false, true, Path.GetFileName(full));
            }
            foreach (var source in watch.Sources) source.EnableRaisingEvents = true;
            if (SynchronizationContext.Current is IServiceProvider provider &&
                provider.GetService(typeof(CancellationToken)) is CancellationToken end)
                watch.Cleanup = end.Register(() => watchClose(watch));
            return watch;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { watchClose(watch); throw @fs.Translate(e, full); }
        catch { watchClose(watch); throw; }
    }
    private static void Attach(NativeWatch watch, string directory, bool recursive, bool parent, string basename)
    {
        var source = new FileSystemWatcher(directory)
        {
            IncludeSubdirectories = recursive,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Attributes | NotifyFilters.Size | NotifyFilters.CreationTime
        };
        watch.Sources.Add(source);
        source.Changed += (_, e) => { if (!parent || e.Name == basename) watch.Push("change", parent ? basename : e.Name ?? ""); };
        source.Created += (_, e) => { if (!parent || e.Name == basename) watch.Push("rename", parent ? basename : e.Name ?? ""); };
        source.Deleted += (_, e) => { if (!parent || e.Name == basename) watch.Push("rename", parent ? basename : e.Name ?? ""); };
        source.Renamed += (_, e) => {
            if (!parent || e.OldName == basename) watch.Push("rename", parent ? basename : e.OldName ?? "");
            if (!parent || e.Name == basename) watch.Push("rename", parent ? basename : e.Name ?? "");
        };
        source.Error += (_, e) => watch.Fail(@fs.Translate(e.GetException(), directory));
    }
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int open(string path, int flags);
    [LibraryImport("libc", SetLastError = true)] private static partial int inotify_init1(int flags);
    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int inotify_add_watch(int fd, string path, uint mask);
    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial nint read(SafeFileHandle fd, byte* data, nuint size);
    private static unsafe string? FileNext(NativeWatch watch)
    {
        var fd = watch.FileWatch!;
        if (watch.Target is not null)
        {
            string? kind = DarwinQueue.FileEvent(fd);
            if (kind is not null) watch.Last = watch.FileName;
            return kind;
        }
        while (true)
        {
            if (watch.At == watch.End)
            {
                nint count;
                fixed (byte* bytes = watch.Input)
                { do { count = read(fd, bytes, (nuint)watch.Input.Length); } while (count < 0 && Marshal.GetLastPInvokeError() == 4); }
                if (count < 0)
                {
                    int error = Marshal.GetLastPInvokeError(); if (error == 11) return null;
                    throw HostError.Failure(error, "inotify read");
                }
                if (count == 0) return null;
                watch.At = 0; watch.End = checked((int)count);
            }
            if (watch.End - watch.At < 16) throw new IOException("ERR_FS_WATCHER: Invalid inotify event");
            var data = watch.Input.AsSpan(watch.At, watch.End - watch.At);
            uint mask = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
            if (length > (uint)(data.Length - 16)) throw new IOException("ERR_FS_WATCHER: Invalid inotify event");
            watch.At += checked(16 + (int)length);
            if ((mask & 0x4000) != 0) throw new IOException("ERR_FS_WATCHER_QUEUE_OVERFLOW: File watch queue overflow");
            if ((mask & 0x8000) != 0) continue;
            watch.Last = watch.FileName;
            return (mask & 6) != 0 ? "change" : "rename";
        }
    }
    private static async Task FileReady(NativeWatch source, SafeFileHandle fd)
    {
        var wait = new DescriptorWait(); source.Waits.Add(wait);
        try { await wait.WaitAsync(checked((int)fd.DangerousGetHandle()), 1, fd); }
        finally { lock (source.Gate) source.Waits.Remove(wait); }
    }
    public static string? watchNext(NativeWatch source)
    {
        lock (source.Gate)
        {
            if (source.Closed) return null;
            if (source.Events.Count == 0 && source.Error is not null) throw source.Error;
            if (source.FileWatch is not null) return FileNext(source);
            if (!source.Events.TryDequeue(out var item)) return null;
            source.Last = item.Name;
            return item.Kind;
        }
    }
    public static string watchName(NativeWatch source)
    { lock (source.Gate) { string result = source.Last; source.Last = ""; return result; } }
    public static Task watchReady(NativeWatch source)
    {
        lock (source.Gate)
        {
            if (source.Closed || source.Events.Count != 0 || source.Error is not null) return Task.CompletedTask;
            if (source.At < source.End) return Task.CompletedTask;
            if (source.FileWatch is not null) return FileReady(source, source.FileWatch);
            source.Waiter ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            return source.Waiter.Task;
        }
    }
    public static bool watchClosed(NativeWatch source) { lock (source.Gate) return source.Closed; }
    public static void watchClose(NativeWatch source)
    {
        TaskCompletionSource? waiter;
        lock (source.Gate) { if (source.Closed) return; source.Closed = true; waiter = source.Waiter; source.Waiter = null; }
        source.Cleanup.Unregister();
        lock (source.Gate) foreach (var wait in source.Waits) wait.Wake();
        source.FileWatch?.Dispose(); source.FileWatch = null;
        source.Target?.Dispose(); source.Target = null;
        foreach (var watcher in source.Sources) watcher.Dispose();
        waiter?.TrySetResult();
    }
}
